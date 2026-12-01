// WordPlayer (SwiftRead, step 1 — branch feature/wordplayer-tokenize).
// The shared word pointer + the two pacing drivers, as pure logic.
// NOT wired into the view model yet (steps 2/3 do that) — the old
// timer / speech paths in RsvpReaderViewModel still run the read.
// Behaviour mirrors the view model exactly: same advance rules (next
// slide / line per tick, next phrase per SpeechEnded), same finish
// order, same generation guard against stale SpeechEnded, same
// speech-failure fallback to the timer for the unit.

namespace TransPeek.Core.FastRead;

public sealed class WordPlayer : IWordPlayer
{
    private readonly IWordPlayerClock _clock;
    private readonly IWordPlayerSpeaker _speaker;
    private WordPlayerInput? _input;
    private int _currentWordIndex;
    private bool _playing;
    private bool _finished;
    private bool _speechEnabled;
    // Speech generation: each spoken phrase bumps it, so a SpeechEnded
    // arriving for an older utterance (after a seek/stop) is ignored.
    private int _speechGeneration;
    private int _expectedSpeechGeneration;

    public int CurrentWordIndex => _currentWordIndex;
    public bool IsPlaying => _playing;
    public bool IsFinished => _finished;
    public bool SpeechEnabled => _speechEnabled;

    public event Action<int>? WordAdvanced;
    public event Action? Finished;
    public event Action? SpeechStarting;

    public WordPlayer(IWordPlayerClock clock, IWordPlayerSpeaker speaker)
    {
        _clock = clock;
        _speaker = speaker;
        _clock.Tick += OnTick;
        _speaker.SpeechEnded += OnSpeechEnded;
    }

    public void Load(WordPlayerInput input)
    {
        _clock.Stop();
        StopSpeech();
        _input = input;
        _currentWordIndex = 0;
        _playing = false;
        _finished = false;
        _speechEnabled = false;
    }

    public void Play()
    {
        if (_input is null || _input.Map.TotalWords == 0)
            return;
        if (_finished)
        {
            // Playing after a finish starts a NEW read from word 0.
            _finished = false;
            SetWordIndex(0);
        }
        if (_playing)
            return;
        _playing = true;
        RestartPacing();
    }

    public void Pause()
    {
        if (!_playing)
            return;
        _playing = false;
        _clock.Stop();
        StopSpeech();
    }

    public void SeekToWord(int wordIndex)
    {
        if (_input is null || _input.Map.TotalWords == 0)
            return;
        _finished = false;
        SetWordIndex(Math.Clamp(wordIndex, 0, _input.Map.TotalWords - 1));
        _clock.Stop();
        StopSpeech();
        if (_playing)
            RestartPacing();
    }

    public void SetSpeechEnabled(bool enabled)
    {
        if (enabled == _speechEnabled)
            return;
        _speechEnabled = enabled;
        if (_playing)
            RestartPacing();
    }

    // Restart the pacing for the current word after a change (play /
    // seek / style / speech toggle): speech speaks the phrase
    // containing the word, otherwise the timer paces the unit.
    private void RestartPacing()
    {
        _clock.Stop();
        if (_speechEnabled && _input is not null && _input.Phrases.Count > 0)
        {
            _ = SpeakCurrentPhraseAsync();
        }
        else
        {
            StopSpeech();
            if (_input is not null)
                _clock.Interval = _input.UnitDelayForWord(_currentWordIndex);
            _clock.Start();
        }
    }

    // Speak the phrase containing the current word (one utterance, so
    // the voice never stutters between words). A failed speak falls
    // back to the timer for this unit, so the read keeps moving.
    private async Task SpeakCurrentPhraseAsync()
    {
        if (_input is null || !_playing || !_speechEnabled || _input.Phrases.Count == 0)
            return;
        var generation = ++_speechGeneration;
        _expectedSpeechGeneration = generation;
        var phrase = _input.Phrases[_input.Map.PhraseIndexForWord(_currentWordIndex)];
        SpeechStarting?.Invoke();
        var spoken = await _speaker.SpeakAsync(phrase.Text, _input.LanguageCode);
        if (!spoken && generation == _expectedSpeechGeneration && _playing && _speechEnabled)
        {
            _clock.Interval = _input.UnitDelayForWord(_currentWordIndex);
            _clock.Start();
        }
    }

    // A spoken phrase ended on its own: advance one phrase and speak
    // the next (the speech is the pacing clock while sound is on).
    private void OnSpeechEnded()
        => AdvanceAfterSpeechEnded(_expectedSpeechGeneration);

    private void AdvanceAfterSpeechEnded(int generation)
    {
        if (_input is null || generation != _expectedSpeechGeneration || !_playing || !_speechEnabled)
            return;
        if (_speaker.IsSpeaking)
            return;
        if (_input.Phrases.Count == 0)
            return;
        var phraseIndex = _input.Map.PhraseIndexForWord(_currentWordIndex);
        if (phraseIndex + 1 >= _input.Phrases.Count)
        {
            Finish();
            return;
        }
        SetWordIndex(_input.Phrases[phraseIndex + 1].StartWordIndex);
        if (_playing)
            _ = SpeakCurrentPhraseAsync();
    }

    // One timer tick: advance one unit (slide or line) and re-arm the
    // interval for the new unit — the per-unit delay, like the view
    // model re-arms _timer.Interval in AdvanceSlide / AdvanceLine.
    private void OnTick()
    {
        if (_input is null || !_playing)
            return;
        var units = _input.AdvanceBy == WordPlayerAdvance.Slide ? _input.Map.Slides : _input.Map.Lines;
        if (units.Count == 0)
        {
            Finish();
            return;
        }
        var index = _input.AdvanceBy == WordPlayerAdvance.Slide
            ? _input.Map.SlideIndexForWord(_currentWordIndex)
            : _input.Map.LineIndexForWord(_currentWordIndex);
        if (index + 1 >= units.Count)
        {
            Finish();
            return;
        }
        SetWordIndex(units[index + 1].StartWordIndex);
        _clock.Interval = _input.UnitDelayForWord(_currentWordIndex);
    }

    // Stop any speech and invalidate the pending SpeechEnded, so it
    // cannot advance the read after the stop.
    private void StopSpeech()
    {
        _speechGeneration++;
        _speaker.Stop();
    }

    private void Finish()
    {
        _playing = false;
        _clock.Stop();
        StopSpeech();
        _finished = true;
        Finished?.Invoke();
    }

    // The one pointer move: only fires when the word actually changes.
    private void SetWordIndex(int wordIndex)
    {
        if (wordIndex == _currentWordIndex)
            return;
        _currentWordIndex = wordIndex;
        WordAdvanced?.Invoke(wordIndex);
    }
}
