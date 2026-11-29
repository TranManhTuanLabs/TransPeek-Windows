// Tests for WordPlayer (SwiftRead, step 1 — branch
// feature/wordplayer-tokenize): the shared word pointer + the two
// drivers, driven by a fake clock and a fake speaker. The player is
// NOT wired into the view model yet — these tests prove the pointer
// rules alone (advance / pause-resume / seek / stale-ended /
// speech-failure fallback) before any old path migrates onto it.

using TransPeek.Core.FastRead;
using Xunit;

namespace TransPeek.Tests;

public sealed class WordPlayerTests
{
    // 14 words: phrase 0 = "One two three." (3), phrase 1 = the rest
    // (11); lines = (0,12) + (12,2); slides (chunk 1) = 1 word each.
    private const string Sample = "One two three. Four five six seven eight nine ten eleven twelve thirteen fourteen.";

    private sealed class FakeClock : IWordPlayerClock
    {
        public event Action? Tick;
        public TimeSpan Interval { get; set; }
        public bool Running { get; private set; }
        public void Start() => Running = true;
        public void Stop() => Running = false;
        public void FireTick() => Tick?.Invoke();
    }

    private sealed class FakeSpeaker : IWordPlayerSpeaker
    {
        public event Action? SpeechEnded;
        public List<(string Text, string Language)> Spoken { get; } = [];
        public bool SpeakResult { get; set; } = true;
        public bool IsSpeaking { get; set; }
        public bool Stopped { get; private set; }
        public Task<bool> SpeakAsync(string text, string languageCode)
        {
            Spoken.Add((text, languageCode));
            return Task.FromResult(SpeakResult);
        }
        public void Stop() => Stopped = true;
        public void FireEnded() => SpeechEnded?.Invoke();
    }

    private static (WordPlayer Player, FakeClock Clock, FakeSpeaker Speaker) Create(
        WordPlayerAdvance advanceBy = WordPlayerAdvance.Slide)
    {
        var clock = new FakeClock();
        var speaker = new FakeSpeaker();
        var player = new WordPlayer(clock, speaker);
        var map = RsvpEngine.BuildTokenMap(Sample, 275, 1);
        player.Load(new WordPlayerInput(
            map,
            RsvpEngine.BuildPhrases(Sample),
            _ => TimeSpan.FromMilliseconds(10),
            advanceBy,
            "en"));
        return (player, clock, speaker);
    }

    [Fact]
    public void TimerAdvancesBySlideAndFinishes()
    {
        var (player, clock, _) = Create();
        var advanced = new List<int>();
        var finished = false;
        player.WordAdvanced += advanced.Add;
        player.Finished += () => finished = true;

        player.Play();
        Assert.True(player.IsPlaying);
        Assert.True(clock.Running);
        Assert.Equal(TimeSpan.FromMilliseconds(10), clock.Interval);

        for (var i = 1; i <= 13; i++)
        {
            clock.FireTick();
            Assert.Equal(i, player.CurrentWordIndex);
        }
        Assert.Equal(Enumerable.Range(1, 13).ToList(), advanced);
        clock.FireTick();
        Assert.True(player.IsFinished);
        Assert.False(player.IsPlaying);
        Assert.False(clock.Running);
        Assert.True(finished);
    }

    [Fact]
    public void SpeechAdvancesByPhraseAndFinishes()
    {
        var (player, clock, speaker) = Create();
        player.SetSpeechEnabled(true);

        player.Play();
        Assert.False(clock.Running);
        Assert.Equal([("One two three.", "en")], speaker.Spoken);

        speaker.FireEnded();
        Assert.Equal(3, player.CurrentWordIndex);
        Assert.Equal(
            [("One two three.", "en"), ("Four five six seven eight nine ten eleven twelve thirteen fourteen.", "en")],
            speaker.Spoken);
        speaker.FireEnded();
        Assert.True(player.IsFinished);
        Assert.False(player.IsPlaying);
    }

    [Fact]
    public void PauseKeepsWordAndResumeRepeatsPhrase()
    {
        var (player, _, speaker) = Create();
        player.SetSpeechEnabled(true);
        player.Play();
        speaker.FireEnded();
        Assert.Equal(3, player.CurrentWordIndex);

        player.Pause();
        Assert.True(speaker.Stopped);
        Assert.Equal(3, player.CurrentWordIndex);

        player.Play();
        // Resume re-speaks the phrase containing the stopped word.
        Assert.Equal(3, player.CurrentWordIndex);
        Assert.Equal(3, speaker.Spoken.Count);
        Assert.Equal("Four five six seven eight nine ten eleven twelve thirteen fourteen.", speaker.Spoken[2].Text);
    }

    [Fact]
    public void SeekToWordMovesPointerAndRestartsPacing()
    {
        var (player, clock, _) = Create();
        player.Play();
        clock.FireTick();
        clock.FireTick();
        Assert.Equal(2, player.CurrentWordIndex);

        player.SeekToWord(10);
        Assert.Equal(10, player.CurrentWordIndex);
        Assert.True(clock.Running);
        clock.FireTick();
        Assert.Equal(11, player.CurrentWordIndex);
    }

    [Fact]
    public void StaleSpeechEndedIsIgnored()
    {
        var (player, _, speaker) = Create();
        player.SetSpeechEnabled(true);
        player.Play();
        player.Pause();
        var spoken = speaker.Spoken.Count;
        speaker.FireEnded();
        Assert.Equal(0, player.CurrentWordIndex);
        Assert.Equal(spoken, speaker.Spoken.Count);
    }

    [Fact]
    public void SpeechFailureFallsBackToTimer()
    {
        var (player, clock, speaker) = Create();
        speaker.SpeakResult = false;
        player.SetSpeechEnabled(true);
        player.Play();
        Assert.True(clock.Running);
        Assert.Equal(0, player.CurrentWordIndex);
        clock.FireTick();
        Assert.Equal(1, player.CurrentWordIndex);
    }

    [Fact]
    public void LineAdvanceMode()
    {
        var (player, clock, _) = Create(WordPlayerAdvance.Line);
        player.Play();
        clock.FireTick();
        Assert.Equal(12, player.CurrentWordIndex);
        clock.FireTick();
        Assert.True(player.IsFinished);
    }

    [Fact]
    public void SetSpeechEnabledSwitchesDriverWhilePlaying()
    {
        var (player, clock, speaker) = Create();
        player.Play();
        Assert.True(clock.Running);

        player.SetSpeechEnabled(true);
        Assert.False(clock.Running);
        Assert.Equal([("One two three.", "en")], speaker.Spoken);

        player.SetSpeechEnabled(false);
        Assert.True(speaker.Stopped);
        Assert.True(clock.Running);
    }

    [Fact]
    public void TimerPauseResumesExactWord()
    {
        var (player, clock, _) = Create();
        player.Play();
        for (var i = 0; i < 5; i++)
            clock.FireTick();
        Assert.Equal(5, player.CurrentWordIndex);

        player.Pause();
        Assert.Equal(5, player.CurrentWordIndex);

        player.Play();
        clock.FireTick();
        // Resume continues from the stopped word — not from the
        // slide start and not from word 0.
        Assert.Equal(6, player.CurrentWordIndex);
    }

    [Fact]
    public void PlayAfterFinishRestartsFromStart()
    {
        var (player, clock, _) = Create();
        player.Play();
        for (var i = 0; i < 14; i++)
            clock.FireTick();
        Assert.True(player.IsFinished);

        player.Play();
        Assert.Equal(0, player.CurrentWordIndex);
        Assert.True(player.IsPlaying);
        Assert.False(player.IsFinished);
    }
}
