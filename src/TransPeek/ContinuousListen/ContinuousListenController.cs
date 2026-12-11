// Continuous listen (chaining, Manh 2026-11-27, word-start): after the
// click-to-listen first chunk ends, keep reading the page — probe UIA
// below the paragraph just read for the next paragraph, read it fully,
// repeat to the end of the page. Shared by hover-Speak and select-Speak
// (both enter via App.StartClickToListenAsync, like Mac where both set
// isChaining and share onEnded -> nextBlock). The chain state + probe
// geometry live in Core (ContinuousListenChain, unit-tested); this class
// only does the UIA probing and drives the speech through App's
// callbacks, so it never touches a WinUI window itself.
//
// Word-start (Manh 2026-11-27 22:32): the first chunk is the EXACT
// selected text, not the sentence containing it. Mac reads from the
// sentence start because its highlight/overlay needs a sentence
// (playOffset + AX frames); Windows v1 has no overlay, so there is
// nothing to map — the exact word is the honest start. Do NOT add a
// sentence splitter here.
//
// Capture lesson (Mac follow-up fa187c83/5259d106): the paragraph must
// be captured at SELECTION/HOVER time, not re-probed at Speak time —
// by the time Speak is clicked, the hovered block is usually gone
// (mouse-down selection stops the hover following, and hover is
// blocked while the icon shows). App stores the paragraph when the
// monitors fire it; this controller only receives it via StartChain.

using System.Drawing;
using FlaUI.Core;
using FlaUI.Core.Definitions;
using FlaUI.UIA3;
using TransPeek.Core.ContinuousListen;
using TransPeek.OnPage;
using TransPeek.Services;

namespace TransPeek.ContinuousListen;

/// <summary>Drives one continuous-listen chain: holds the chain state
/// (Core), probes UIA below the paragraph just read for the next one,
/// and speaks it through App's callback. App starts the chain after
/// speaking the first chunk, calls AdvanceAsync from its SpeechEnded
/// handler while the chain is active, and cancels it from every stop
/// path (StopFloatSession). The indicator stays at the original click
/// spot for the whole chain (v1) — App shows it, this class only
/// remembers where it is.</summary>
public sealed class ContinuousListenController
{
    // Speak one chunk in the chain language (App: _iconSpeech.SpeakAsync
    // + update _floatSessionText). Returns true when playback started.
    private readonly Func<string, string, Task<bool>> _speak;
    // Speak one LANGUAGE SEGMENT (bước 2): App's _iconSpeech.
    // SpeakAsync with the segment's own language, so a mixed-language
    // paragraph switches voices mid-paragraph. The gap kind tells the
    // gap probe what this speak follows (a session start, a chain
    // continuation, or a segment continuation) — a segment speak
    // never touches _floatSessionText (the toggle tracks the whole
    // paragraph, not the segment) and never re-probes the overlay.
    private readonly Func<string, string, SegmentGapKind, Task<bool>> _speakSegment;
    // The chain ended on its own (end of page, probe found nothing, or
    // a chunk failed to start) — App runs the normal session cleanup
    // (hide indicator, hide same-text icon, show a waiting reminder).
    private readonly Action _chainEnded;
    // Fresh DPI scale per probe (the hidden window's scale; 1.0 at 96
    // DPI): the probe offsets are points, converted to pixels with it.
    private readonly Func<double> _getDpiScale;
    // Live paragraph rect from the overlay spike (this round): where
    // the paragraph being read IS now — the captured rect goes stale
    // the moment the page scrolls. Empty when the paragraph is
    // off-screen (the anchor is alive but has no rect). Null when App
    // did not wire the spike (the ladder falls back to the captured
    // rect, as before).
    private readonly Func<Rectangle>? _getCurrentParagraphRect;
    // The spike's anchor range (this round): the paragraph being read
    // as a UIA text range — the text-order probe clones it and moves
    // one paragraph forward in the DOCUMENT, never down the screen.
    // Null when the anchor is gone (or App did not wire the spike).
    private readonly Func<ITextRange?>? _getAnchorRange;
    // Whether the overlay is hidden for a scroll (this round): when
    // the anchor is gone and the last-known rect no longer matches
    // the paragraph at its centre, a hidden overlay means a re-show
    // is coming (wait for it); a visible one means no re-show will
    // fire, so waiting would hang the session (end instead).
    private readonly Func<bool>? _getOverlayHiddenForScroll;
    // An advance is waiting for the paragraph to return on screen
    // (this round): set when ProbeNextParagraph returns WaitForReShow,
    // cleared by a retried advance, Cancel, or EndChain. App retries
    // it when the spike re-shows the paragraph — guarded by this flag
    // so a normal mid-paragraph re-show never advances the chain.
    private bool _pendingAdvance;
    private readonly ContinuousListenChain _chain = new();
    // Segments of the paragraph being spoken (bước 2): the queue the
    // chain drains one SpeechEnded at a time. Empty when idle, or
    // when the paragraph was a single segment that already played.
    private IReadOnlyList<LanguageSegment> _segments = [];
    private int _segmentIndex = -1;
    // The language of the segment actually speaking right now
    // (#331 fix): a paragraph with no confidently-classified word
    // (codes like "H9"/"H10") inherits the voice currently in use
    // instead of the chain default from the setting — the spec's
    // "too-short segment keeps the current voice" applied at
    // paragraph level. Null until the first segment of a chain
    // speaks; cleared by StartChain.
    private string? _lastSpokenLanguage;

