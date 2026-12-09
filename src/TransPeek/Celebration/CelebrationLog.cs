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
    // One append per line, best-effort: logging must never break a read.
    public static void Line(string message)
    {
        try
        {
            var path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "TransPeek", "celebration.log");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.AppendAllText(path,
                $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss}] [Celebration] TransPeek version={AppInfo.Version}.{AppInfo.CiBuildNumber} {message}{Environment.NewLine}");
        }
        catch
        {
            // Logging is diagnostic only — never break the read.
        }
    }
}
