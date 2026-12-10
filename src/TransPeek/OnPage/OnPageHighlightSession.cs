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
        _probeOffset = FindProbeOffset(_map.Words, probe.Words);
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
    // (its boundary moves the end on). The sentence fill only moves
    // when the pointer crosses into a new sentence.
    private void OnTick()
    {
        if (!_started || _map is null)
            return;
        if (_wordIndex + 1 >= _segmentEnd)
            return;
        _wordIndex++;
        var sentence = _map.SentenceIndexForWord(_wordIndex);
        if (sentence == _sentenceIndex)
            return;
        _sentenceIndex = sentence;
        UpdateHighlight();
    }

    // Draw the current sentence + its first word from the pointer.
    // The sentence's frames are the probed word frames in its range
    // (shifted by the alignment offset); the probe caps at 60 words,
    // so a sentence past the probed words has no frames — the block
    // fill stays, the sentence fill just does not move. The current
    // word (step 2: the sentence's first word, the reader's rule) is
    // skipped when its frame is degraded — the sentence fill still
    // shows, the word just has no single-word frame.
    private void UpdateHighlight()
    {
        if (!_started || _map is null || _probe is null || _sentenceIndex < 0)
            return;
        var range = _map.SentenceRange(_sentenceIndex);
        var frames = new List<Rectangle>();
        for (var i = 0; i < range.WordCount; i++)
        {
            var probeIndex = _probeOffset + range.StartWordIndex + i;
            if (probeIndex < 0 || probeIndex >= _probe.Words.Count)
                continue;
            var rect = _probe.Words[probeIndex].Rect;
            if (!rect.IsEmpty)
                frames.Add(rect);
        }
        var wordRect = Rectangle.Empty;
        var firstProbeIndex = _probeOffset + range.StartWordIndex;
        if (firstProbeIndex >= 0 && firstProbeIndex < _probe.Words.Count)
        {
            var first = _probe.Words[firstProbeIndex];
            if (!first.Degraded && !first.Rect.IsEmpty)
                wordRect = first.Rect;
        }
        _overlay.UpdateHighlight(frames, wordRect);
    }

    // The probe walks from the paragraph start, but the spoken text
    // can start mid-paragraph (a selection): find where the spoken
    // words begin in the probed words by matching the first 3 spoken
    // words (trimmed, case-insensitive — UIA text and the spoken text
    // come from the same provider but whitespace can differ). No
    // match: 0 (assume aligned — a chain paragraph speaks its whole
    // text).
    private static int FindProbeOffset(IReadOnlyList<string> spokenWords, IReadOnlyList<WordFrame> probeWords)
    {
        if (spokenWords.Count == 0 || probeWords.Count == 0)
            return 0;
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
        return 0;
    }

    // One word at the reader's WPM — the same formula as the Style 2
    // line delay (words * 60000 / WPM, floored at 10 ms), for one word.
    private static TimeSpan PerWordDelay(int wpm)
        => TimeSpan.FromMilliseconds(Math.Max(RsvpEngine.MinSlideMs, 60000.0 / Math.Max(1, wpm)));
}