    /// <summary>Raised when a segment starts speaking (its word range
    /// in the current paragraph): App forwards it to the on-page
    /// highlight session, which re-syncs the timer to the segment
    /// boundary.</summary>
    public event Action<int, int>? SegmentStarted;

    /// <summary>The segment being spoken right now, or null when no
    /// segment is playing.</summary>
    public LanguageSegment? CurrentSegment { get; private set; }

    /// <param name="speak">Speak a chunk (text, languageCode); true
    /// when playback started. Runs on the UI thread (see AdvanceAsync)
    /// so App may touch its speech service directly.</param>
    /// <param name="speakSegment">Speak one language segment (text,
    /// languageCode, gap kind); true when playback started. The
    /// controller segments every paragraph and speaks it through
    /// this (bước 2) — one utterance per language run.</param>
    /// <param name="chainEnded">The chain ended on its own — App does
    /// the normal session cleanup. Never invoked for a Cancel (App
    /// already cleans up on those paths).</param>
    /// <param name="getDpiScale">Physical pixels per DIP (1.0 at 96
    /// DPI / 100%), read fresh per probe.</param>
    /// <param name="getCurrentParagraphRect">Live rect of the paragraph
    /// being read, from the overlay spike (this round) — Empty when
    /// the paragraph is off-screen. Null = no spike wired (the ladder
    /// falls back to the captured rect).</param>
    /// <param name="getAnchorRange">The spike's anchor range (this
    /// round) for the text-order probe. Null = anchor gone / no spike
    /// wired.</param>
    /// <param name="getOverlayHiddenForScroll">Whether the overlay is
    /// hidden for a scroll (this round). Null = unknown (the chain
    /// ends instead of waiting when the anchor is gone).</param>
    public ContinuousListenController(
        Func<string, string, Task<bool>> speak,
        Func<string, string, SegmentGapKind, Task<bool>> speakSegment,
        Action chainEnded,
        Func<double> getDpiScale,
        Func<Rectangle>? getCurrentParagraphRect = null,
        Func<ITextRange?>? getAnchorRange = null,
        Func<bool>? getOverlayHiddenForScroll = null)
    {
        _speak = speak;
        _speakSegment = speakSegment;
        _chainEnded = chainEnded;
        _getDpiScale = getDpiScale;
        _getCurrentParagraphRect = getCurrentParagraphRect;
        _getAnchorRange = getAnchorRange;
        _getOverlayHiddenForScroll = getOverlayHiddenForScroll;
    }

    /// <summary>True while a chain is active (a first chunk was spoken
    /// with a paragraph context and no end/stop has happened yet).</summary>
    public bool IsActive => _chain.IsActive;

    /// <summary>Where the speaker indicator was shown for this chain
    /// (the original click spot, kept for the whole chain in v1).</summary>
    public (int X, int Y) IndicatorPos { get; private set; }

    /// <summary>The paragraph just read (the anchor for probing the
    /// next one below it), or null when the chain is idle — App reads
    /// it after a chain chunk starts speaking so the overlay can
    /// re-probe the paragraph being read (step 1).</summary>
    public TextParagraph? CurrentParagraph => _chain.CurrentParagraph;

    /// <summary>Begin a chain after App spoke the first chunk: record
    /// the paragraph it came from (the probe anchor), the language
    /// (detected once, reused for the whole chain) and the indicator
    /// position. Does NOT speak — the first chunk is already playing.</summary>
    public void StartChain(TextParagraph paragraph, string language, (int X, int Y) indicatorPos)
    {
        _chain.Start(paragraph, language);
        _lastSpokenLanguage = null;
        IndicatorPos = indicatorPos;
    }

