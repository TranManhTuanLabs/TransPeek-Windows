// Spike driver (bước 0): runs the word-frame probe on a background thread after
// a click-to-listen session starts, then shows the frames on the click-through
// overlay. Never touches the speak chain — the probe runs after SpeakAsync
// returned, and a probe failure only logs. Always-on in this spike build (the
// measurement instrument); step 1 gates it to the overlay session lifecycle.

using System.Drawing;
using System.Threading;
using Microsoft.UI.Dispatching;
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

    public OnPageSpike()
        => _uiQueue = DispatcherQueue.GetForCurrentThread();

    // Fire-and-forget probe for the paragraph just spoken: probe off the UI
    // thread (UIA can block), then draw on it. A probe already running is
    // skipped — a new session replaces it on its next start.
    public void RunAsync(string spokenText, (int X, int Y) point, Rectangle paragraphRect)
    {
        OnPageSpikeLog.AppendLine($"[Spike] run len={spokenText.Length} point=({point.X},{point.Y})");
        // A new session invalidates any probe still running for the old
        // one — its frames must never appear after the session ended.
        var epoch = Interlocked.Increment(ref _epoch);
        if (Interlocked.Exchange(ref _probeRunning, 1) == 1)
        {
            OnPageSpikeLog.AppendLine("[Spike] probe busy, skipped");
            return;
        }
        _ = Task.Run(() =>
        {
            try
            {
                var result = WordFrameProbe.Probe(point, paragraphRect, MaxWords);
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

    // Hide the overlay (session ended — natural end, stop, or a new session).
    public void Hide()
    {
        // Invalidate any probe still running, then hide the overlay.
        Interlocked.Increment(ref _epoch);
        // The highlight timer stops with the session — a stray tick
        // must never draw over the next session.
        _session?.Stop();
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
        _highlightPaused = true;
        _session?.Pause();
    }

    // The voice resumed: the timer picks up from the frozen pointer.
    public void ResumeHighlight()
    {
        _highlightPaused = false;
        _session?.Resume();
    }

    private void ShowResult(WordProbeResult result, string spokenText)
    {
        try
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
            var strips = _overlay.ShowFrames(result.Words, result.ParagraphRect, lineRect, windowRect);
            OnPageSpikeLog.AppendLine($"[Spike] overlay shown words={result.Words.Count} strips={strips} degraded={result.DegradedCount} window=({windowRect.X},{windowRect.Y},{windowRect.Width}x{windowRect.Height}) monitor=({monitor.X},{monitor.Y},{monitor.Width}x{monitor.Height})");
            // Bước 2: start the WPM highlight session for this
            // paragraph (the sentence fill follows the voice from
            // here on). A boundary/pause that arrived before the
            // probe result applies now.
            _session ??= new OnPageHighlightSession(_overlay);
            if (_hasPendingBoundary)
            {
                _hasPendingBoundary = false;
                _session.SetSegmentBoundary(_pendingBoundaryStart, _pendingBoundaryEnd);
            }
            _session.Start(spokenText, result);
            if (_highlightPaused)
                _session.Pause();
        }
        catch (Exception ex)
        {
            OnPageSpikeLog.AppendLine($"[Spike] show failed: {ex.GetType().Name} {ex.Message}");
        }
    }

    // The window rect for a probe result: the union of its word
    // frames plus a small margin, shifted (never shrunk) to stay
    // inside the monitor. Falls back to the paragraph rect, then
    // the monitor, when no frame has a usable rect.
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
