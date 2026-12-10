// UIA word-frame probe (spike bước 0): walks a paragraph word by word with
// FlaUI ITextRange.MoveEndpointByUnit and records each word's frame. Runs on a
// background thread — UIA probing can block on a slow provider. Every step is
// guarded; a failure only logs and returns null, never crashes the listen session.

using System.Diagnostics;
using System.Drawing;
using FlaUI.Core;
using FlaUI.Core.Definitions;
using FlaUI.UIA3;

namespace TransPeek.OnPage;

// One probed word: its text, its screen frame (physical pixels), how many units
// the provider actually moved for the 1-word step, and whether the provider
// degraded to a larger unit (the "word" holds more than one word).
public sealed record WordFrame(string Text, Rectangle Rect, int Moved, bool Degraded);

// Whole probe: the paragraph's words, its rect, the owning process, how many
// words degraded, whether the walk was capped, and how long the probe took.
// WindowRect is the top-level window holding the paragraph (bước 4 — the
// overlay is clipped to it); Empty when the window could not be found.
// Anchor is the paragraph's own text range, cloned before the word walk —
// the scroll re-show re-reads its rect instead of probing a fixed point
// (the range tracks its text, so after a scroll its rects are the
// paragraph's new screen position); null when the probe had no range
// (paragraph fallback) or the clone failed.
public sealed record WordProbeResult(
    IReadOnlyList<WordFrame> Words,
    Rectangle ParagraphRect,
    string ProcessName,
    int DegradedCount,
    bool Truncated,
    double DurationMs,
    Rectangle WindowRect,
    ITextRange? Anchor = null);

public static class WordFrameProbe
{
    // Probe the paragraph at the given screen point (physical pixels). Same
    // acquisition as the chain's TryGetParagraphAt: FromPoint -> TextPattern ->
    // RangeFromPoint -> expand to Paragraph -> walk words. Fail CLOSED on pid 0
    // (unknown) or our own pid, like the chain: a missed probe just logs,
    // while probing our own UI would draw frames over the wrong text.
    public static WordProbeResult? Probe((int X, int Y) point, Rectangle paragraphRect, int maxWords)
    {
        // The captured paragraph rect (from selection/hover time) is logged
        // for comparison with the rect the provider returns now — a mismatch
        // means the provider's paragraph is not the captured one.
        OnPageSpikeLog.AppendLine($"[Probe] start point=({point.X},{point.Y}) capturedPara=({paragraphRect.X},{paragraphRect.Y},{paragraphRect.Width}x{paragraphRect.Height})");
        var sw = Stopwatch.StartNew();
        try
        {
            using var automation = new UIA3Automation();
            var element = automation.FromPoint(new Point(point.X, point.Y));
            if (element is null)
            {
                OnPageSpikeLog.AppendLine("[Probe] FromPoint null");
                return null;
            }
            var pid = element.Properties.ProcessId.ValueOrDefault;
            if (pid == 0 || pid == Environment.ProcessId)
            {
                OnPageSpikeLog.AppendLine($"[Probe] rejected pid={pid} (unknown or own window)");
                return null;
            }
            string processName;
            try { processName = Process.GetProcessById(pid).ProcessName; }
            catch { processName = "?"; }
            // Bước 4: the top-level window, for clipping the overlay
            // to the app window (computed once, used by the result
            // and by the paragraph fallback below).
            var windowRect = WindowRectOf(element);
            var pattern = ResolveTextPattern(automation, element, pid);
            if (pattern is null)
            {
                OnPageSpikeLog.AppendLine($"[Probe] no TextPattern pid={pid} [{processName}]");
                return ParagraphFallback(paragraphRect, processName, pid, sw, windowRect);
            }
            var range = pattern.RangeFromPoint(new Point(point.X, point.Y));
            if (range is null)
            {
                OnPageSpikeLog.AppendLine($"[Probe] RangeFromPoint null pid={pid} [{processName}]");
                return ParagraphFallback(paragraphRect, processName, pid, sw, windowRect);
            }
            try
            {
                range.ExpandToEnclosingUnit(TextUnit.Paragraph);
            }
            catch (Exception ex)
            {
                // No Paragraph unit: the range stays as-is (same rule as the chain).
                OnPageSpikeLog.AppendLine($"[Probe] ExpandToEnclosingUnit(Paragraph) failed: {ex.GetType().Name} — using range as-is");
            }
            var paraRect = UnionRects(range.GetBoundingRectangles());
            // Keep the paragraph's own range for the scroll re-show
            // (cloned before the walk below mutates the endpoints):
            // the range tracks its text, so after a scroll its rects
            // are the paragraph's new position. A failed clone just
            // means no anchor — the re-show falls back to FindText.
            ITextRange? anchor = null;
            try { anchor = range.Clone(); }
            catch (Exception ex)
            {
                OnPageSpikeLog.AppendLine($"[Probe] anchor clone failed: {ex.GetType().Name}");
            }
            var (raw, truncated) = WalkWords(range, maxWords);
            if (raw.Count == 0)
            {
                OnPageSpikeLog.AppendLine("[Probe] no words walked");
                return ParagraphFallback(paragraphRect, processName, pid, sw, windowRect);
            }
            var (words, degraded, medianHeight, medianCharWidth) = BuildWords(raw, truncated, maxWords);
            sw.Stop();
            OnPageSpikeLog.AppendLine($"[Probe] done pid={pid} [{processName}] words={words.Count} degraded={degraded} truncated={truncated} paraRect=({paraRect.X},{paraRect.Y},{paraRect.Width}x{paraRect.Height}) durationMs={sw.Elapsed.TotalMilliseconds:F0} medianH={medianHeight:F0} medianCharW={medianCharWidth:F1} v={OnPageSpikeLog.Version}");
            return new WordProbeResult(words, paraRect, processName, degraded, truncated, sw.Elapsed.TotalMilliseconds, windowRect, anchor);
        }
        catch (Exception ex)
        {
            sw.Stop();
            OnPageSpikeLog.AppendLine($"[Probe] failed: {ex.GetType().Name} {ex.Message}");
            return null;
        }
    }