    /// <summary>Speak a paragraph (or the first chunk) as language
    /// segments: split it, speak the first segment, and queue the
    /// rest for AdvanceSegmentAsync on each SpeechEnded. A paragraph
    /// in one language is a single segment — identical behaviour to
    /// the pre-step-2 chain. Returns false when there is nothing to
    /// speak or the first segment failed to start (the caller ends
    /// the chain/session the same way a failed SpeakAsync ends it).
    /// <paramref name="firstGapKind"/> is None for the first chunk
    /// of a session and Chain for a chain paragraph.</summary>
    public async Task<bool> SpeakSegmentsAsync(string text, string defaultLanguage, SegmentGapKind firstGapKind)
    {
        var candidates = SystemSpeechService.ListeningCandidates();
        var segmentation = LanguageSegmenter.Segment(
            text, defaultLanguage, candidates,
            SystemSpeechService.ListeningCoreLanguages());
        SystemSpeechService.LogAutoSwitch(candidates, defaultLanguage, segmentation, "on-page");
        _segments = segmentation.Segments;
        _segmentIndex = -1;
        CurrentSegment = null;
        if (_segments.Count == 0)
            return false;
        return await SpeakSegmentAtAsync(0, firstGapKind);
    }

    /// <summary>Advance on SpeechEnded while the current paragraph
    /// still has segments: speak the next one. Returns false when no
    /// segment remains — the caller (App) then advances the chain to
    /// the next paragraph instead. Safe to call when idle (no
    /// segments): it just returns false.</summary>
    public Task<bool> AdvanceSegmentAsync()
    {
        if (_segmentIndex < 0 || _segmentIndex + 1 >= _segments.Count)
            return Task.FromResult(false);
        return SpeakSegmentAtAsync(_segmentIndex + 1, SegmentGapKind.Segment);
    }

    // Speak one queued segment and raise SegmentStarted for it (so
    // the highlight timer re-syncs to its boundary). A failed speak
    // clears the queue — the caller ends the chain/session.
    private async Task<bool> SpeakSegmentAtAsync(int index, SegmentGapKind gapKind)
    {
        _segmentIndex = index;
        var segment = _segments[index];
        CurrentSegment = segment;
        var ok = await _speakSegment(segment.Text, segment.Language, gapKind);
        if (!ok)
        {
            _segments = [];
            _segmentIndex = -1;
            CurrentSegment = null;
            return false;
        }
        _lastSpokenLanguage = segment.Language;
        SegmentStarted?.Invoke(segment.StartWordIndex, segment.StartWordIndex + segment.WordCount);
        return true;
    }

    /// <summary>Advance on SpeechEnded: find the next paragraph in
    /// DOCUMENT order (not screen order) and speak it, or end the
    /// chain when there is none, or wait when the paragraph being read
    /// is off-screen (see ProbeNextParagraph). No ConfigureAwait(false)
    /// here on purpose: the probe runs on a background thread
    /// (Task.Run), but the continuation — the speak callback — must
    /// resume on the caller's (UI) thread, because App's speech
    /// service is driven from there.</summary>
    public async Task AdvanceAsync()
    {
        if (!_chain.IsActive)
            return;
        // UIA probing can block (a slow provider): run it off the UI
        // thread. A fresh automation per probe follows the monitors'
        // pattern (they build one inside their Task.Run loop) and avoids
        // reusing a COM object across threads.
        var result = await Task.Run(ProbeNextParagraph);
        // The user may have stopped the chain while the probe ran
        // (Cancel from StopFloatSession): never speak a chunk for a
        // cancelled chain, and never fire the ended callback for one
        // App already cleaned up.
        if (!_chain.IsActive)
            return;
        // The paragraph being read is off-screen: WAIT for it to come
        // back instead of probing the scroll position — the chain must
        // never read the paragraph at the scroll position (company log
        // #349). App retries this advance when the spike re-shows the
        // paragraph; the chain stays active and silent meanwhile.
        if (result.Outcome == AdvanceOutcome.WaitForReShow)
        {
            _pendingAdvance = true;
            return;
        }
        // No new paragraph below: the page is done — end the chain and
        // let App run the normal session cleanup.
        if (result.Outcome == AdvanceOutcome.None || result.Text is null)
        {
            EndChain();
            return;
        }
        // Speak the next paragraph in the voice currently in use (a
        // whole-neutral paragraph inherits it — see
        // _lastSpokenLanguage), falling back to the chain language
        // before anything has spoken. A failed speak ends the chain
        // the same way (the session is over either way); a started
        // one keeps the chain active, and the next SpeechEnded
        // advances again.
        var spoken = await _speak(result.Text, _lastSpokenLanguage ?? _chain.Language);
        if (!spoken)
            EndChain();
    }

