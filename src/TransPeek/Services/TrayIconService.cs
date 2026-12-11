// System tray icon (SPEC §2: tray icon + Settings window).
//
// WinUI 3 has no built-in NotifyIcon, so v0.1 uses H.NotifyIcon.WinUI
// (2.3.2, MIT). 2.3.2 is the newest version targeting net8.0-windows;
// 2.4.1+ targets net10.0-windows only (NU1202 on .NET 8, CI run
// 42428017607). The icon is the mac app icon (Assets/EmbeddedIcon.cs —
// the S3 artwork converted to a multi-size .ico), the same on both
// platforms. No binary assets in the repo: the .ico lives in the code
// as base64.
// Left-click opens Settings; right-click shows the context menu.
//
// The menu mirrors the mac menubar (MenuItemView.swift): header with
// the running version, section headlines, one item per action, icons
// from Segoe Fluent Icons (glyph codes verified against Microsoft's
// icon list: Edit E70F, Settings E713, KeyboardClassic E765,
// Paste E77F, Copy E8C8, Scan E8FE, Camera E722, Cancel E711,
// BarcodeScanner EC5A).
//
// Deliberately NOT in this menu (Manh, 2026-11-11):
// - Smart Translation: deferred — Manh does not yet know how that
//   feature behaves, so it stays out until he decides.
// - Check for Updates: deferred — to discuss later.
// - Permissions Guide: skipped, no Windows equivalent — Windows never
//   asks for the Accessibility / Screen Recording grants the mac guide
//   walks through, so there is nothing to guide the user to grant.

using System.IO;
using H.NotifyIcon;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TransPeek.Assets;
using TransPeek.Core.Settings;

namespace TransPeek.Services;

public sealed class TrayIconService : IDisposable
{
    private readonly TaskbarIcon _tray;
    private readonly Microsoft.UI.Dispatching.DispatcherQueue _dispatcher;
    private bool _disposed;

    // The hotkey actions, so their shortcut hints can be refreshed
    // on every menu open (see the Opening handler in the constructor).
    private readonly MenuFlyoutItem _clipboardTranslationItem;
    private readonly MenuFlyoutItem _clipboardOcrTranslatedItem;
    private readonly MenuFlyoutItem _screenshotOcrItem;

    // The diagnostics-log toggle: its text shows the on/off state,
    // refreshed whenever the setting flips (ToggleDiagnosticsLogging).
    private readonly MenuFlyoutItem _diagnosticsLogItem;

    // The .ico stream behind the tray Icon: Icon(Stream) needs the
    // stream to stay open while the Icon is used, so it lives here
    // for the lifetime of the service.
    private static MemoryStream? _iconStream;

