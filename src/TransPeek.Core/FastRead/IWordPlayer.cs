// WordPlayer contracts (SwiftRead, step 1 — branch feature/wordplayer-tokenize).
// One player, one word pointer, two drivers behind it: the silent WPM
// timer and the phrase speaker. The player is pure Core logic — it
// knows nothing about WinUI; the app supplies the clock and the
// speaker as adapters (step 2/3), and tests supply fakes. The view
// model keeps owning the display, the settings and the one-voice rule;
// the player owns only the position and the pacing.

namespace TransPeek.Core.FastRead;

/// <summary>The tick source the player paces with (the app adapts
/// DispatcherTimer to this; tests use a fake they fire by hand).</summary>
public interface IWordPlayerClock
{
    event Action Tick;
    TimeSpan Interval { get; set; }
    void Start();
    void Stop();
}

/// <summary>The speaker the player speaks through: one utterance at a
/// time, with an end event. The app adapts SystemSpeechService to
/// this; tests use a fake. The adapter must raise SpeechEnded on the
/// thread the player runs on (the UI thread in the app) — the player
/// itself does no marshalling.</summary>
public interface IWordPlayerSpeaker
{
    Task<bool> SpeakAsync(string text, string languageCode);
    void Stop();
    event Action SpeechEnded;
    bool IsSpeaking { get; }
}

/// <summary>What the timer advances by: one RSVP slide (Focus 1/2) or
/// one Basic Reading line (Style 2) per tick.</summary>
public enum WordPlayerAdvance
{
    Slide,
    Line
}

/// <summary>Everything the player needs to play one text: the unified
/// token map, the speakable phrases, the delay of the unit containing
/// a word (the view model supplies it — slide delay or line delay),
/// the timer advance unit, and the speech language.</summary>
public sealed record WordPlayerInput(
    TokenIndexMap Map,
    IReadOnlyList<RsvpPhrase> Phrases,
    Func<int, TimeSpan> UnitDelayForWord,
    WordPlayerAdvance AdvanceBy,
    string LanguageCode);

/// <summary>One word pointer shared by both pacing drivers. The timer
/// advances it unit by unit; the speaker advances it phrase by phrase;
/// pause / seek / resume all read and write this one index — so the
/// highlight (next step) and the resume-from-exact-word can follow a
/// single position instead of three (slide / line / phrase).</summary>
public interface IWordPlayer
{
    int CurrentWordIndex { get; }
    bool IsPlaying { get; }
    bool IsFinished { get; }
    bool SpeechEnabled { get; }
    void Load(WordPlayerInput input);
    void Play();
    void Pause();
    void SeekToWord(int wordIndex);
    void SetSpeechEnabled(bool enabled);
    event Action<int> WordAdvanced;
    event Action Finished;
    event Action SpeechStarting;
}