    // Walk a paragraph range word by word (shared by the point
    // probe, the anchor re-probe and the FindText fallback): the
    // range is collapsed to its start, then End moves one word at
    // a time. Mutates the passed range — callers pass a clone when
    // they still need the original (the anchor).
    private static (List<(string Text, Rectangle Rect, int Moved)> Raw, bool Truncated) WalkWords(
        ITextRange range, int maxWords)
    {
        // Collapse to a degenerate range at the paragraph start, then expand
        // the End one word at a time (the UIA traversal pattern: each
        // MoveEndpointByUnit normalizes to Start, then moves End by one
        // unit — so one step from the current start is exactly one word,
        // unless the provider defers to a larger unit).
        range.MoveEndpointByRange(TextPatternRangeEndpoint.End, range, TextPatternRangeEndpoint.Start);
        // Walk pass: collect the raw words first — the degraded verdict
        // needs this run's own medians, so it is computed after the
        // walk, not per word.
        var raw = new List<(string Text, Rectangle Rect, int Moved)>();
        var truncated = false;
        while (raw.Count < maxWords)
        {
            int moved;
            try
            {
                moved = range.MoveEndpointByUnit(TextPatternRangeEndpoint.End, TextUnit.Word, 1);
            }
            catch (Exception ex)
            {
                OnPageSpikeLog.AppendLine($"[Probe] MoveEndpointByUnit failed at word {raw.Count}: {ex.GetType().Name}");
                break;
            }
            if (moved <= 0)
                break;
            string text;
            Rectangle rect;
            try
            {
                text = range.GetText(-1) ?? "";
                rect = UnionRects(range.GetBoundingRectangles());
            }
            catch (Exception ex)
            {
                OnPageSpikeLog.AppendLine($"[Probe] read failed at word {raw.Count}: {ex.GetType().Name}");
                break;
            }
            raw.Add((text, rect, moved));
            try
            {
                range.MoveEndpointByRange(TextPatternRangeEndpoint.Start, range, TextPatternRangeEndpoint.End);
            }
            catch (Exception ex)
            {
                OnPageSpikeLog.AppendLine($"[Probe] advance failed at word {raw.Count}: {ex.GetType().Name}");
                break;
            }
        }
        if (raw.Count >= maxWords)
            truncated = true;
        return (raw, truncated);
    }

