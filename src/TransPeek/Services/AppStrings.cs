// Localized UI strings (English base).
// Code reads strings through AppStrings.Get(key, fallback): the fallback is
// the same English text, so the UI stays English even if a resource lookup
// fails (e.g. the .pri is missing in an unpackaged build, or a key is
// missing from a future translation file). XAML reads the same strings
// through x:Uid (resw name = Uid.Property), with the English literal kept
// in the markup as the fallback. Adding a language later = adding
// Strings/<bcp47>/Resources.resw with the same keys — no code or XAML
// change. See Strings/en-US/Resources.resw for the key list and roadmap.
//
// Unpackaged lookup (this round): the parameterless ResourceLoader()
// reads the "Resources" subtree of the app's main ResourceMap — but in
// this unpackaged build that map is empty (resources.pri is only
// auto-loaded for packaged apps; Microsoft Learn, MRT Core overview:
// "The resources.pri file at the root of each package is automatically
// loaded when the ResourceManager object is instantiated"), so
// GetString returned "" for EVERY key and the whole code-behind UI
// fell back (the Highlight rows showed it: "Line" instead of
// "Vertical line", empty descriptions, empty "i" popovers — company
// test #349/#331, confirmed by Manh). The loader below opens the
// app's own .pri file explicitly (GetDefaultResourceFilePath +
// "Resources", the documented form from the Learn "Localize strings"
// page), which does not depend on the package's main map. The .pri
// itself is fine — the #349 artifact's resources.pri and TransPeek.pri
// are byte-identical and both contain the keys and values. A one-time
// probe line in windows.log proves the lookup works on the next run.

using Microsoft.Windows.ApplicationModel.Resources;

namespace TransPeek.Services;

public static class AppStrings
{
    private static readonly ResourceLoader Loader = CreateLoader();
    private static bool _probeLogged;

    // The loader, bound to the app's own .pri file explicitly (see
    // the header): the parameterless constructor's main map is empty
    // in the unpackaged build. Falls back to it when the explicit
    // path fails (so a future packaged build keeps working).
    private static ResourceLoader CreateLoader()
    {
        try
        {
            return new ResourceLoader(ResourceLoader.GetDefaultResourceFilePath(), "Resources");
        }
        catch
        {
            return new ResourceLoader();
        }
    }

    /// <summary>Localized string for <paramref name="key"/>, or
    /// <paramref name="fallback"/> (English) when the lookup returns
    /// nothing. <paramref name="args"/> fills {0}, {1}, … in the value.</summary>
    public static string Get(string key, string fallback, params object?[] args)
    {
        LogProbeOnce();
        string value;
        try
        {
            value = Loader.GetString(key);
        }
        catch
        {
            value = "";
        }
        if (string.IsNullOrEmpty(value))
            value = fallback;
        return args.Length == 0 ? value : string.Format(value, args);
    }

    // One-time proof the lookup works (this round): the next company
    // log shows whether the .pri lookup returned the real value or
    // the UI is running on fallbacks. Never throws — a logging
    // failure must not break a string lookup.
    private static void LogProbeOnce()
    {
        if (_probeLogged)
            return;
        _probeLogged = true;
        try
        {
            var probe = Loader.GetString("Settings.Tts.HighlightLineName");
            WindowDiagnostics.AppendLine(probe == "Vertical line"
                ? "[Strings] resource lookup ok (Vertical line)"
                : $"[Strings] resource lookup failed probe='{probe}' (fallbacks in use)");
        }
        catch
        {
        }
    }
}
