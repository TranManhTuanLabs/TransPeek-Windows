// On-page highlight session (bước 2): the WPM timer that follows
// the voice across the paragraph being read. One word per tick — the
// sentence fill is drawn from the word pointer, so the highlight
// moves with the voice instead of sitting on the whole paragraph.
// The voice (segments) owns the truth: the timer is an estimate, and
// every SpeechEnded re-syncs it to the segment boundary (the pointer
// law — the timer never passes the segment being spoken, and a lag
// is at most one short segment before it self-corrects). Pause
// freezes the pointer; stop clears it. Created on the UI thread and
// only touched from it (the DispatcherTimer lives there).

using System.Drawing;
using Microsoft.UI.Xaml;
using TransPeek.Core.ContinuousListen;
using TransPeek.Core.FastRead;

namespace TransPeek.OnPage;

public sealed class OnPageHighlightSession
{
    private readonly OnPageHighlightOverlay _overlay;
    private readonly DispatcherTimer _timer = new();
    private TokenIndexMap? _map;
    private WordProbeResult? _probe;
    // Probe word index where the spoken text starts (the probe walks
    // from the paragraph start, the spoken text can start mid-paragraph).
    private int _probeOffset;
    private int _wordIndex;
    // Exclusive end of the segment being spoken — the timer never
    // advances past it; the next segment's start moves it on.
    private int _segmentEnd = int.MaxValue;
    private int _pendingSegmentStart;
    private int _pendingSegmentEnd = int.MaxValue;
    private bool _hasPendingBoundary;
    private int _sentenceIndex = -1;
    private bool _started;
    // The paragraph's sentence clusters (bước 3): the group of
    // sentences around the current one, for the cluster fill and the
    // Line-follows-Paragraph bar. Computed once per paragraph.
    private IReadOnlyList<TokenRange>? _clusters;

    // Which unit the vertical bar follows (bước 5: read live from
    // Settings at draw time, so the picker takes effect at once —
    // "Sentence" / "Paragraph" / "Block", anything else falls back
    // to Sentence in the style helper).
    private string LineFollows => OnPageHighlightStyle.LineFollows;

    public OnPageHighlightSession(OnPageHighlightOverlay overlay)
    {
        _overlay = overlay;
        _timer.Tick += OnTick;
    }

    // Start following a paragraph: build its sentence map, align the
    // probe words to the spoken words, reset the pointer to word 0,
    // and draw the first sentence at once (no flash of the spike's
    // static drawing before the first tick).
    public void Start(string spokenText, WordProbeResult probe)
    {
        _map = RsvpEngine.BuildTokenMap(spokenText, App.Settings.RsvpWpm, 1);
        _probe = probe;
        // Bước 3: the paragraph's sentence clusters (for the cluster
        // fill and the Line-follows-Paragraph bar).
        _clusters = SentenceClusters.ClusterRanges(spokenText, _map);
        // No match (-1) means 0 here (assume aligned — a chain
        // paragraph speaks its whole text); TryAlignProbe keeps the
        // -1 (a re-probe that does not match is a different paragraph).
        _probeOffset = Math.Max(0, FindProbeOffset(_map.Words, probe.Words));
        _wordIndex = 0;
        _sentenceIndex = -1;
        _segmentEnd = int.MaxValue;
        _started = true;
        if (_hasPendingBoundary)
        {
            _hasPendingBoundary = false;
            ApplyBoundary(_pendingSegmentStart, _pendingSegmentEnd);
        }
        _timer.Interval = PerWordDelay(App.Settings.RsvpWpm);
        _timer.Start();
        _sentenceIndex = _map.TotalWords == 0 ? -1 : _map.SentenceIndexForWord(0);
        UpdateHighlight();
    }

    // Check whether a fresh probe is the same paragraph (bước 4):
    // the first 3 spoken words must match the probed words at some
    // offset, and the next 3 must match too (the first 3 alone could
    // coincide with another paragraph — a repeated heading). Returns
    // the probe offset, or -1 when the words do not match (a
    // different paragraph — the overlay stays hidden instead of
    // highlighting the wrong text).
    public int TryAlignProbe(WordProbeResult probe)
    {
        if (!_started || _map is null)
            return -1;
        var offset = FindProbeOffset(_map.Words, probe.Words);
        if (offset < 0)
            return -1;
        // Verify the next words too (up to 3 more, or fewer when the
        // text is short) — the first 3 matching by coincidence is not
        // enough to trust the frames.
        var verify = Math.Min(3, Math.Min(_map.Words.Count - 3, probe.Words.Count - offset - 3));
        for (var i = 0; i < verify; i++)
        {
            if (!string.Equals(_map.Words[3 + i].Trim(), probe.Words[offset + 3 + i].Text.Trim(), StringComparison.OrdinalIgnoreCase))
                return -1;
        }
        return offset;
    }

