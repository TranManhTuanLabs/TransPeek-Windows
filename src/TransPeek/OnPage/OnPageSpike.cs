// Spike driver (bước 0–4): runs the word-frame probe on a background thread after
// a click-to-listen session starts, then shows the frames on the click-through
// overlay. Never touches the speak chain — the probe runs after SpeakAsync
// returned, and a probe failure only logs. Step 4 adds the scroll watch: the
// overlay hides while the paragraph moves and re-shows when the page stands
// still (the session keeps its pointer — the voice reads on underneath).

using System.Diagnostics;
using System.Drawing;
using System.Threading;
using FlaUI.Core;
using FlaUI.UIA3;
using Microsoft.UI.Dispatching;
using TransPeek.Core.ContinuousListen;
using TransPeek.Interop;

namespace TransPeek.OnPage;

public sealed class OnPageSpike
{
    // Cap on the probed words per session (a long paragraph would otherwise
    // flood the log and the overlay).
    private const int MaxWords = 60;

    private readonly DispatcherQueue? _uiQueue;
    private OnPageHighlightOverlay? _overlay;
    private int _probeRunning;
    // Session generation: bumped on every new session and every Hide, so a
    // probe result that arrives after its session ended is dropped instead
    // of re-showing a dead overlay (the 09/12 company log suggests the
    // overlay lingered after sessions ended).
    private int _epoch;
    // The WPM highlight session (bước 2): follows the voice across the
    // paragraph with the sentence fill. Created with the overlay, on
    // the first probe result.
    private OnPageHighlightSession? _session;
    // A segment boundary (or a pause) can arrive before the first
    // probe result — the first segment speaks before the probe
    // returns. Remember it and apply it when the session starts.
    private int _pendingBoundaryStart;
    private int _pendingBoundaryEnd = int.MaxValue;
    private bool _hasPendingBoundary;
    private bool _highlightPaused;
    // The scroll watch (bước 4): the current session's text, click
    // point and paragraph rect, the poll's cancellation, and whether
    // the overlay is hidden waiting for the page to stand still.
    // _overlayHidden is 0/1 via Volatile (the poll thread writes it,
    // the UI thread reads it on re-show).
    private CancellationTokenSource? _scrollCts;
    private string _currentText = "";
    private (int X, int Y) _currentPoint;
    private Rectangle _currentParagraphRect;
    private int _overlayHidden;
    private int _stablePolls;
    private Rectangle _lastReprobeRect;
    // The scroll re-show anchor (this round): the paragraph's own
    // text range from the first probe, plus the process/window it
    // belongs to and the opening words to find it by text when the
    // range goes stale. The range tracks its text, so after a scroll
    // its rects are the paragraph's new position — the re-show no
    // longer probes the fixed click point (which shows a different
    // paragraph after a scroll; company log #338: 48x block-only
    // vs 9x re-shown). _lastPollRect is the last rect the poll saw
    // (used for stillness detection when the anchor is lost).
    private ITextRange? _anchor;
    private string _anchorProcessName = "";
    private Rectangle _anchorWindowRect;
    private string _anchorSearchText = "";
    private bool _anchorLostLogged;
    private Rectangle _lastPollRect;

    public OnPageSpike()
        => _uiQueue = DispatcherQueue.GetForCurrentThread();

    /// <summary>The paragraph being read, where it IS now (this
    /// round): the anchor's live rect while the anchor is alive
    /// (Empty when the paragraph is off-screen), the last-known rect
    /// once the anchor is gone. The chain reads this on every advance
    /// — the rect captured when reading started goes stale the moment
    /// the page scrolls. Read-only: a failed anchor read returns
    /// Empty without dropping the anchor (the scroll poll owns the
    /// anchor's lifecycle).</summary>
    public Rectangle CurrentParagraphRect
    {
        get
        {
            if (_anchor is not null)
            {
                try { return WordFrameProbe.AnchorRect(_anchor); }
                catch { return Rectangle.Empty; }
            }
            return _currentParagraphRect;
        }
    }

