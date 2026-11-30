// Tests for the Esc-to-stop rule (Manh 2026-11-30, mirror of mac
// SpeakEscapeShortcutTests.swift): the pure decision only — the hook
// itself is verified by the Windows CI build + live test.

using TransPeek.Core.TextSelection;
using Xunit;

namespace TransPeek.Tests;

public sealed class SpeakEscapeShortcutTests
{
    private const int OwnPid = 1000;
    private const int WordPid = 2000;
    private const int ChromePid = 3000;

    // No live session: Esc never stops anything.
    [Fact]
    public void InactiveSessionDoesNotStop() =>
        Assert.False(SpeakEscapeShortcut.ShouldStop(false, WordPid, WordPid, OwnPid));

    // Speaking app not recorded yet: nothing to compare against.
    [Fact]
    public void UnknownSpeakingAppDoesNotStop() =>
        Assert.False(SpeakEscapeShortcut.ShouldStop(true, null, WordPid, OwnPid));

    // The "speaking app" is TransPeek itself (Read window / panel):
    // Esc there keeps its own behaviour, it never stops the session.
    [Fact]
    public void SpeakingAppIsOwnProcessDoesNotStop() =>
        Assert.False(SpeakEscapeShortcut.ShouldStop(true, OwnPid, OwnPid, OwnPid));

    // Another app is on top (user Alt+Tabbed away): Esc belongs to it.
    [Fact]
    public void OtherAppOnTopDoesNotStop() =>
        Assert.False(SpeakEscapeShortcut.ShouldStop(true, WordPid, ChromePid, OwnPid));

    // The speaking app is on top: Esc stops the session + hides the indicator.
    [Fact]
    public void SpeakingAppOnTopStops() =>
        Assert.True(SpeakEscapeShortcut.ShouldStop(true, WordPid, WordPid, OwnPid));

    // Foreground is our own window while another app is speaking:
    // Esc in the Read window closes the window, it does not stop the session.
    [Fact]
    public void OwnWindowOnTopDoesNotStop() =>
        Assert.False(SpeakEscapeShortcut.ShouldStop(true, WordPid, OwnPid, OwnPid));
}
