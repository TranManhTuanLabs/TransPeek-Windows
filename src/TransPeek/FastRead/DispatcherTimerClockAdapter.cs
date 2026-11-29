// Clock adapter for WordPlayer (SwiftRead, step 2 — branch
// feature/wordplayer-tokenize): the player's tick source, backed by
// the WinUI DispatcherTimer (UI thread). The player drives it —
// Start / Stop / Interval — and the view model never touches a
// timer directly anymore.

using Microsoft.UI.Xaml;
using TransPeek.Core.FastRead;

namespace TransPeek.FastRead;

public sealed class DispatcherTimerClockAdapter : IWordPlayerClock
{
    private readonly DispatcherTimer _timer = new();

    public event Action? Tick;

    public TimeSpan Interval
    {
        get => _timer.Interval;
        set => _timer.Interval = value;
    }

    public DispatcherTimerClockAdapter()
        => _timer.Tick += (_, _) => Tick?.Invoke();

    public void Start() => _timer.Start();

    public void Stop() => _timer.Stop();
}
