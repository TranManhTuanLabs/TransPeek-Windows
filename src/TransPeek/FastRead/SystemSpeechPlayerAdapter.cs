// Speaker adapter for WordPlayer (SwiftRead, step 3 — branch
// feature/wordplayer-tokenize): the player's speech driver, backed
// by SystemSpeechService. The service is settable (the host wires
// it after construction); with no service SpeakAsync reports
// failure, so the player falls back to the timer — the same rule
// as the old UsePhraseSpeech. SpeechEnded may arrive off the UI
// thread (MediaEnded), so it is re-raised on the queue captured
// at construction, like the old OnSpeechEnded did.
//
// Auto-switch (Layer 2, mac parity — Manh 2026-12-12): a phrase is
// split into language segments and spoken one utterance per
// segment, so the reader switches voices mid-phrase like
// click-to-listen does. The player still sees one utterance per
// phrase: SpeechEnded fires only after the last segment. WordPlayer
// itself is untouched.

using Microsoft.UI.Dispatching;
using TransPeek.Core.ContinuousListen;
using TransPeek.Core.FastRead;
using TransPeek.Services;

namespace TransPeek.FastRead;

public sealed class SystemSpeechPlayerAdapter : IWordPlayerSpeaker
{
    private readonly DispatcherQueue? _dispatcherQueue;
    private SystemSpeechService? _service;
    // Queued segments of the phrase being spoken + the epoch they
    // belong to: a new SpeakAsync or Stop bumps the epoch, so a
    // stale segment continuation never speaks after a seek/pause.
    private IReadOnlyList<LanguageSegment> _segments = [];
    private int _segmentIndex = -1;
    private int _epoch;

    public event Action? SpeechEnded;

    public SystemSpeechService? Service
    {
        get => _service;
        set
        {
            if (_service == value)
                return;
            if (_service is not null)
                _service.SpeechEnded -= OnServiceSpeechEnded;
            _service = value;
            _epoch++;
            _segments = [];
            _segmentIndex = -1;
            if (_service is not null)
                _service.SpeechEnded += OnServiceSpeechEnded;
        }
    }

    // True while a phrase queue is active, including the synthesis
    // gap between segments — the player must not advance early.
    public bool IsSpeaking => _segmentIndex >= 0 || _service?.IsSpeaking == true;

    public SystemSpeechPlayerAdapter()
        => _dispatcherQueue = DispatcherQueue.GetForCurrentThread();

    // Speak one phrase as language segments (auto-switch): the
    // first segment starts now, the rest queue behind SpeechEnded.
    // Returns false when nothing could start — the player then
    // falls back to the timer for this phrase.
    public async Task<bool> SpeakAsync(string text, string languageCode)
    {
        if (_service is null)
            return false;
        var epoch = ++_epoch;
        var candidates = SystemSpeechService.ListeningCandidates();
        var segmentation = LanguageSegmenter.Segment(
            text, languageCode, candidates,
            SystemSpeechService.ListeningCoreLanguages());
        _segments = segmentation.Segments;
        SystemSpeechService.LogAutoSwitch(candidates, languageCode, segmentation, "reader");
        _segmentIndex = -1;
        if (_segments.Count == 0)
            return false;
        return await SpeakSegmentAsync(0, epoch);
    }

    public void Stop()
    {
        _epoch++;
        _segments = [];
        _segmentIndex = -1;
        _service?.Stop();
    }

    // Speak the queued segment at index; a failed start ends the
    // phrase (SpeechEnded) instead of stalling the read, except for
    // the first segment, whose failure the caller reports.
    private async Task<bool> SpeakSegmentAsync(int index, int epoch)
    {
        _segmentIndex = index;
        var segment = _segments[index];
        var ok = await _service!.SpeakAsync(segment.Text, segment.Language);
        if (epoch != _epoch)
            return ok;
        if (!ok)
        {
            _segments = [];
            _segmentIndex = -1;
            if (index > 0)
                SpeechEnded?.Invoke();
        }
        return ok;
    }

    private void OnServiceSpeechEnded(object? sender, EventArgs e)
    {
        if (_dispatcherQueue is null)
            AdvanceQueue();
        else
            _dispatcherQueue.TryEnqueue(AdvanceQueue);
    }

    // One segment ended: speak the next queued segment, or report
    // the phrase ended to the player when the queue is done.
    private void AdvanceQueue()
    {
        if (_segmentIndex < 0)
            return;
        if (_segmentIndex + 1 < _segments.Count)
        {
            _ = SpeakSegmentAsync(_segmentIndex + 1, _epoch);
            return;
        }
        _segments = [];
        _segmentIndex = -1;
        SpeechEnded?.Invoke();
    }
}
