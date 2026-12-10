// Celebration diagnostic log (%LOCALAPPDATA%\TransPeek\celebration.log).
//
// The #312 redesign (SpriteVisual -> nested ShapeVisual) shows no
// confetti at all, and reading the code cannot prove why — so this
// log records each step (IsFinished fired, Show called, style picked,
// attached, detached with elapsed time, exception) to pin the cause
// down from one test run. Temporary: remove once the cause is found.

using System.IO;

namespace TransPeek.Celebration;

internal static class CelebrationLog
{
    // Full path of the celebration log (same folder as windows.log).
    public static string LogPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "TransPeek", "celebration.log");

    // Running version for the log header (same formula as
    // OnPageSpikeLog): assembly version + CI run number.
    public static string Version => AppInfo.CiBuildNumber > 0
        ? $"{AppInfo.Version}.{AppInfo.CiBuildNumber}"
        : AppInfo.Version;

    // The header is written once per process run, ahead of the first line.
    private static bool _headerWritten;

    // One append per line, best-effort: logging must never break a read.
    public static void Line(string message)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
            var header = "";
            if (!_headerWritten)
            {
                _headerWritten = true;
                // Version on its own line, blank lines above and below
                // (Manh 2026-12-10, same as onpage-spike.log): the log
                // appends across builds — the separator makes each run's
                // start findable at a glance.
                header = $"{Environment.NewLine}[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss}] [Celebration] ---------- TransPeek version={Version} ----------{Environment.NewLine}{Environment.NewLine}";
            }
            File.AppendAllText(LogPath,
                header + $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss}] [Celebration] {message}{Environment.NewLine}");
        }
        catch
        {
            // Logging is diagnostic only — never break the read.
        }
    }
}
