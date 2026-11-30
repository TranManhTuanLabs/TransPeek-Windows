// Esc stops a click-to-listen session on another app (Manh 2026-11-30,
// mirror of mac SpeakEscapeShortcut.swift): the stop decision is pure
// so the test project (which only references Core) can unit-test it.
// The hook itself lives in the app (EscapeKeyMonitor) and only feeds
// it the process ids.

namespace TransPeek.Core.TextSelection;

public static class SpeakEscapeShortcut
{
    // Stop when the session is live, the speaking app is known and is
    // not us, and that app is the one on top right now. Esc in our own
    // windows (Read window, panel) or in any other app does nothing to
    // the session — the Read window keeps its own Esc-to-close and the
    // panel keeps its own Esc-to-hide.
    public static bool ShouldStop(
        bool isSessionActive,
        int? speakingProcessId,
        int foregroundProcessId,
        int ownProcessId) =>
        isSessionActive
        && speakingProcessId.HasValue
        && speakingProcessId.Value != ownProcessId
        && foregroundProcessId == speakingProcessId.Value;
}