    // Verdict pass over a walk's raw words: a frame is implausible
    // when it is far off this run's own typical line height or width
    // per character — calibrated on the 09/12 company log (Chrome/
    // Edge line-size frames like "." 598x100 or "ago" 1141x58;
    // Word's widest legit frame is 200px and a 64-char hash is
    // 469px, ~7px/char).
    private static (List<WordFrame> Words, int Degraded, double MedianHeight, double MedianCharWidth) BuildWords(
        List<(string Text, Rectangle Rect, int Moved)> raw, bool truncated, int maxWords)
    {
        // Split glued list markers first (this round): the medians
        // below are computed from the expanded list, so the split
        // frames count as words, not as one wide degraded token.
        var expanded = SplitLeadingMarkers(raw);
        var medianHeight = Median(expanded.Where(w => !w.Rect.IsEmpty).Select(w => (double)w.Rect.Height).ToList());
        var medianCharWidth = Median(expanded.Where(w => !w.Rect.IsEmpty && w.Text.Trim().Length > 0).Select(w => (double)w.Rect.Width / Math.Max(1, w.Text.Trim().Length)).ToList());
        var words = new List<WordFrame>();
        var degraded = 0;
        foreach (var (text, rect, moved) in expanded)
        {
            var trimmed = text.Trim();
            var widthPerChar = rect.IsEmpty ? 0 : (double)rect.Width / Math.Max(1, trimmed.Length);
            // Degraded when the provider fell back to a larger unit: the
            // trimmed "word" still holds a space (multi-word line), the
            // move count is not 1, there is no frame at all, or the frame
            // is absurd for its text (line-tall / line-wide for 1-3 chars).
            var isDegraded = moved != 1 || trimmed.Any(char.IsWhiteSpace) || rect.IsEmpty;
            if (expanded.Count >= 5)
            {
                if (rect.Height > 2 * medianHeight)
                    isDegraded = true;
                if (widthPerChar > Math.Max(3 * medianCharWidth, 25))
                    isDegraded = true;
            }
            if (isDegraded)
                degraded++;
            words.Add(new WordFrame(text, rect, moved, isDegraded));
            OnPageSpikeLog.AppendLine($"[Probe] word#{words.Count} moved={moved} degraded={isDegraded} rect=({rect.X},{rect.Y},{rect.Width}x{rect.Height}) text=\"{trimmed}\"");
        }
        if (truncated)
            OnPageSpikeLog.AppendLine($"[Probe] truncated at {maxWords} words");
        return (words, degraded, medianHeight, medianCharWidth);
    }

    // Split a leading list marker off the first word (this round):
    // Word returns the bullet glued to the first word ("• Kiểm")
    // while the spoken text splits them ("•", "Kiểm") — the glued
    // token holds a space, so it is marked degraded and the session
    // starts with wordDrawn=False (company log #349: bullet
    // paragraphs). The rect splits by character share (the marker
    // part is the marker plus the spaces after it); both parts keep
    // moved=1 and neither is degraded (no inner whitespace).
    private static List<(string Text, Rectangle Rect, int Moved)> SplitLeadingMarkers(
        List<(string Text, Rectangle Rect, int Moved)> raw)
    {
        var split = new List<(string Text, Rectangle Rect, int Moved)>(raw.Count + 1);
        foreach (var (text, rect, moved) in raw)
        {
            var trimmed = text.Trim();
            if (rect.Width >= 2 && TrySplitLeadingMarker(trimmed, out var marker, out var rest))
            {
                var markerLen = trimmed.Length - rest.Length;
                var markerWidth = Math.Clamp(
                    (int)Math.Round((double)rect.Width * markerLen / trimmed.Length),
                    1, rect.Width - 1);
                split.Add((marker, new Rectangle(rect.X, rect.Y, markerWidth, rect.Height), moved));
                split.Add((rest, new Rectangle(rect.X + markerWidth, rect.Y, rect.Width - markerWidth, rect.Height), moved));
                continue;
            }
            split.Add((text, rect, moved));
        }
        return split;
    }

    // A leading list marker glued to the first word ("• Kiểm"): the
    // marker char, then whitespace, then more text. No whitespace
    // (a hyphenated word, "*important*") means no split.
    private static bool TrySplitLeadingMarker(string trimmed, out string marker, out string rest)
    {
        marker = "";
        rest = "";
        if (trimmed.Length < 3)
            return false;
        var first = trimmed[0];
        if (first != '•' && first != '‣' && first != '⁃' && first != '·'
            && first != '–' && first != '—' && first != '-' && first != '*')
            return false;
        var i = 1;
        while (i < trimmed.Length && char.IsWhiteSpace(trimmed[i]))
            i++;
        if (i <= 1 || i >= trimmed.Length)
            return false;
        marker = trimmed[..1];
        rest = trimmed[i..];
        return true;
    }