    /// <summary>The anchor range itself (this round): the paragraph
    /// being read as a UIA text range, for the chain's text-order
    /// probe. Null when the anchor is gone. The caller must clone it
    /// before moving any endpoint — the spike owns this range.</summary>
    public ITextRange? AnchorRange => _anchor;

    /// <summary>True while the overlay is hidden waiting for the
    /// page to stand still (this round) — a re-show is coming. The
    /// chain waits in that case instead of ending when the anchor is
    /// gone.</summary>
    public bool IsOverlayHiddenForScroll => Volatile.Read(ref _overlayHidden) == 1;

    /// <summary>Raised when the paragraph is re-shown after a scroll
    /// (this round) — realigned with word frames, or block-only on a
    /// strong match. App retries a pending chain advance on it.
    /// Never raised for the first show, or when the re-show stays
    /// hidden (no strong match / outside the app window).</summary>
    public event Action? ParagraphReshown;

    // Fire-and-forget probe for the paragraph just spoken: probe off the UI
    // thread (UIA can block), then draw on it. A probe already running is
    // skipped — a new session replaces it on its next start.
    public void RunAsync(string spokenText, (int X, int Y) point, Rectangle paragraphRect)
    {
        OnPageSpikeLog.AppendLine($"[Spike] run len={spokenText.Length} point=({point.X},{point.Y})");
        // Remember the session for the scroll poll (bước 4): the poll
        // re-probes this text at this point when the page stands
        // still again.
        _currentText = spokenText;
        _currentPoint = point;
        _currentParagraphRect = paragraphRect;
        // A new session invalidates any probe still running for the old
        // one — its frames must never appear after the session ended.
        var epoch = Interlocked.Increment(ref _epoch);
        // And stops the old session's scroll poll (the new session
        // starts its own when its probe result arrives).
        StopScrollPoll();
        // A new session drops the old session's anchor (its range
        // belongs to the old paragraph).
        _anchor = null;
        _anchorLostLogged = false;
        if (Interlocked.Exchange(ref _probeRunning, 1) == 1)
        {
            OnPageSpikeLog.AppendLine("[Spike] probe busy, skipped");
            return;
        }
        ProbeAsync(spokenText, point, paragraphRect, epoch, realign: false);
    }

    // Run a probe on a background thread and deliver its result on
    // the UI thread (shared by the first show and the scroll
    // re-probes): a result that arrives after its session ended is
    // dropped (epoch guard).
    private void RunProbeWork(Func<WordProbeResult?> work, string spokenText, int epoch, bool realign)
    {
        _ = Task.Run(() =>
        {
            try
            {
                var result = work();
                if (result is null)
                    return;
                _uiQueue?.TryEnqueue(() =>
                {
                    // A Hide (or a newer session) since this probe started:
                    // drop its frames instead of showing them over a dead session.
                    if (epoch != Volatile.Read(ref _epoch))
                    {
                        OnPageSpikeLog.AppendLine("[Spike] probe result stale, dropped");
                        return;
                    }
                    if (realign)
                        ReShowResult(result, spokenText);
                    else
                        ShowResult(result, spokenText);
                });
            }
            catch (Exception ex)
            {
                OnPageSpikeLog.AppendLine($"[Spike] probe failed: {ex.GetType().Name} {ex.Message}");
            }
            finally
            {
                Interlocked.Exchange(ref _probeRunning, 0);
            }
        });
    }

    // The probe itself (shared by the first show and the scroll
    // re-probe): UIA off the UI thread, then draw on it. A result
    // that arrives after its session ended is dropped (epoch guard).
    private void ProbeAsync(string spokenText, (int X, int Y) point, Rectangle paragraphRect, int epoch, bool realign)
    {
        RunProbeWork(() => WordFrameProbe.Probe(point, paragraphRect, MaxWords), spokenText, epoch, realign);
    }