    /// <summary>True when an advance is waiting for the paragraph
    /// being read to return on screen (see AdvanceAsync) — App
    /// retries it when the spike re-shows the paragraph.</summary>
    public bool HasPendingAdvance => _pendingAdvance;

    /// <summary>Retry a pending advance (App calls this when the
    /// spike re-shows the paragraph after a scroll). A no-op when
    /// nothing is pending or the chain is idle — a normal
    /// mid-paragraph re-show must never advance the chain, so App
    /// only calls this when HasPendingAdvance is true.</summary>
    public Task RetryPendingAdvanceAsync()
    {
        if (!_pendingAdvance || !_chain.IsActive)
            return Task.CompletedTask;
        _pendingAdvance = false;
        return AdvanceAsync();
    }

    /// <summary>End the chain without speaking further (user stopped,
    /// a new different-text session started, Fast Read opened, ...).
    /// A no-op when already idle — safe to call from every stop path.
    /// Never fires the ended callback: those paths clean up themselves.</summary>
    public void Cancel()
    {
        _chain.Cancel();
        // A cancelled session never resumes a pending advance — a
        // stale re-show must not speak the old page under a new
        // session (the same reason the chain itself is cancelled).
        _pendingAdvance = false;
        // A cancelled session never resumes its queued segments — a
        // stale SpeechEnded must not speak the old page under a new
        // session (the same reason the chain itself is cancelled).
        _segments = [];
        _segmentIndex = -1;
        CurrentSegment = null;
    }

    /// <summary>End the chain on its own (end of page / speak failed)
    /// and tell App to run the normal session cleanup. Only fires when
    /// the chain was active — a cancelled chain's App already did it.</summary>
    private void EndChain()
    {
        if (!_chain.IsActive)
            return;
        _pendingAdvance = false;
        _chain.Cancel();
        _chainEnded();
    }

    // What a probe for the next paragraph found (this round): Found
    // carries the text to speak; WaitForReShow means the paragraph
    // being read is off-screen — wait for it to return, never probe
    // the scroll position; None means end of page (or the paragraph
    // cannot be trusted and no re-show is coming).
    private enum AdvanceOutcome { Found, WaitForReShow, None }

    private sealed record AdvanceResult(AdvanceOutcome Outcome, string? Text);