    // Swap in fresh frames after the page scrolled/moved (bước 4):
    // the pointer keeps its place — the voice kept reading while the
    // overlay was hidden, so the highlight resumes from where the
    // timer is, not from the paragraph start. The caller verified the
    // probe is the same paragraph (TryAlignProbe) before calling.
    public void RealignProbe(WordProbeResult probe, int probeOffset)
    {
        if (!_started || _map is null)
            return;
        _probe = probe;
        _probeOffset = probeOffset;
        _sentenceIndex = _map.SentenceIndexForWord(_wordIndex);
        UpdateHighlight();
    }

    // A segment started speaking: the timer's boundary moves to it.
    // Can arrive before the probe result (the first segment speaks
    // before the probe returns) — then it is remembered and applied
    // when Start runs.
    public void SetSegmentBoundary(int startWord, int endWordExclusive)
    {
        if (!_started || _map is null)
        {
            _pendingSegmentStart = startWord;
            _pendingSegmentEnd = endWordExclusive;
            _hasPendingBoundary = true;
            return;
        }
        ApplyBoundary(startWord, endWordExclusive);
    }

    // Freeze the pointer (the voice paused) — the highlight stays
    // where the voice stopped, per the pause-keeps-highlight law.
    public void Pause() => _timer.Stop();

    // Resume the timer from the frozen pointer.
    public void Resume()
    {
        if (_started && !_timer.IsEnabled)
            _timer.Start();
    }

    // End the session: stop the timer and drop the map/probe, so a
    // stray tick can never draw over the next session.
    public void Stop()
    {
        _started = false;
        _timer.Stop();
        _map = null;
        _probe = null;
        _clusters = null;
        _sentenceIndex = -1;
        _segmentEnd = int.MaxValue;
        _hasPendingBoundary = false;
    }

    // Move the boundary to the new segment and snap the pointer to
    // its start when it lags behind (the voice moved on while the
    // timer was slow). The pointer never moves backwards.
    private void ApplyBoundary(int startWord, int endWordExclusive)
    {
        _segmentEnd = endWordExclusive;
        if (_map is null)
            return;
        if (_wordIndex < startWord)
        {
            _wordIndex = startWord;
            var sentence = _map.SentenceIndexForWord(_wordIndex);
            if (sentence != _sentenceIndex)
            {
                _sentenceIndex = sentence;
                UpdateHighlight();
            }
        }
    }

    // One tick: advance one word, unless the pointer already sits at
    // the segment end — then wait here until the next segment starts
    // (its boundary moves the end on). The word fill + underline
    // follow the pointer, so redraw on every tick (bước 3); the
    // sentence index is the sentence holding the new word.
    private void OnTick(object? sender, object e)
    {
        if (!_started || _map is null)
            return;
        if (_wordIndex + 1 >= _segmentEnd)
            return;
        _wordIndex++;
        var sentence = _map.SentenceIndexForWord(_wordIndex);
        if (sentence != _sentenceIndex)
            _sentenceIndex = sentence;
        UpdateHighlight();
    }

    // Draw the current sentence + word + cluster + vertical bar from
    // the pointer. The sentence's frames are the probed word frames
    // in its range (shifted by the alignment offset); the probe caps
    // at 60 words, so a sentence past the probed words has no frames
    // — the overlay then clears the sentence/word fill and only the
    // block fill + line stay. The current word (bước 3: the pointer's
    // word, one word per tick) is skipped when its frame is degraded
    // — the sentence fill still shows, the word just has no
    // single-word frame.
    private void UpdateHighlight()
    {
        if (!_started || _map is null || _probe is null || _sentenceIndex < 0)
            return;
        var range = _map.SentenceRange(_sentenceIndex);
        var sentenceFrames = FramesForRange(range);
        var sentenceRect = UnionOfFrames(sentenceFrames);
        // Bước 3: the word fill follows the timer pointer, and the
        // cluster fill is the group of sentences around the current
        // one (only when the paragraph holds more than one cluster).
        var wordRect = WordRectFor(_wordIndex);
        var clusterRect = ClusterRectFor(range);
        var lineRect = FollowedLineRect(sentenceRect, clusterRect);
        _overlay.UpdateHighlight(new HighlightFrame(sentenceFrames, wordRect, clusterRect, lineRect));
    }

    // The probed frames of a word range (physical px), skipping empty
    // and degraded frames (a degraded frame is a guess, never a
    // highlight).
    private List<Rectangle> FramesForRange(TokenRange range)
    {
        var frames = new List<Rectangle>();
        if (_probe is null)
            return frames;
        for (var i = 0; i < range.WordCount; i++)
        {
            var probeIndex = _probeOffset + range.StartWordIndex + i;
            if (probeIndex < 0 || probeIndex >= _probe.Words.Count)
                continue;
            var frame = _probe.Words[probeIndex];
            if (!frame.Degraded && !frame.Rect.IsEmpty)
                frames.Add(frame.Rect);
        }
        return frames;
    }