    // Re-probe the paragraph after the page stood still again (bước
    // 4): the same session, so the epoch is NOT bumped (a Hide in the
    // meantime still drops the result — Hide bumps the epoch). The
    // anchor range is tried first (it tracks the paragraph); when it
    // is lost, the paragraph is found again by its opening words.
    private void ReprobeAsync()
    {
        if (Interlocked.Exchange(ref _probeRunning, 1) == 1)
        {
            OnPageSpikeLog.AppendLine("[Spike] re-probe busy, skipped");
            return;
        }
        var epoch = Volatile.Read(ref _epoch);
        if (_anchor is not null)
        {
            var anchor = _anchor;
            var processName = _anchorProcessName;
            var windowRect = _anchorWindowRect;
            RunProbeWork(() => WordFrameProbe.ProbeFromAnchor(anchor, processName, windowRect, MaxWords), _currentText, epoch, realign: true);
            return;
        }
        // No anchor: resolve the document pattern fresh (any point
        // in the same app window reaches the same document pattern)
        // and search it for the paragraph's opening words.
        var searchText = _anchorSearchText;
        var point = _currentPoint;
        RunProbeWork(() =>
        {
            try
            {
                using var automation = new UIA3Automation();
                var element = automation.FromPoint(new Point(point.X, point.Y));
                if (element is null)
                    return null;
                var pid = element.Properties.ProcessId.ValueOrDefault;
                if (pid == 0 || pid == Environment.ProcessId)
                    return null;
                var pattern = WordFrameProbe.ResolveTextPattern(automation, element, pid);
                if (pattern is null)
                {
                    OnPageSpikeLog.AppendLine("[Spike] FindText re-probe found no TextPattern");
                    return null;
                }
                string processName;
                try { processName = Process.GetProcessById(pid).ProcessName; }
                catch { processName = "?"; }
                var windowRect = WordFrameProbe.ProbeWindowRect(point);
                return WordFrameProbe.ProbeByText(pattern, searchText, processName, windowRect, MaxWords);
            }
            catch (Exception ex)
            {
                OnPageSpikeLog.AppendLine($"[Spike] FindText re-probe failed: {ex.GetType().Name} {ex.Message}");
                return null;
            }
        }, _currentText, epoch, realign: true);
    }

    // Hide the overlay (session ended — natural end, stop, or a new session).
    public void Hide()
    {
        // Invalidate any probe still running, then hide the overlay.
        Interlocked.Increment(ref _epoch);
        // The scroll poll stops with the session (bước 4).
        StopScrollPoll();
        // The anchor belongs to the ended session.
        _anchor = null;
        // The highlight timer stops with the session — a stray tick
        // must never draw over the next session.
        _session?.Stop();
        // Pause state ends with the session, or it leaks into the
        // next listen and freezes its highlight at word 0.
        _highlightPaused = false;
        _hasPendingBoundary = false;
        _uiQueue?.TryEnqueue(() => _overlay?.HideOverlay());
    }

    // A segment started speaking (App forwards the controller's
    // SegmentStarted): the highlight timer re-syncs to its boundary.
    // Before the first probe result there is no session yet — remember
    // the boundary and apply it when the session starts.
    public void SetSegmentBoundary(int startWord, int endWordExclusive)
    {
        if (_session is not null)
        {
            _session.SetSegmentBoundary(startWord, endWordExclusive);
            return;
        }
        _pendingBoundaryStart = startWord;
        _pendingBoundaryEnd = endWordExclusive;
        _hasPendingBoundary = true;
    }

    // The voice paused (indicator toggle): freeze the highlight
    // pointer where the voice stopped. Before the first probe result
    // there is no session yet — remember it, same as the boundary.
    public void PauseHighlight()
    {
        // Log only a real transition, so the next log round can
        // tell a stuck flag from a fresh pause.
        if (!_highlightPaused)
            OnPageSpikeLog.AppendLine("[Spike] highlight paused");
        _highlightPaused = true;
        _session?.Pause();
    }

