// Speaker adapter for WordPlayer (SwiftRead, step 3 — branch
// feature/wordplayer-tokenize): the player's speech driver, backed
// by SystemSpeechService. The service is settable (the host wires
// it after construction); with no service SpeakAsync reports
// failure, so the player falls back to the timer — the same rule
// as the old UsePhraseSpeech. SpeechEnded may arrive off the UI
// thread (MediaEnded), so it is re-raised on the queue captured
// at construction, like the old OnSpeechEnded did.

using Microsoft.UI.Dispatching;
using TransPeek.Core.FastRead;
using TransPeek.Services;

namespace TransPeek.FastRead;

public sealed class SystemSpeechPlayerAdapter : IWordPlayerSpeaker
{
    private readonly DispatcherQueue? _dispatcherQueue;
    private SystemSpeechService? _service;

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
            if (_service is not null)
                _service.SpeechEnded += OnServiceSpeechEnded;
        }
    }

    public bool IsSpeaking => _service?.IsSpeaking == true;

    public SystemSpeechPlayerAdapter()
        => _dispatcherQueue = DispatcherQueue.GetForCurrentThread();

    public Task<bool> SpeakAsync(string text, string languageCode)
        => _service is null
            ? Task.FromResult(false)
            : _service.SpeakAsync(text, languageCode);

    public void Stop() => _service?.Stop();

    private void OnServiceSpeechEnded(object? sender, EventArgs e)
    {
        if (_dispatcherQueue is null)
            SpeechEnded?.Invoke();
        else
            _dispatcherQueue.TryEnqueue(() => SpeechEnded?.Invoke());
    }
}