    public TrayIconService(
        Action manualTranslation,
        Action screenshotOcr,
        Action clipboardOcr,
        Action clipboardOcrTranslated,
        Action selectionTranslation,
        Action fastRead,
        Action focusRest,
        Action clipboardTranslation,
        Action screenshotCopy,
        Action scanBarcodes,
        Action openSettings,
        Action restart,
        Action diagnoseWindows,
        Action diagnoseOpenLog,
        Action diagnoseOpenOnPageLog,
        Action diagnoseOpenCelebrationLog,
        Action diagnoseOpenCrashLog,
        Action quit)
    {
        // The constructor runs on the UI thread: the menu actions are
        // deferred onto this queue (see Item()).
        _dispatcher = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        var menu = new MenuFlyout();
        // Labels come from Resources.resw (English base) via AppStrings,
        // so a future translation file changes them without touching code.
        // The header is the app name + running version, like the mac
        // menubar; disabled so it reads as a title, not an action.
        menu.Items.Add(HeaderItem(TrayHeaderText()));
        menu.Items.Add(new MenuFlyoutSeparator());
        // Reading (Manh 2026-11-21): Fast Read + Focus & Rest in their
        // own section now — they were buried in the capture/shortcut
        // list. Same SectionItem pattern as "Text Capture from Screen"
        // below. Glyphs: E736 ReadingMode (Fast Read, verified on
        // Microsoft Learn 2026-11-17), E917 Clock (Focus & Rest —
        // there is no "Timer" glyph in Segoe Fluent Icons).
        menu.Items.Add(SectionItem(AppStrings.Get("Tray.Section.Reading", "Reading")));
        menu.Items.Add(Item("Tray.Menu.FastRead", "Fast Read (RSVP)", "\uE736", fastRead));
        menu.Items.Add(Item("Tray.Menu.FocusRest", "Focus && Rest", "\uE917", focusRest));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(SectionItem(AppStrings.Get("Tray.Section.Capture", "Text Capture from Screen")));
        menu.Items.Add(Item("Tray.Menu.ManualTranslation", "Manual Translation", "\uE765", manualTranslation));
        _screenshotOcrItem = Item("Tray.Menu.ScreenshotOcr", "OCR Screen Translate", "\uE8FE", screenshotOcr);
        menu.Items.Add(_screenshotOcrItem);
        menu.Items.Add(Item("Tray.Menu.ClipboardOcr", "OCR to Clipboard", "\uE8C8", clipboardOcr));
        // OCR -> translate -> copy the TRANSLATION (Manh 2026-11-15):
        // sits right under "OCR to Clipboard" (same prefix, so the pair
        // stays adjacent). Glyph E774 Globe (Segoe Fluent Icons — the
        // language/translation mark; E76E is Emoji2, not Globe).
        _clipboardOcrTranslatedItem = Item("Tray.Menu.ClipboardOcrTranslated", "OCR to Clipboard - Translated", "\uE774", clipboardOcrTranslated);
        menu.Items.Add(_clipboardOcrTranslatedItem);
        menu.Items.Add(Item("Tray.Menu.SelectionTranslation", "Translate Selection", "\uE70F", selectionTranslation));
        _clipboardTranslationItem = Item("Tray.Menu.ClipboardTranslation", "Translate Clipboard", "\uE77F", clipboardTranslation);
        menu.Items.Add(_clipboardTranslationItem);
        menu.Items.Add(Item("Tray.Menu.ScreenshotCopy", "Screenshot Copy", "\uE722", screenshotCopy));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(SectionItem(AppStrings.Get("Tray.Section.Barcodes", "Barcodes / QR Codes")));
        menu.Items.Add(Item("Tray.Menu.ScanBarcodes", "Scan Barcodes/QR Codes", "\uEC5A", scanBarcodes));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(Item("Tray.Menu.Settings", "Settings…", "\uE713", openSettings));
        menu.Items.Add(new MenuFlyoutSeparator());
        // Esc-pill diagnostic (Manh 2026-11-14): lists every visible
        // top-level window with its owning process to windows.log, so a
        // floating window's owner can be identified for certain. It was
        // temporary (remove once the Esc pill's owner was known), but
        // Manh keeps it — it proved its worth finding the PopupHost —
        // and wants it above Restart.
        // Diagnose submenu (Manh 2026-11-22): the panel-size diagnostic
        // writes to windows.log, so the log needs a tray way in — list
        // the windows (as before) plus open the log file itself.
        // MenuFlyoutSubItem renders as a nested submenu in the tray menu
        // (H.NotifyIcon converts the MenuFlyout to a Win32 popup menu);
        // if a build ever shows it flat, fall back to two top-level items.
        var diagnoseSub = new MenuFlyoutSubItem
        {
            Text = AppStrings.Get("Tray.Menu.Diagnose", "Diagnose"),
            Icon = new FontIcon { Glyph = "\uE946" },
        };
        diagnoseSub.Items.Add(Item("Tray.Menu.DiagnoseWindows", "List windows", "\uE946", diagnoseWindows));
        diagnoseSub.Items.Add(Item("Tray.Menu.DiagnoseOpenLog", "Open windows.log", "\uE8A5", diagnoseOpenLog));
        // On-page spike log + celebration log (Manh 2026-12-10):
        // every separate log file needs a submenu item to open it
        // directly, so he does not have to type the path by hand —
        // same glyph + pattern as "Open windows.log" above.
        diagnoseSub.Items.Add(Item("Tray.Menu.DiagnoseOpenOnPageLog", "Open onpage-spike.log", "\uE8A5", diagnoseOpenOnPageLog));
        diagnoseSub.Items.Add(Item("Tray.Menu.DiagnoseOpenCelebrationLog", "Open celebration.log", "\uE8A5", diagnoseOpenCelebrationLog));
        // Crash log (Manh 2026-12-11): every separate log file needs
        // a submenu item to open it directly — same glyph + pattern
        // as "Open onpage-spike.log" above.
        diagnoseSub.Items.Add(Item("Tray.Menu.DiagnoseOpenCrashLog", "Open crash.log", "\uE8A5", diagnoseOpenCrashLog));
        // Record toggle (Manh 2026-11-29): the item's text shows the
        // state ("Record diagnostics log: Off/On") — no icon, the state
        // is the indicator. Clicking flips the setting and saves it.
        _diagnosticsLogItem = Item("Tray.Menu.DiagnoseRecordLog", "Record diagnostics log", "", ToggleDiagnosticsLogging);
        diagnoseSub.Items.Add(_diagnosticsLogItem);
        RefreshDiagnosticsLogText();
        menu.Items.Add(diagnoseSub);
        // Restart (Manh 2026-11-14): recovery when the app misbehaves,
        // e.g. after an OCR engine switch that crashes it. Glyph E72C
        // is Refresh (no dedicated Restart glyph in Segoe MDL2).
        // Manh 2026-11-14: Restart feels a bit meaningless now (the
        // hotkey crash it worked around is fixed) — it sits below
        // Diagnose; remove it entirely if he says so.
        menu.Items.Add(Item("Tray.Menu.Restart", "Restart TransPeek", "\uE72C", restart));
        menu.Items.Add(Item("Tray.Menu.Quit", "Quit TransPeek", "\uE711", quit));

        // Diagnostic (0.1.3.59 test: right-click menu "chưa được"): log
        // every menu open, so the next crash.log tells whether the menu
        // opens at all (no "Menu opening" = it never opens; opening but
        // no "Clicked" = items don't fire). Logging only — the earlier
        // Opening handler that refreshed accelerators was suspected of
        // breaking the menu, so this one never touches the items.
        menu.Opening += (_, _) => CrashLog.WriteLine("TrayMenu", "Menu opening");

        // Shortcut hints on the right of the hotkey actions (mac
        // menubar parity). Set once here and refreshed when Settings are
        // saved (RefreshAccelerators) — NOT on menu.Opening: the Opening
        // handler ran on every open and is suspected of breaking the
        // menu in 0.1.3.51 (items unclickable). WinUI renders
        // KeyboardAcceleratorTextOverride dimmed, like the mac labels.
        // The other actions have no hotkey yet — when the full shortcut
        // set lands in Settings, add theirs here.
        RefreshAccelerators();

        _tray = new TaskbarIcon
        {
            ToolTipText = AppStrings.Get("Tray.ToolTip", "TransPeek — Translate anywhere, peek instantly. Left-click: Settings. Right-click: menu."),
            ContextFlyout = menu,
            LeftClickCommand = new RelayCommand(openSettings),
        };
        // The icon is set separately: a bad icon must never kill
        // startup (LoadEmbeddedIcon returns null instead of throwing).
        var icon = LoadEmbeddedIcon();
        if (icon is not null)
            _tray.Icon = icon;
        // ForceCreate is required: the icon is created lazily otherwise and
        // a tray-only app would show nothing until the first interaction.
        _tray.ForceCreate();
    }

