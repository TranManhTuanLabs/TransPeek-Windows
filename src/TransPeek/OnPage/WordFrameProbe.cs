// UIA word-frame probe (spike bước 0): walks a paragraph word by word with
// FlaUI ITextRange.MoveEndpointByUnit and records each word's frame. Runs on a
// background thread — UIA probing can block on a slow provider. Every step is
// guarded; a failure only logs and returns null, never crashes the listen session.

using System.Diagnostics;
using System.Drawing;
using FlaUI.Core.Definitions;
using FlaUI.UIA3;

namespace TransPeek.OnPage;

// One probed word: its text, its screen frame (physical pixels), how many units
// the provider actually moved for the 1-word step, and whether the provider
// degraded to a larger unit (the "word" holds more than one word).
public sealed record WordFrame(string Text, Rectangle Rect, int Moved, bool Degraded);

// Whole probe: the paragraph's words, its rect, the owning process, how many
// words degraded, whether the walk was capped, and how long the probe took.
public sealed record WordProbeResult(
    IReadOnlyList<WordFrame> Words,
    Rectangle ParagraphRect,
    string ProcessName,
    int DegradedCount,
    bool Truncated,
    double DurationMs);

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
            var pattern = element.Patterns.Text.PatternOrDefault;
            if (pattern is null)
            {
                OnPageSpikeLog.AppendLine($"[Probe] no TextPattern pid={pid} [{processName}]");
                return null;
            }
            var range = pattern.RangeFromPoint(new Point(point.X, point.Y));
            if (range is null)
            {
                OnPageSpikeLog.AppendLine($"[Probe] RangeFromPoint null pid={pid} [{processName}]");
                return null;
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
            // Collapse to a degenerate range at the paragraph start, then expand
            // the End one word at a time (the UIA traversal pattern: each
            // MoveEndpointByUnit normalizes to Start, then moves End by one
            // unit — so one step from the current start is exactly one word,
            // unless the provider defers to a larger unit).
            range.MoveEndpointByRange(TextPatternRangeEndpoint.End, range, TextPatternRangeEndpoint.Start);
            var words = new List<WordFrame>();
            var degraded = 0;
            var truncated = false;
            while (words.Count < maxWords)
            {
                int moved;
                try
                {
                    moved = range.MoveEndpointByUnit(TextPatternRangeEndpoint.End, TextUnit.Word, 1);
                }
                catch (Exception ex)
                {
                    OnPageSpikeLog.AppendLine($"[Probe] MoveEndpointByUnit failed at word {words.Count}: {ex.GetType().Name}");
                    break;
                }
                if (moved <= 0)
                    break;
                var text = range.GetText(-1) ?? "";
                var rect = UnionRects(range.GetBoundingRectangles());
                // Degraded when the provider fell back to a larger unit: the
                // trimmed "word" still holds a space (multi-word line), the
                // move count is not 1, or there is no frame at all.
                var isDegraded = moved != 1 || text.Trim().Any(char.IsWhiteSpace) || rect.IsEmpty;
                if (isDegraded)
                    degraded++;
                words.Add(new WordFrame(text, rect, moved, isDegraded));
                OnPageSpikeLog.AppendLine($"[Probe] word#{words.Count} moved={moved} degraded={isDegraded} rect=({rect.X},{rect.Y},{rect.Width}x{rect.Height}) text=\"{text.Trim()}\"");
                try
                {
                    range.MoveEndpointByRange(TextPatternRangeEndpoint.Start, range, TextPatternRangeEndpoint.End);
                }
                catch (Exception ex)
                {
                    OnPageSpikeLog.AppendLine($"[Probe] advance failed at word {words.Count}: {ex.GetType().Name}");
                    break;
                }
            }
            if (words.Count >= maxWords)
            {
                truncated = true;
                OnPageSpikeLog.AppendLine($"[Probe] truncated at {maxWords} words");
            }
            sw.Stop();
            OnPageSpikeLog.AppendLine($"[Probe] done pid={pid} [{processName}] words={words.Count} degraded={degraded} truncated={truncated} paraRect=({paraRect.X},{paraRect.Y},{paraRect.Width}x{paraRect.Height}) durationMs={sw.Elapsed.TotalMilliseconds:F0}");
            return new WordProbeResult(words, paraRect, processName, degraded, truncated, sw.Elapsed.TotalMilliseconds);
        }
        catch (Exception ex)
        {
            sw.Stop();
            OnPageSpikeLog.AppendLine($"[Probe] failed: {ex.GetType().Name} {ex.Message}");
            return null;
        }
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
}