    // The probed frame of one word (physical px), or Empty when its
    // frame is degraded / missing.
    private Rectangle WordRectFor(int wordIndex)
    {
        if (_probe is null)
            return Rectangle.Empty;
        var probeIndex = _probeOffset + wordIndex;
        if (probeIndex < 0 || probeIndex >= _probe.Words.Count)
            return Rectangle.Empty;
        var frame = _probe.Words[probeIndex];
        return frame.Degraded || frame.Rect.IsEmpty ? Rectangle.Empty : frame.Rect;
    }

    // The cluster holding a sentence (physical px): the union of its
    // sentences' frames. Empty when the paragraph has a single
    // cluster (the block fill covers it) or when no frame exists.
    private Rectangle ClusterRectFor(TokenRange sentence)
    {
        if (_clusters is null || _clusters.Count <= 1)
            return Rectangle.Empty;
        foreach (var cluster in _clusters)
        {
            if (sentence.StartWordIndex >= cluster.StartWordIndex
                && sentence.StartWordIndex < cluster.StartWordIndex + cluster.WordCount)
                return UnionOfFrames(FramesForRange(cluster));
        }
        return Rectangle.Empty;
    }

    // The vertical bar's rect (physical px): it follows the chosen
    // unit (Line follows), falling back unit -> sentence -> cluster,
    // never block (spec §4). The block rect is only used when the
    // picker explicitly says Block. Empty when no unit has a frame
    // (no bar is drawn).
    private Rectangle FollowedLineRect(Rectangle sentenceRect, Rectangle clusterRect)
    {
        if (_probe is null)
            return Rectangle.Empty;
        var tried = new HashSet<string>(StringComparer.Ordinal);
        foreach (var unit in new[] { LineFollows, "Sentence", "Paragraph" })
        {
            if (!tried.Add(unit))
                continue;
            var unitRect = unit switch
            {
                "Block" => _probe.ParagraphRect,
                "Paragraph" => clusterRect,
                _ => sentenceRect,
            };
            if (!unitRect.IsEmpty)
                return LineRectFor(unitRect);
        }
        return Rectangle.Empty;
    }

    // A unit's rect as a vertical bar in the gutter left of the
    // block: 1.75pt wide, its right edge 2pt left of the text,
    // spanning the unit's height. (Step 1 drew 1.75 DIPs; the spec is
    // 1.75pt — the difference is a fraction of a pixel at 100% DPI,
    // corrected here.)
    private Rectangle LineRectFor(Rectangle unitRect)
    {
        var scale = _overlay.DpiScale;
        var widthPx = Math.Max(1, (int)Math.Round(1.75 * 4.0 / 3.0 * scale));
        var gapPx = (int)Math.Round(2.0 * 4.0 / 3.0 * scale);
        var paraLeft = _probe!.ParagraphRect.Left;
        return new Rectangle(paraLeft - gapPx - widthPx, unitRect.Y, widthPx, unitRect.Height);
    }

    // The bounding box of a list of frames, or Empty when there is none.
    private static Rectangle UnionOfFrames(IReadOnlyList<Rectangle> frames)
    {
        if (frames.Count == 0)
            return Rectangle.Empty;
        var left = frames[0].Left;
        var top = frames[0].Top;
        var right = frames[0].Right;
        var bottom = frames[0].Bottom;
        foreach (var frame in frames)
        {
            left = Math.Min(left, frame.Left);
            top = Math.Min(top, frame.Top);
            right = Math.Max(right, frame.Right);
            bottom = Math.Max(bottom, frame.Bottom);
        }
        return new Rectangle(left, top, right - left, bottom - top);
    }

    // The probe walks from the paragraph start, but the spoken text
    // can start mid-paragraph (a selection): find where the spoken
    // words begin in the probed words by matching the first 3 spoken
    // words (trimmed, case-insensitive — UIA text and the spoken text
    // come from the same provider but whitespace can differ). No
    // match: -1 (the caller decides — Start assumes 0, TryAlignProbe
    // treats it as a different paragraph).
    private static int FindProbeOffset(IReadOnlyList<string> spokenWords, IReadOnlyList<WordFrame> probeWords)
    {
        if (spokenWords.Count == 0 || probeWords.Count == 0)
            return -1;
        var take = Math.Min(3, spokenWords.Count);
        for (var start = 0; start + take <= probeWords.Count; start++)
        {
            var match = true;
            for (var i = 0; i < take; i++)
            {
                if (!string.Equals(spokenWords[i].Trim(), probeWords[start + i].Text.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    match = false;
                    break;
                }
            }
            if (match)
            {
                if (start != 0)
                    OnPageSpikeLog.AppendLine($"[Spike] align offset={start}");
                return start;
            }
        }
        OnPageSpikeLog.AppendLine("[Spike] align no match, offset=0");
        return -1;
    }

    // One word at the reader's WPM — the same formula as the Style 2
    // line delay (words * 60000 / WPM, floored at 10 ms), for one word.
    private static TimeSpan PerWordDelay(int wpm)
        => TimeSpan.FromMilliseconds(Math.Max(RsvpEngine.MinSlideMs, 60000.0 / Math.Max(1, wpm)));
}