    /// <summary>Refresh the shortcut hints from the current Settings
    /// (call after Settings are saved — hotkeys can change at runtime).</summary>
    public void RefreshAccelerators()
    {
        // FIX (Manh 2026-11-15): "Translate Clipboard" used to show
        // TranslateHotkey (Control+Alt+T) — the "open the translate
        // panel" chord, which does NOT trigger Translate Clipboard
        // (it translates the current selection instead). It now shows
        // the real Translate Clipboard chord, Control+Alt+L.
        _clipboardTranslationItem.KeyboardAcceleratorTextOverride = FormatHotkey(App.Settings.ClipboardTranslationHotkey);
        _clipboardOcrTranslatedItem.KeyboardAcceleratorTextOverride = FormatHotkey(App.Settings.ClipboardOcrTranslatedHotkey);
        _screenshotOcrItem.KeyboardAcceleratorTextOverride = FormatHotkey(App.Settings.OcrHotkey);
    }

    /// <summary>Diagnostics log toggle (Manh 2026-11-29): flip the
    /// recording setting, save it, show the new state in the menu.
    /// The marker lines bracket the recorded section in windows.log.</summary>
    private void ToggleDiagnosticsLogging()
    {
        // Turning off: mark the end of the recorded section first —
        // the gate still lets it through while the setting is on.
        if (App.Settings.DiagnosticsLoggingEnabled)
            WindowDiagnostics.AppendLine("Diagnostics logging disabled");
        App.Settings.DiagnosticsLoggingEnabled = !App.Settings.DiagnosticsLoggingEnabled;
        SettingsStore.Save(App.Settings);
        RefreshDiagnosticsLogText();
        if (App.Settings.DiagnosticsLoggingEnabled)
            WindowDiagnostics.AppendLine("Diagnostics logging enabled");
    }