    /// <summary>Find the next paragraph to speak, in DOCUMENT order
    /// (this round). Runs on a background thread (see AdvanceAsync).
    /// (1) Text order first: move the anchor range one paragraph
    /// forward in the document — a scroll cannot fool it, it never
    /// uses a screen point. (2) Otherwise the live rect: the anchor
    /// rect is where the paragraph IS now; empty means off-screen —
    /// WAIT, never probe the scroll position. (3) When the anchor is
    /// gone, the last-known rect must be verified at its centre
    /// before the ladder trusts it. (4) Ladder below the refreshed /
    /// verified rect; nothing found = end of page.</summary>
    private AdvanceResult ProbeNextParagraph()
    {
        var current = _chain.CurrentParagraph;
        if (current is null)
            return new AdvanceResult(AdvanceOutcome.None, null);
        using var automation = new UIA3Automation();

        var anchorRange = _getAnchorRange?.Invoke();
        if (anchorRange is not null)
        {
            // (1) Text order — the next paragraph in the document.
            if (TryGetNextParagraphByText(anchorRange, current) is { } text)
                return new AdvanceResult(AdvanceOutcome.Found, text);
            // (2) Live rect: the anchor is alive, so its rect is
            // where the paragraph is NOW. Empty = off-screen: wait
            // for it to return (the spike re-shows it, App retries).
            var liveRect = _getCurrentParagraphRect?.Invoke();
            if (liveRect.HasValue && liveRect.Value.IsEmpty)
            {
                WindowDiagnostics.AppendLine("[Chain] advance waiting: paragraph off-screen, will retry when it returns");
                return new AdvanceResult(AdvanceOutcome.WaitForReShow, null);
            }
            if (liveRect.HasValue)
                _chain.UpdateCurrentRect(liveRect.Value);
        }
        else if (_getAnchorRange is not null)
        {
            // (3) The anchor is gone — the last-known rect may be
            // stale after a scroll. Verify it: the paragraph at its
            // centre must still be the paragraph being read.
            if (!VerifyCurrentRectAtCentre(automation, current))
            {
                if (_getOverlayHiddenForScroll?.Invoke() == true)
                {
                    // The overlay is hidden for scroll — a re-show is
                    // coming and will re-probe the paragraph; wait.
                    WindowDiagnostics.AppendLine("[Chain] advance waiting: anchor gone after scroll, will retry when the paragraph returns");
                    return new AdvanceResult(AdvanceOutcome.WaitForReShow, null);
                }
                // No re-show is coming (the overlay is up) — waiting
                // would hang the session with the voice stopped, so
                // end the chain instead.
                WindowDiagnostics.AppendLine("[Chain] advance ending: anchor gone and the paragraph at the last rect is a different one");
                return new AdvanceResult(AdvanceOutcome.None, null);
            }
        }
        // (4) Ladder below the refreshed / verified rect, at the
        // densified offsets (Core): a point with no paragraph (or the
        // same paragraph again) just moves to the next offset.
        // AcceptCandidate records the new paragraph as current when
        // it accepts it.
        foreach (var point in ContinuousListenChain.NextProbePoints(_chain.CurrentParagraph!.Rect, _getDpiScale()))
        {
            var found = TryGetParagraphAt(automation, point);
            // Chain diagnosis (CI272: Word select reads only the
            // sentence): log each probe point — a ladder that finds
            // nothing means the next paragraph is not below the current
            // rect (or the provider gives no paragraph there).
            WindowDiagnostics.AppendLine(
                $"[Chain] probe point=({point.X},{point.Y}) found={(found is not null ? $"len={found.Text.Length}" : "null")}");
            if (found is not null && _chain.AcceptCandidate(found) is { } ladderText)
                return new AdvanceResult(AdvanceOutcome.Found, ladderText);
        }
        WindowDiagnostics.AppendLine(
            $"[Chain] advance none rect=({_chain.CurrentParagraph.Rect.X},{_chain.CurrentParagraph.Rect.Y},{_chain.CurrentParagraph.Rect.Width}x{_chain.CurrentParagraph.Rect.Height})");
        return new AdvanceResult(AdvanceOutcome.None, null);
    }

    /// <summary>Text order (this round): from the anchor range — the
    /// paragraph being read — move one paragraph forward in the
    /// DOCUMENT, never down the screen. The anchor is cloned first
    /// (the spike owns it; moving it would move the overlay's re-show
    /// anchor). End moves first, then Start: moving Start first would
    /// collapse the range (Start past End). Returns the next
    /// paragraph's text, or null when the provider cannot move in
    /// Paragraph units — the log shows the moved counts, so the
    /// company test proves whether Chrome's and Word's providers
    /// honour it (runtime behaviour, not provable on Linux).</summary>
    private string? TryGetNextParagraphByText(ITextRange anchorRange, TextParagraph current)
    {
        try
        {
            var range = anchorRange.Clone();
            var movedEnd = range.MoveEndpointByUnit(TextPatternRangeEndpoint.End, TextUnit.Paragraph, 1);
            var movedStart = range.MoveEndpointByUnit(TextPatternRangeEndpoint.Start, TextUnit.Paragraph, 1);
            WindowDiagnostics.AppendLine($"[Chain] text-order moved start={movedStart} end={movedEnd}");
            if (movedEnd <= 0 || movedStart <= 0)
                return null;
            var text = range.GetText(-1);
            if (string.IsNullOrWhiteSpace(text))
                return null;
            text = text.Trim();
            // A range that failed to narrow still starts with the
            // current paragraph's text — reject it, or the chain would
            // re-read the same paragraph.
            if (text.StartsWith(current.Text, StringComparison.Ordinal))
                return null;
            var rect = UnionRects(range.GetBoundingRectangles());
            if (rect.IsEmpty)
                return null;
            // AcceptCandidate records the new paragraph as current
            // and rejects degenerate rects (a line or a point is
            // never a paragraph — company log #349: a 1x1 rect).
            return _chain.AcceptCandidate(new TextParagraph(text, rect));
        }
        catch
        {
            // The provider does not support Paragraph-unit moves (or
            // the range is gone): fall through to the point ladder.
            return null;
        }
    }