    // The voice resumed: the timer picks up from the frozen pointer.
    public void ResumeHighlight()
    {
        if (_highlightPaused)
            OnPageSpikeLog.AppendLine("[Spike] highlight resumed");
        _highlightPaused = false;
        _session?.Resume();
    }

    private void ShowResult(WordProbeResult result, string spokenText)
    {
        try
        {
            var windowRect = ShowFramesFor(result);
            if (windowRect.IsEmpty)
                OnPageSpikeLog.AppendLine("[Spike] paragraph outside app window, overlay stays hidden");
            // Bước 2: start the WPM highlight session for this
            // paragraph (the sentence fill follows the voice from
            // here on). A boundary/pause that arrived before the
            // probe result applies now.
            _overlay ??= new OnPageHighlightOverlay();
            _session ??= new OnPageHighlightSession(_overlay);
            if (_hasPendingBoundary)
            {
                _hasPendingBoundary = false;
                _session.SetSegmentBoundary(_pendingBoundaryStart, _pendingBoundaryEnd);
            }
            _session.Start(spokenText, result, _highlightPaused);
            if (_highlightPaused)
                _session.Pause();
            // Keep the paragraph's range for the scroll re-show, plus
            // the process/window and the opening words to find it by
            // text when the range goes stale.
            _anchor = result.Anchor;
            _anchorProcessName = result.ProcessName;
            _anchorWindowRect = result.WindowRect;
            _anchorSearchText = string.Join(" ", TextTokenizer.Tokenize(spokenText).Select(w => w.Text).Take(8));
            _anchorLostLogged = false;
            // Bước 4: start the scroll watch (it hides the overlay
            // while the paragraph moves and re-shows it when the
            // page stands still). It runs even when the overlay
            // stayed hidden (paragraph outside the app window) — a
            // scroll back into view re-shows it.
            StartScrollPoll();
        }
        catch (Exception ex)
        {
            OnPageSpikeLog.AppendLine($"[Spike] show failed: {ex.GetType().Name} {ex.Message}");
        }
    }

    // A re-probe result after the page stood still (bước 4): only
    // show when the probed words are the paragraph being read (the
    // scroll may have put a different paragraph under the point)
    // and the paragraph is at least partly inside the app window.
    // The session keeps its pointer — the voice read on while the
    // overlay was hidden, so the highlight resumes where the timer
    // is, not from the paragraph start.
    private void ReShowResult(WordProbeResult result, string spokenText)
    {
        try
        {
            if (_session is null)
                return;
            var offset = _session.TryAlignProbe(result);
            if (offset < 0)
            {
                _lastReprobeRect = result.ParagraphRect;
                // The words do not align — but when the re-probed
                // paragraph still holds the exact words being spoken
                // right now, in order, it IS the paragraph being read
                // (same paragraph, frames untrusted, e.g. a degraded
                // Chrome walk): show the block wash so the paragraph
                // stays marked instead of going dark, hold the word
                // drawing, and keep retrying the align on later
                // stable polls. Anything weaker (one shared word)
                // washed the wrong paragraph after a scroll (company
                // log #338: 48x block-only vs 9x re-shown) — no
                // strong match means a different paragraph: stay
                // hidden, never wash the wrong text.
                if (!_session.TryStrongMatch(result))
                    return;
                var fallbackRect = ShowFramesFor(result);
                if (fallbackRect.IsEmpty)
                {
                    OnPageSpikeLog.AppendLine("[Spike] re-probe paragraph outside app window, staying hidden");
                    return;
                }
                _session.ShowBlockOnly();
                OnPageSpikeLog.AppendLine("[Spike] re-probe align failed, strong match ok, showing block only");
                ParagraphReshown?.Invoke();
                return;
            }
            var windowRect = ShowFramesFor(result);
            if (windowRect.IsEmpty)
            {
                _lastReprobeRect = result.ParagraphRect;
                OnPageSpikeLog.AppendLine("[Spike] re-probe paragraph outside app window, staying hidden");
                return;
            }
            _session.RealignProbe(result, offset);
            Volatile.Write(ref _overlayHidden, 0);
            _lastReprobeRect = Rectangle.Empty;
            OnPageSpikeLog.AppendLine("[Spike] overlay re-shown after scroll");
            ParagraphReshown?.Invoke();
        }
        catch (Exception ex)
        {
            OnPageSpikeLog.AppendLine($"[Spike] re-show failed: {ex.GetType().Name} {ex.Message}");
        }
    }