    // Re-read the paragraph rect from a retained anchor range (the
    // paragraph's own range, cloned before the word walk): the range
    // tracks its text, so after a scroll its rects are the
    // paragraph's new screen position — no point probe, no wrong
    // paragraph. Empty when the paragraph is off-screen (no rects);
    // the anchor is still alive, so the caller keeps polling for
    // its return. Throws when the range went stale (the provider
    // rebuilt the tree); the caller drops the anchor and finds the
    // paragraph by its text.
    public static Rectangle AnchorRect(ITextRange anchor)
        => UnionRects(anchor.GetBoundingRectangles());

    // Re-probe the paragraph from its retained anchor range (scroll
    // re-show): clone the anchor (the walk mutates endpoints), walk
    // its words, and keep the ORIGINAL anchor in the result for the
    // next poll. The anchor's text is the paragraph being read, so
    // this can never land on a different paragraph. The process /
    // window come from the first probe (the anchor cannot tell us).
    public static WordProbeResult? ProbeFromAnchor(
        ITextRange anchor, string processName, Rectangle windowRect, int maxWords)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            ITextRange range;
            try { range = anchor.Clone(); }
            catch (Exception ex)
            {
                OnPageSpikeLog.AppendLine($"[Probe] anchor clone failed: {ex.GetType().Name}");
                return null;
            }
            var rect = UnionRects(range.GetBoundingRectangles());
            if (rect.IsEmpty)
            {
                OnPageSpikeLog.AppendLine("[Probe] anchor has no rect (off-screen)");
                return null;
            }
            var (raw, truncated) = WalkWords(range, maxWords);
            if (raw.Count == 0)
            {
                OnPageSpikeLog.AppendLine("[Probe] anchor walk found no words");
                return null;
            }
            var (words, degraded, medianHeight, medianCharWidth) = BuildWords(raw, truncated, maxWords);
            sw.Stop();
            OnPageSpikeLog.AppendLine($"[Probe] done anchor [{processName}] words={words.Count} degraded={degraded} truncated={truncated} paraRect=({rect.X},{rect.Y},{rect.Width}x{rect.Height}) durationMs={sw.Elapsed.TotalMilliseconds:F0} medianH={medianHeight:F0} medianCharW={medianCharWidth:F1} v={OnPageSpikeLog.Version}");
            return new WordProbeResult(words, rect, processName, degraded, truncated, sw.Elapsed.TotalMilliseconds, windowRect, anchor);
        }
        catch (Exception ex)
        {
            sw.Stop();
            OnPageSpikeLog.AppendLine($"[Probe] anchor probe failed: {ex.GetType().Name} {ex.Message}");
            return null;
        }
    }

    // Find the paragraph by its text (the anchor is lost — the
    // provider rebuilt the tree, or the first probe had no anchor):
    // search the document for the paragraph's opening words and
    // walk from there. Tries 6, then 4, then 3 opening words — a
    // longer search string is more distinctive (a repeated heading
    // can match a shorter one first), and a shorter one survives a
    // line break inside the opening words. The found range becomes
    // the new anchor, so the next re-show is anchor-driven again.
    public static WordProbeResult? ProbeByText(
        FlaUI.Core.Patterns.ITextPattern pattern, string searchText, string processName, Rectangle windowRect, int maxWords)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            var words = searchText.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            foreach (var take in new[] { 6, 4, 3 })
            {
                if (words.Length < take)
                    continue;
                var query = string.Join(" ", words.Take(take));
                ITextRange? found;
                try { found = pattern.DocumentRange.FindText(query, backward: false, ignoreCase: true); }
                catch (Exception ex)
                {
                    OnPageSpikeLog.AppendLine($"[Probe] FindText failed: {ex.GetType().Name}");
                    return null;
                }
                if (found is null)
                    continue;
                try { found.ExpandToEnclosingUnit(TextUnit.Paragraph); } catch { }
                ITextRange? anchor = null;
                try { anchor = found.Clone(); }
                catch (Exception ex)
                {
                    OnPageSpikeLog.AppendLine($"[Probe] FindText anchor clone failed: {ex.GetType().Name}");
                }
                var rect = UnionRects(found.GetBoundingRectangles());
                if (rect.IsEmpty)
                    continue;
                var (raw, truncated) = WalkWords(found, maxWords);
                if (raw.Count == 0)
                    continue;
                var (built, degraded, medianHeight, medianCharWidth) = BuildWords(raw, truncated, maxWords);
                sw.Stop();
                OnPageSpikeLog.AppendLine($"[Probe] done findtext words={take} [{processName}] words={built.Count} degraded={degraded} truncated={truncated} paraRect=({rect.X},{rect.Y},{rect.Width}x{rect.Height}) durationMs={sw.Elapsed.TotalMilliseconds:F0} medianH={medianHeight:F0} medianCharW={medianCharWidth:F1} v={OnPageSpikeLog.Version}");
                return new WordProbeResult(built, rect, processName, degraded, truncated, sw.Elapsed.TotalMilliseconds, windowRect, anchor);
            }
            OnPageSpikeLog.AppendLine("[Probe] FindText found no paragraph for the spoken words");
            return null;
        }
        catch (Exception ex)
        {
            sw.Stop();
            OnPageSpikeLog.AppendLine($"[Probe] FindText probe failed: {ex.GetType().Name} {ex.Message}");
            return null;
        }
    }

    // The paragraph rect at a point, light (bước 4): FromPoint ->
    // TextPattern -> RangeFromPoint -> expand to Paragraph -> union of
    // its bounding rects. No word walk (the scroll poll calls it
    // every 300ms), and silent — a per-poll log line would flood the
    // spike log. Null when the paragraph cannot be found; the caller
    // treats that as "moved" (hide, keep polling).
    public static Rectangle? ProbeParagraphRect((int X, int Y) point)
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
            var pattern = ResolveTextPattern(automation, element, pid, log: false);
            if (pattern is null)
                return null;
            var range = pattern.RangeFromPoint(new Point(point.X, point.Y));
            if (range is null)
                return null;
            try { range.ExpandToEnclosingUnit(TextUnit.Paragraph); } catch { }
            var rect = UnionRects(range.GetBoundingRectangles());
            return rect.IsEmpty ? null : rect;
        }
        catch
        {
            return null;
        }
    }

    // The top-level window holding the point (bước 4): walk Parent up
    // to ControlType.Window and take its BoundingRectangle. Empty when
    // the window cannot be found — the caller then falls back to the
    // monitor (no clipping). Silent, same as ProbeParagraphRect.
    public static Rectangle ProbeWindowRect((int X, int Y) point)
    {
        try
        {
            using var automation = new UIA3Automation();
            var element = automation.FromPoint(new Point(point.X, point.Y));
            if (element is null)
                return Rectangle.Empty;
            var pid = element.Properties.ProcessId.ValueOrDefault;
            if (pid == 0 || pid == Environment.ProcessId)
                return Rectangle.Empty;
            return WindowRectOf(element);
        }
        catch
        {
            return Rectangle.Empty;
        }
    }

    // Walk Parent up to the top-level window (ControlType.Window) and
    // return its bounding rect, or Empty when no window is found.
    // Every step is guarded — Parent / ControlType / BoundingRectangle
    // can throw on stale elements (FlaUI issue #348, same as the
    // ancestor walk in ResolveTextPattern). The element itself may
    // already be the window (depth 0 checks it first).
    private static Rectangle WindowRectOf(FlaUI.Core.AutomationElements.AutomationElement element)
    {
        var current = element;
        for (var depth = 0; depth <= 25; depth++)
        {
            try
            {
                if (current.ControlType == ControlType.Window)
                    return current.BoundingRectangle;
            }
            catch
            {
                return Rectangle.Empty;
            }
            FlaUI.Core.AutomationElements.AutomationElement? parent;
            try { parent = current.Parent; }
            catch { return Rectangle.Empty; }
            if (parent is null)
                return Rectangle.Empty;
            current = parent;
        }
        return Rectangle.Empty;
    }

    // Find a TextPattern for the point: the element itself first
    // (Word/Notepad expose it on the leaf), then its ancestors
    // (Chromium exposes one TextPattern for the whole page on the
    // document — the leaf text node has none; the 10/12 company log
    // is all "no TextPattern" on Chrome/Edge for exactly this), then
    // the focused element (the same source the selection monitor
    // uses). The focused pattern must belong to the same process as
    // the point — focus may have moved since the click. log: false
    // silences the "via ancestor/focused" lines for the 300ms poll.
    internal static FlaUI.Core.Patterns.ITextPattern? ResolveTextPattern(
        UIA3Automation automation, FlaUI.Core.AutomationElements.AutomationElement element, int pid, bool log = true)
    {
        FlaUI.Core.Patterns.ITextPattern? own = null;
        try { own = element.Patterns.Text.PatternOrDefault; }
        catch
        {
            // A broken pattern lookup falls through to the ancestors.
        }
        if (own is not null)
            return own;
        // Ancestor walk (FlaUI AutomationElement.Parent, raw-view
        // walker — FlaUI source, AutomationElement.cs): the document
        // is only a few levels up in Chromium. Bounded and guarded
        // per step — Parent can throw on stale elements (FlaUI
        // issue #348: Word throws "not supported" on Parent.Name).
        var current = element;
        for (var depth = 1; depth <= 25; depth++)
        {
            FlaUI.Core.AutomationElements.AutomationElement? parent;
            try { parent = current.Parent; }
            catch { break; }
            if (parent is null)
                break;
            current = parent;
            FlaUI.Core.Patterns.ITextPattern? ancestorPattern = null;
            try { ancestorPattern = current.Patterns.Text.PatternOrDefault; }
            catch { break; }
            if (ancestorPattern is not null)
            {
                if (log)
                    OnPageSpikeLog.AppendLine($"[Probe] TextPattern via ancestor depth={depth}");
                return ancestorPattern;
            }
        }
        // Focused element, same process only.
        try
        {
            var focused = automation.FocusedElement();
            if (focused is not null)
            {
                var focusedPid = focused.Properties.ProcessId.ValueOrDefault;
                if (focusedPid == pid)
                {
                    var focusedPattern = focused.Patterns.Text.PatternOrDefault;
                    if (focusedPattern is not null)
                    {
                        if (log)
                            OnPageSpikeLog.AppendLine("[Probe] TextPattern via focused element");
                        return focusedPattern;
                    }
                }
            }
        }
        catch
        {
            // Focused-element lookup failed: fall through to the paragraph fallback.
        }
        return null;
    }

    // No word frames could be read (no TextPattern anywhere, a null
    // range, or an empty walk): draw the paragraph rect the chain
    // captured at click time instead of nothing — one frame over the
    // whole paragraph, marked degraded, so Chrome/Edge at least show
    // the paragraph being read.
    private static WordProbeResult? ParagraphFallback(Rectangle capturedPara, string processName, int pid, Stopwatch sw, Rectangle windowRect)
    {
        if (capturedPara.IsEmpty)
        {
            OnPageSpikeLog.AppendLine("[Probe] no paragraph rect for fallback");
            return null;
        }
        sw.Stop();
        var frame = new WordFrame("", capturedPara, 0, true);
        OnPageSpikeLog.AppendLine($"[Probe] paragraph fallback rect=({capturedPara.X},{capturedPara.Y},{capturedPara.Width}x{capturedPara.Height})");
        OnPageSpikeLog.AppendLine($"[Probe] done pid={pid} [{processName}] words=1 degraded=1 truncated=False paraRect=({capturedPara.X},{capturedPara.Y},{capturedPara.Width}x{capturedPara.Height}) durationMs={sw.Elapsed.TotalMilliseconds:F0} medianH=0 medianCharW=0.0 v={OnPageSpikeLog.Version}");
        return new WordProbeResult(new[] { frame }, capturedPara, processName, 1, false, sw.Elapsed.TotalMilliseconds, windowRect);
    }

    // Union of a range's line rects = the range's rect (same helper as ContinuousListenController.UnionRects).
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

    // Median of a set (middle value, or the mean of the two middles); 0 when empty.
    private static double Median(List<double> values)
    {
        if (values.Count == 0)
            return 0;
        values.Sort();
        var n = values.Count;
        return n % 2 == 1 ? values[n / 2] : (values[n / 2 - 1] + values[n / 2]) / 2.0;
    }
}