    /// <summary>Verify the last-known rect (this round): the paragraph
    /// at its centre must still be the paragraph being read. Used
    /// only when the anchor is gone — a scroll in between moves the
    /// paragraph, and the ladder below a stale rect would catch the
    /// paragraph at the scroll position (company log #349).</summary>
    private bool VerifyCurrentRectAtCentre(UIA3Automation automation, TextParagraph current)
    {
        var centre = (current.Rect.X + current.Rect.Width / 2, current.Rect.Y + current.Rect.Height / 2);
        var found = TryGetParagraphAt(automation, centre);
        if (found is null)
            return false;
        // IsNewParagraph is false when the texts match (whitespace-
        // normalized): the paragraph at the centre is still the one
        // being read, so the last-known rect is valid.
        return !ContinuousListenChain.IsNewParagraph(current.Text, found.Text);
    }

    /// <summary>One point's paragraph, same pattern as
    /// BlockTextHoverService.TryGetParagraph: FromPoint ->
    /// TextPattern.RangeFromPoint -> ExpandToEnclosingUnit(Paragraph)
    /// -> GetText + GetBoundingRectangles (union). NO DocumentRange /
    /// ValuePattern / Name fallbacks: those are for single controls,
    /// not document paragraphs — a failed paragraph probe here means
    /// "no paragraph at this point", and the chain tries the next
    /// offset (or ends). Every step is guarded; null = no paragraph.</summary>
    private static TextParagraph? TryGetParagraphAt(UIA3Automation automation, (int X, int Y) point)
    {
        try
        {
            var element = automation.FromPoint(new Point(point.X, point.Y));
            if (element is null)
                return null;
            // Own windows must never feed the chain: the Reader is ours
            // (the alternative icon owns Reader selections and does not
            // chain), and the panel/icon could overlap the page below
            // the paragraph. Fail CLOSED on pid 0 (unknown) here — unlike
            // the monitors' fail-open: a missed next paragraph just ends
            // the chain gracefully, while chaining into our own UI text
            // would read the wrong app aloud.
            var pid = element.Properties.ProcessId.ValueOrDefault;
            if (pid == 0 || pid == Environment.ProcessId)
                return null;
            // Same resolution the word probe uses (ancestor walk +
            // same-pid focused-element fallback): in Chromium the leaf
            // text node has no TextPattern — only the document does —
            // so the chain's own-pattern lookup found nothing and the
            // chain ended in Chrome (company log #331: zero chain
            // starts in the Chrome window, 13 manual restarts).
            var pattern = WordFrameProbe.ResolveTextPattern(automation, element, pid);
            var range = pattern?.RangeFromPoint(new Point(point.X, point.Y));
            if (range is null)
                return null;
            try
            {
                range.ExpandToEnclosingUnit(TextUnit.Paragraph);
            }
            catch
            {
                // Expand failed (provider has no Paragraph unit): the
                // range stays as-is, and its text is still the text at
                // the point — better than nothing, but only usable when
                // it is a real paragraph (checked by the caller through
                // IsNewParagraph, and the rect must be non-empty).
            }
            var text = range.GetText(-1);
            if (string.IsNullOrWhiteSpace(text))
                return null;
            var rect = UnionRects(range.GetBoundingRectangles());
            if (rect.IsEmpty)
                return null;
            // A degenerate rect (a line or a point, not a paragraph —
            // company log #349: the chain once accepted a 1x1 rect)
            // is never a paragraph to read. Core's AcceptCandidate
            // rejects it too; this is the defense in depth here, so
            // the probe log shows the rejection at the source.
            if (rect.Width <= 1 || rect.Height <= 1)
            {
                WindowDiagnostics.AppendLine($"[Chain] degenerate rect rejected ({rect.X},{rect.Y},{rect.Width}x{rect.Height})");
                return null;
            }
            return new TextParagraph(text.Trim(), rect);
        }
        catch
        {
            // Any UIA failure is swallowed: a broken accessibility tree
            // must never crash the chain (or the app) — the chain just
            // tries the next offset, or ends.
            return null;
        }
    }

    /// <summary>Union of a range's line rects = the range's rect (the
    /// same helper as BlockTextHoverService.UnionRects, mirrored here
    /// so the working hover service is left untouched). Empty when the
    /// provider returns no usable rects.</summary>
    private static Rectangle UnionRects(Rectangle[]? rects)
    {
        var union = Rectangle.Empty;
        if (rects is null)
            return union;
        foreach (var rect in rects)
        {
            if (!rect.IsEmpty)
                union = union.IsEmpty ? rect : Rectangle.Union(union, rect);
        }
        return union;
    }
}