    private void RefreshDiagnosticsLogText()
        => _diagnosticsLogItem.Text = AppStrings.Get("Tray.Menu.DiagnoseRecordLog", "Record diagnostics log")
            + ": " + (App.Settings.DiagnosticsLoggingEnabled ? "On" : "Off");

    /// <summary>Header: app name + version, plus the CI build number in
    /// parentheses when the build was stamped by CI — mac parity
    /// ("TransPeek 0.1.3 (36)"). Local builds show no number.</summary>
    private static string TrayHeaderText()
    {
        var text = $"TransPeek {AppInfo.Version}";
        if (AppInfo.CiBuildNumber > 0)
            text += $" ({AppInfo.CiBuildNumber})";
        return text;
    }

    /// <summary>Header / section headline: a disabled item reads as a
    /// title, not an action (mac uses a dimmed, non-clickable Text).</summary>
    private static MenuFlyoutItem HeaderItem(string text) => new()
    {
        Text = text,
        IsEnabled = false,
        FontWeight = FontWeights.SemiBold,
    };

    private static MenuFlyoutItem SectionItem(string text) => new()
    {
        Text = text,
        IsEnabled = false,
    };

    private MenuFlyoutItem Item(string key, string fallback, string glyph, Action onClick)
    {
        var item = new MenuFlyoutItem
        {
            Text = AppStrings.Get(key, fallback),
            Icon = new FontIcon { Glyph = glyph },
            // The action lives on COMMAND, not Click (0.1.3.65 test):
            // H.NotifyIcon's default ContextMenuMode builds a Win32
            // PopupMenu from this MenuFlyout and calls the items'
            // COMMANDS — a Click handler is never invoked. That is why
            // the menu opened but no item did anything, and no
            // "TrayMenu: Clicked" line ever appeared in crash.log.
            // (The left-click already worked because LeftClickCommand is
            // a Command too.) The Command still defers the action to the
            // next dispatcher tick: showing a window synchronously while
            // the menu is dismissing gets swallowed.
            Command = new RelayCommand(() =>
            {
                // Diagnostic: log every activation, so the next crash.log
                // tells whether the Command fired at all.
                CrashLog.WriteLine("TrayMenu", $"Clicked '{key}'");
                try
                {
                    if (_dispatcher is not null && _dispatcher.TryEnqueue(() => RunMenuAction(onClick)))
                        return;
                }
                catch { }
                RunMenuAction(onClick);
            }),
        };
        return item;
    }

    private static void RunMenuAction(Action onClick)
    {
        try { onClick(); }
        catch (Exception ex) { CrashLog.Write("TrayMenu", ex); }
    }

    /// <summary>"Control+Alt+T" → "Ctrl+Alt+T" for the menu hint.</summary>
    private static string FormatHotkey(string spec)
        => spec.Replace("Control", "Ctrl", StringComparison.OrdinalIgnoreCase);

    /// <summary>Build the tray icon from the embedded .ico bytes — the
    /// mac app icon (S3), same artwork on both platforms. new
    /// Icon(stream) reads the .ico data directly; no WinRT URI is
    /// involved, so the NullReferenceException from the old BitmapImage
    /// path (UriSource == null, crash.log 2026-11-12) cannot recur.
    /// Returns null (and logs) instead of throwing: a bad icon must
    /// never kill startup — the app runs without a tray image.</summary>
    private static System.Drawing.Icon? LoadEmbeddedIcon()
    {
        try
        {
            var bytes = Convert.FromBase64String(EmbeddedIcon.IcoBase64);
            _iconStream = new MemoryStream(bytes);
            return new System.Drawing.Icon(_iconStream);
        }
        catch (Exception ex)
        {
            CrashLog.Write("TrayIcon", ex);
            return null;
        }
    }

    /// <summary>Path of the .ico written to disk for AppWindow.SetIcon
    /// (the Settings window title-bar/taskbar icon, which needs a file
    /// path, not a stream). Written once; rewritten only if the bytes
    /// change.</summary>
    internal static string EnsureIconFile()
    {
        var dir = TransPeek.Core.Dictionary.AppPaths.LocalDataDirectory;
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "app-icon.ico");
        var bytes = Convert.FromBase64String(EmbeddedIcon.IcoBase64);
        if (!File.Exists(path) || new FileInfo(path).Length != bytes.Length)
            File.WriteAllBytes(path, bytes);
        return path;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _tray.Dispose();
    }
}