    // Position + draw the overlay for a probe result (shared by the
    // first show and the scroll re-show). Returns the window rect, or
    // Empty when the paragraph is fully outside the app window
    // (nothing to show — the caller keeps the overlay hidden).
    private Rectangle ShowFramesFor(WordProbeResult result)
    {
        _overlay ??= new OnPageHighlightOverlay();
        var cx = result.ParagraphRect.X + result.ParagraphRect.Width / 2;
        var cy = result.ParagraphRect.Y + result.ParagraphRect.Height / 2;
        var monitor = WindowHelpers.MonitorBounds(cx, cy);
        // Window sized to the paragraph area only (build #314):
        // with blur-behind back on, a full-monitor window veils
        // the whole screen (#311); a paragraph-sized one only
        // veils the text being read.
        // Step 1: the window must also contain the block fill
        // (whole paragraph rect) and the vertical line (gutter
        // left of the paragraph), not just the walked words.
        var lineRect = VerticalLineRect(result.ParagraphRect, WindowHelpers.DpiScale(_overlay));
        var windowRect = WindowRectFor(result, lineRect, monitor);
        if (windowRect.IsEmpty)
            return Rectangle.Empty;
        var strips = _overlay.ShowFrames(result.Words, result.ParagraphRect, lineRect, windowRect);
        OnPageSpikeLog.AppendLine($"[Spike] overlay shown words={result.Words.Count} strips={strips} degraded={result.DegradedCount} window=({windowRect.X},{windowRect.Y},{windowRect.Width}x{windowRect.Height}) monitor=({monitor.X},{monitor.Y},{monitor.Width}x{monitor.Height})");
        return windowRect;
    }

    // The scroll watch (bước 4): a 300ms background poll that hides
    // the overlay while the paragraph moves (scroll / window move)
    // and re-shows it when the page stands still again. Runs only
    // while a session is live; stopped by Hide / the next session.
    // (Step 5 gates it behind "Hide highlights while scrolling".)
    private void StartScrollPoll()
    {
        StopScrollPoll();
        var cts = new CancellationTokenSource();
        _scrollCts = cts;
        _stablePolls = 0;
        _lastPollRect = Rectangle.Empty;
        Volatile.Write(ref _overlayHidden, 0);
        _lastReprobeRect = Rectangle.Empty;
        var token = cts.Token;
        _ = Task.Run(async () =>
        {
            try
            {
                while (!token.IsCancellationRequested)
                {
                    await Task.Delay(300, token);
                    PollScrollOnce();
                }
            }
            catch (OperationCanceledException)
            {
                // Stopped (Hide / next session) — the poll just ends.
            }
            catch (Exception ex)
            {
                OnPageSpikeLog.AppendLine($"[Spike] scroll poll failed: {ex.GetType().Name} {ex.Message}");
            }
        }, token);
    }

    private void StopScrollPoll()
    {
        try { _scrollCts?.Cancel(); } catch { }
        _scrollCts?.Dispose();
        _scrollCts = null;
    }

