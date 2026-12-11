// Spike log for the on-page highlight step-0 spike (%LOCALAPPDATA%\TransPeek\onpage-spike.log).
// Ungated on purpose: the [Probe] word frames and [SpeakGap] numbers must be readable without
// turning on the diagnostics toggle (WindowDiagnostics.AppendLine is gated by it). One file holds
// everything Manh needs to read back: probe rows, overlay mode, and the speak gaps.

using TransPeek.Core.Dictionary;

namespace TransPeek.OnPage;

internal static class OnPageSpikeLog
{
    // Full path of the spike log (same folder as windows.log, so Manh finds it next to it).
    public static string LogPath => Path.Combine(AppPaths.LocalDataDirectory, "onpage-spike.log");

    // Shared listen-session id: each auto-switch segmentation starts
    // a session, the highlight session of the same paragraph logs
    // the same id, so the two can be paired in a long log.
    public static int CurrentSessionId { get; private set; }
    public static int NextSessionId() => ++CurrentSessionId;

    // Running version for the log header (Manh 2026-12-09: the company log
    // must say which build ran, so he does not have to write the version
    // by hand). Full version = assembly version + CI run number (build.yml
    // stamps -p:Version=0.1.4.<run>); a local build has no run number.
    public static string Version => AppInfo.CiBuildNumber > 0
        ? $"{AppInfo.Version}.{AppInfo.CiBuildNumber}"
        : AppInfo.Version;

    // The header is written once per process run, ahead of the first line.
    private static bool _headerWritten;

    // One timestamped line; never throws (diagnostics must never crash the app).
    public static void AppendLine(string line)
    {
        try
        {
            var dir = AppPaths.LocalDataDirectory;
            Directory.CreateDirectory(dir);
            var header = "";
            if (!_headerWritten)
            {
                _headerWritten = true;
                // Version on its own line, blank lines above and below
                // (Manh 2026-12-10): the log appends across builds, and
                // a bare timestamped version line drowns among older
                // runs — the separator makes each run's start findable
                // at a glance.
                header = $"{Environment.NewLine}[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff}] [Spike] ---------- TransPeek version={Version} ----------{Environment.NewLine}{Environment.NewLine}";
            }
            File.AppendAllText(LogPath,
                header + $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff}] {line}{Environment.NewLine}");
        }
        catch
        {
            // Diagnostics must never crash the app.
        }
    }
}