    // One scroll-poll tick (background thread): the paragraph's
    // current rect, compared with the last known rect. Moved ->
    // hide the overlay (it would point at the wrong place) and wait
    // for the page to stand still; still for 2 polls (~0.6s) -> try
    // to re-show (the re-probe verifies the words before drawing).
    // The rect comes from the paragraph's anchor range when there
    // is one (it tracks the text); without an anchor the
    // point-based rect only tells whether the page moved at all,
    // and the FindText re-show verifies the words.
    private void PollScrollOnce()
    {
        // Bước 5: the toggle is off — the overlay stays where it is
        // while scrolling (the highlight goes stale instead of
        // hiding); the poll keeps running but does nothing, so
        // flipping the toggle back on takes effect at once.
        if (!OnPageHighlightStyle.HideWhileScrolling)
            return;
        Rectangle? current;
        if (_anchor is not null)
        {
            Rectangle rect;
            try { rect = WordFrameProbe.AnchorRect(_anchor); }
            catch
            {
                // The range went stale (the provider rebuilt the
                // tree): drop it and find the paragraph by its text
                // on the next stable poll.
                if (!_anchorLostLogged)
                {
                    _anchorLostLogged = true;
                    OnPageSpikeLog.AppendLine("[Spike] anchor lost, will find paragraph by text");
                }
                _anchor = null;
                HideOverlayForScroll();
                _stablePolls = 0;
                return;
            }
            if (rect.IsEmpty)
            {
                // Off-screen, not stale: the anchor is still alive,
                // keep polling for the paragraph's return.
                HideOverlayForScroll();
                _stablePolls = 0;
                return;
            }
            current = rect;
        }
        else
        {
            current = WordFrameProbe.ProbeParagraphRect(_currentPoint);
        }
        if (current is null)
        {
            // Cannot see the paragraph (app closed, focus moved):
            // hide like a move, keep polling for its return.
            HideOverlayForScroll();
            _stablePolls = 0;
            return;
        }
        var rect2 = current.Value;
        if (_anchor is not null)
        {
            // Anchored: the rect IS our paragraph — a change means it moved.
            if (!RectsNear(rect2, _currentParagraphRect))
            {
                _currentParagraphRect = rect2;
                HideOverlayForScroll();
                _stablePolls = 0;
                return;
            }
        }
        else
        {
            // Anchor lost: stillness means the PAGE stopped moving
            // (the point rect is some paragraph, not necessarily
            // ours) — the FindText re-show verifies the words
            // before drawing anything.
            if (!RectsNear(rect2, _lastPollRect))
            {
                _lastPollRect = rect2;
                HideOverlayForScroll();
                _stablePolls = 0;
                return;
            }
        }
        _stablePolls++;
        // A failed re-probe blocks retries while the paragraph sits
        // still (the _lastReprobeRect gate — no probe storm) — but
        // not forever: after ~3s of stillness (10 polls) the gate
        // opens for one more try (company log #331: a single failed
        // align hid the overlay for the rest of the session). The
        // attempt resets _stablePolls, so a repeated failure waits
        // another ~3s.
        if (Volatile.Read(ref _overlayHidden) == 1 && _stablePolls >= 2
            && (!RectsNear(rect2, _lastReprobeRect) || _stablePolls >= 10))
        {
            // Only re-show when the paragraph is at least partly
            // inside the app window (fully scrolled away -> no probe,
            // and the next poll just checks again — no storm).
            var windowRect = WordFrameProbe.ProbeWindowRect(_currentPoint);
            if (!windowRect.IsEmpty && Rectangle.Intersect(rect2, windowRect).IsEmpty)
                return;
            _stablePolls = 0;
            ReprobeAsync();
        }
    }

    // Hide the overlay because the paragraph moved (scroll / window
    // move). The session's timer keeps running — the voice reads on
    // while the overlay is hidden, and the re-show resumes from the
    // timer's pointer.
    private void HideOverlayForScroll()
    {
        if (Volatile.Read(ref _overlayHidden) == 1)
            return;
        Volatile.Write(ref _overlayHidden, 1);
        OnPageSpikeLog.AppendLine("[Spike] overlay hidden (paragraph moved)");
        _uiQueue?.TryEnqueue(() => _overlay?.HideOverlay());
    }

    // Two rects are "the same" when every edge is within 2px (UIA
    // rects jitter by a pixel on re-query; a scroll moves by more).
    private static bool RectsNear(Rectangle a, Rectangle b)
        => Math.Abs(a.X - b.X) <= 2 && Math.Abs(a.Y - b.Y) <= 2
            && Math.Abs(a.Width - b.Width) <= 2 && Math.Abs(a.Height - b.Height) <= 2;

    // The window rect for a probe result: the union of its word
    // frames plus a small margin, shifted (never shrunk) to stay
    // inside the monitor. Falls back to the paragraph rect, then
    // the monitor, when no frame has a usable rect. Bước 4: clipped
    // to the app window (the paragraph may be partly scrolled out of
    // view — the overlay must not cover the desktop/taskbar beyond
    // the app); Empty when the paragraph is fully outside the app
    // window (nothing to show). An unknown window rect (Empty) means
    // no clipping (monitor only).
    private static Rectangle WindowRectFor(WordProbeResult result, Rectangle lineRect, Windows.Graphics.RectInt32 monitor)
    {
        const int padding = 8;
        var union = Rectangle.Empty;
        foreach (var word in result.Words)
        {
            if (!word.Rect.IsEmpty)
                union = union.IsEmpty ? word.Rect : Rectangle.Union(union, word.Rect);
        }
        // Step 1: the block fill covers the whole paragraph rect
        // (the walk may stop at 60 words) and the vertical line
        // sits in the gutter left of it — both must fit in the
        // window, not just the walked word frames.
        if (!result.ParagraphRect.IsEmpty)
            union = union.IsEmpty ? result.ParagraphRect : Rectangle.Union(union, result.ParagraphRect);
        if (!lineRect.IsEmpty)
            union = union.IsEmpty ? lineRect : Rectangle.Union(union, lineRect);
        if (union.IsEmpty)
            return new Rectangle(monitor.X, monitor.Y, monitor.Width, monitor.Height);
        if (!result.WindowRect.IsEmpty)
        {
            union = Rectangle.Intersect(union, result.WindowRect);
            if (union.IsEmpty)
                return Rectangle.Empty;
        }
        var rect = new Rectangle(
            union.X - padding, union.Y - padding,
            union.Width + 2 * padding, union.Height + 2 * padding);
        // Shift back inside the monitor (the union is on-screen, so
        // the padding can only overflow by that much).
        if (rect.Right > monitor.X + monitor.Width)
            rect.X -= rect.Right - (monitor.X + monitor.Width);
        if (rect.Bottom > monitor.Y + monitor.Height)
            rect.Y -= rect.Bottom - (monitor.Y + monitor.Height);
        if (rect.X < monitor.X)
            rect.X = monitor.X;
        if (rect.Y < monitor.Y)
            rect.Y = monitor.Y;
        return rect;
    }

    // Step 1 vertical line: a 1.75pt solid bar in the 8pt gutter
    // left of the paragraph (HIGHLIGHT_COLORS_UX_SPEC §2/§4); its
    // right edge sits 2pt left of the text so it never touches a
    // glyph, and it spans the paragraph's full height (step 1
    // follows the paragraph, not a sentence).
    private static Rectangle VerticalLineRect(Rectangle paragraphRect, double scale)
    {
        if (paragraphRect.IsEmpty)
            return Rectangle.Empty;
        var widthPx = Math.Max(1, (int)Math.Round(1.75 * scale));
        var gapPx = (int)Math.Round(2.0 * scale);
        return new Rectangle(paragraphRect.X - gapPx - widthPx, paragraphRect.Y, widthPx, paragraphRect.Height);
    }
}
