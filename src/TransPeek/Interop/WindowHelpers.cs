// Small window helpers shared by the floating windows (trigger icon,
// translate panel, toast). WinUI's AppWindow APIs work in physical
// pixels; the Win32 helpers below match that coordinate space.

using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using TransPeek.Interop;
using WinRT.Interop;

namespace TransPeek.Interop;

internal static class WindowHelpers
{
    /// <summary>Make a WinUI window invisible to the taskbar and Alt+Tab
    /// (tool window). The translate panel / trigger icon / toast must not
    /// appear as separate apps. NOTE: this does NOT remove the drop
    /// shadow or make the window transparent in WinUI 3 — that was the
    /// wrong assumption behind the 0.1.3.75 "shadow fix" (SWP_FRAMECHANGED
    /// after the style change): the icon kept its shadow and its white
    /// square in build 78 (Manh 2026-11-14). The shadow/outline comes
    /// from the frame bits (WS_DLGFRAME, left by SetBorderAndTitleBar)
    /// and the opaque window background; a window that must be a bare
    /// shape needs TransparentWindow.MakeTransparent instead.</summary>
    public static void MakeToolWindow(Window window)
    {
        var hwnd = WindowNative.GetWindowHandle(window);
        var exStyle = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE);
        var next = new IntPtr(exStyle.ToInt64() | (long)NativeMethods.WS_EX_TOOLWINDOW);
        NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, next);
        // Force the frame to re-evaluate so the tool-window style (and
        // its no-shadow) actually takes effect.
        NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER |
            NativeMethods.SWP_FRAMECHANGED);
    }

    /// <summary>Show a window without stealing keyboard focus (the panel
    /// must not yank focus out of the app the user is translating in).
    /// SWP_NOACTIVATE is what makes this true: without it SetWindowPos
    /// activates the window on every show — the alt icon took foreground
    /// and its own gate hid it again (flicker, log 281), and the panel
    /// stole focus on show (same root cause, Manh 2026-11-29).</summary>
    public static void ShowWithoutActivation(Window window)
    {
        var hwnd = WindowNative.GetWindowHandle(window);
        var exStyle = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE);
        var next = new IntPtr(exStyle.ToInt64() | (long)NativeMethods.WS_EX_NOACTIVATE);
        NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, next);
        NativeMethods.SetWindowPos(hwnd, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);
    }

    /// <summary>Activate a window that was shown with
    /// ShowWithoutActivation: clears WS_EX_NOACTIVATE (which is sticky
    /// — ShowWithoutActivation sets it on the window style, it is not
    /// a one-time flag) and brings the window to the foreground. The
    /// panel must not steal focus when it first appears, but once the
    /// user clicks into it, keyboard shortcuts (Ctrl+V in the source
    /// box) need a real active window — a NOACTIVATE window never gets
    /// them (0.1.3.49 test: mouse paste worked, keyboard paste did
    /// not).</summary>
    public static void ActivateWindow(Window window)
    {
        var hwnd = WindowNative.GetWindowHandle(window);
        var exStyle = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE);
        var next = new IntPtr(exStyle.ToInt64() & ~(long)NativeMethods.WS_EX_NOACTIVATE);
        NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, next);
        NativeMethods.SetWindowPos(hwnd, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_FRAMECHANGED | NativeMethods.SWP_SHOWWINDOW);
        window.Activate();
    }

    /// <summary>Bring a Read window to the front WITH keyboard focus,
    /// even when the trigger is a timer (a reminder) rather than a
    /// direct click — Windows foreground lockdown blocks a plain
    /// SetForegroundWindow from a background timer, so attach to the
    /// foreground thread first, then detach. (Manh 2026-11-28: a
    /// reminder must show focused, like mac, so Space works and the
    /// countdown is visible.)</summary>
    public static void ForceForeground(Window window)
    {
        var hwnd = WindowNative.GetWindowHandle(window);
        if (hwnd == IntPtr.Zero)
            return;
        // Clear WS_EX_NOACTIVATE (sticky from ShowWithoutActivation) —
        // a NOACTIVATE window never takes keyboard focus.
        var exStyle = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE);
        var next = new IntPtr(exStyle.ToInt64() & ~(long)NativeMethods.WS_EX_NOACTIVATE);
        if (next != exStyle)
        {
            NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, next);
            NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0,
                NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER |
                NativeMethods.SWP_FRAMECHANGED);
        }
        if (NativeMethods.IsIconic(hwnd))
            NativeMethods.ShowWindow(hwnd, NativeMethods.SW_RESTORE);
        // Normal path first (direct click): no attach, no topmost.
        if (NativeMethods.SetForegroundWindow(hwnd))
        {
            window.Activate();
            return;
        }
        // Timer path, user active in another app: attach our input to
        // the foreground thread, force it forward, detach at once.
        var fgHwnd = NativeMethods.GetForegroundWindow();
        uint fgThread = fgHwnd == IntPtr.Zero ? 0 : NativeMethods.GetWindowThreadProcessId(fgHwnd, out _);
        uint ourThread = NativeMethods.GetCurrentThreadId();
        bool attached = false;
        try
        {
            if (fgThread != 0 && ourThread != 0 && fgThread != ourThread)
                attached = NativeMethods.AttachThreadInput(ourThread, fgThread, true);
            if (attached)
            {
                NativeMethods.SetForegroundWindow(hwnd);
                window.Activate();
            }
            else
            {
                // Last resort: at least make the countdown visible.
                NativeMethods.SetWindowPos(hwnd, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0,
                    NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_SHOWWINDOW);
                window.Activate();
            }
        }
        finally
        {
            // Never leave the threads attached (shared input queues
            // hang together) — detach even if the force failed.
            if (attached)
                NativeMethods.AttachThreadInput(ourThread, fgThread, false);
        }
    }

    /// <summary>Start a native window drag (for borderless windows
    /// like the panel): pretend the user grabbed the title bar.
    /// Windows handles the move, including multi-monitor and snap.</summary>
    public static void BeginDrag(Window window)
    {
        var hwnd = WindowNative.GetWindowHandle(window);
        NativeMethods.SendMessage(hwnd, NativeMethods.WM_NCLBUTTONDOWN, new IntPtr(NativeMethods.HTCAPTION), IntPtr.Zero);
    }

    public static void Hide(Window window)
    {
        var hwnd = WindowNative.GetWindowHandle(window);
        NativeMethods.ShowWindow(hwnd, NativeMethods.SW_HIDE);
    }

    /// <summary>Move + resize a window in physical pixels.</summary>
    public static void MoveAndResize(Window window, int x, int y, int width, int height)
    {
        window.AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(x, y, width, height));
    }

    /// <summary>Configure an AppWindow as a borderless, always-on-top,
    /// non-resizable floating window. Pass resizable: true for a window
    /// the user may resize by dragging its edges (the translate panel,
    /// Manh 2026-11-15): it only flips OverlappedPresenter.IsResizable
    /// so the OS allows user resizing — the actual grab areas are
    /// declared with InputNonClientPointerSource.SetRegionRects (the
    /// panel's UpdateResizeRegions), because a borderless window has
    /// no visible border to grab. IsResizable does NOT affect
    /// AppWindow.Resize/MoveAndResize calls (Microsoft Learn,
    /// "Manage app windows").</summary>
    public static void MakeBorderlessTopmost(Window window, bool resizable = false)
    {
        var appWindow = window.AppWindow;
        appWindow.SetPresenter(AppWindowPresenterKind.Overlapped);
        if (appWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsAlwaysOnTop = true;
            presenter.IsResizable = resizable;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            presenter.SetBorderAndTitleBar(false, false);
        }
        appWindow.IsShownInSwitchers = false;
    }

    /// <summary>Strip every frame bit from a window so its outer size
    /// equals its client size — this is what actually removes the
    /// outline/shadow. Only the frame bits are cleared (deliberately
    /// with &amp;= ~): overwriting GWL_STYLE wholesale drops
    /// WS_CLIPCHILDREN/WS_CLIPSIBLINGS, which makes content render
    /// blurry after animations (Action-Wheel). Used by
    /// TransparentWindow (the trigger icon's transparent window —
    /// the frame bits are the shadow/outline source there). The
    /// panel used it too as a che-loa fix (2026-11-23, branch
    /// fix/panel-strip-frame) but it recovered only 2 px (frame
    /// 16x16 -> 14x14, build 241) and cost the rounded corners,
    /// shadow and a sharp pin — so the panel went back to its frame
    /// (Manh 2026-11-23) and the frame is now carried in the panel's
    /// minimum-height formula instead (see ComputeMinPanelHeight).
    /// No transparency is touched: the window keeps its opaque
    /// background (unlike TransparentWindow).</summary>
    public static void StripWindowFrame(IntPtr hwnd)
    {
        var style = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_STYLE).ToInt64();
        style &= ~(long)(NativeMethods.WS_CAPTION | NativeMethods.WS_BORDER |
            NativeMethods.WS_DLGFRAME | NativeMethods.WS_THICKFRAME);
        NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_STYLE, new IntPtr(style));

        var exStyle = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
        exStyle &= ~(long)(NativeMethods.WS_EX_WINDOWEDGE | NativeMethods.WS_EX_CLIENTEDGE |
            NativeMethods.WS_EX_STATICEDGE | NativeMethods.WS_EX_DLGMODALFRAME);
        NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(exStyle));

        // Windows 11 rounds top-level windows; on a transparent overlay
        // the rounding is visible as curved corners of the outline.
        int corners = NativeMethods.DWMWCP_DONOTROUND;
        NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE, ref corners, sizeof(int));

        // The cached frame is only recomputed when told it changed.
        NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER |
            NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_FRAMECHANGED);
    }

    /// <summary>Current cursor position in physical pixels.</summary>
    public static (int X, int Y) CursorPosition()
    {
        NativeMethods.GetCursorPos(out var pt);
        return (pt.X, pt.Y);
    }

    /// <summary>DPI scale factor for a window (1.0 = 96 DPI).</summary>
    public static double DpiScale(Window window)
    {
        var hwnd = WindowNative.GetWindowHandle(window);
        var dpi = NativeMethods.GetDpiForWindow(hwnd);
        return dpi == 0 ? 1.0 : dpi / 96.0;
    }

    /// <summary>Work area of the display containing a point, in physical
    /// pixels. Used to clamp floating windows on-screen.
    /// Win32 only, deliberately: DisplayArea.FindAll() throws
    /// InvalidCastException ("NamedResource Not Found") when its WinRT
    /// list is enumerated on some machines — crash.log 2026-11-12,
    /// builds 0.1.3.40/.42 (toast at startup). MonitorFromPoint +
    /// GetMonitorInfo return the same work area with no WinRT call.
    /// </summary>
    public static Windows.Graphics.RectInt32 DisplayWorkArea(int x, int y)
    {
        var monitor = NativeMethods.MonitorFromPoint(
            new NativeMethods.POINT { X = x, Y = y },
            NativeMethods.MONITOR_DEFAULTTONEAREST);
        if (monitor != IntPtr.Zero)
        {
            var info = new NativeMethods.MONITORINFO
            {
                cbSize = (uint)Marshal.SizeOf<NativeMethods.MONITORINFO>(),
            };
            if (NativeMethods.GetMonitorInfo(monitor, ref info))
            {
                var w = info.rcWork;
                return new Windows.Graphics.RectInt32(w.Left, w.Top, w.Right - w.Left, w.Bottom - w.Top);
            }
        }
        // Fallback: primary monitor work area.
        if (NativeMethods.SystemParametersInfo(NativeMethods.SPI_GETWORKAREA, 0, out var rc, 0))
            return new Windows.Graphics.RectInt32(rc.Left, rc.Top, rc.Right - rc.Left, rc.Bottom - rc.Top);
        return new Windows.Graphics.RectInt32(0, 0, 1920, 1080);
    }

    /// <summary>Outer bounds of the display containing a point (Win32
    /// only — DisplayArea.GetFromPoint is the same WinRT display API
    /// family as the broken FindAll(): the OCR region window landed on
    /// the wrong display / could not be placed reliably. Same
    /// MonitorFromPoint + GetMonitorInfo as DisplayWorkArea, but the
    /// full monitor rect (rcMonitor) instead of the work area.</summary>
    public static Windows.Graphics.RectInt32 MonitorBounds(int x, int y)
    {
        var monitor = NativeMethods.MonitorFromPoint(
            new NativeMethods.POINT { X = x, Y = y },
            NativeMethods.MONITOR_DEFAULTTONEAREST);
        if (monitor != IntPtr.Zero)
        {
            var info = new NativeMethods.MONITORINFO
            {
                cbSize = (uint)Marshal.SizeOf<NativeMethods.MONITORINFO>(),
            };
            if (NativeMethods.GetMonitorInfo(monitor, ref info))
            {
                var m = info.rcMonitor;
                return new Windows.Graphics.RectInt32(m.Left, m.Top, m.Right - m.Left, m.Bottom - m.Top);
            }
        }
        return new Windows.Graphics.RectInt32(0, 0, 1920, 1080);
    }

    /// <summary>Work area of the primary display (Win32 only —
    /// DisplayArea.Primary.WorkArea threw on this machine and broke
    /// the tray Manual Translation panel, which centers on it).</summary>
    public static Windows.Graphics.RectInt32 PrimaryWorkArea()
    {
        if (NativeMethods.SystemParametersInfo(NativeMethods.SPI_GETWORKAREA, 0, out var rc, 0))
            return new Windows.Graphics.RectInt32(rc.Left, rc.Top, rc.Right - rc.Left, rc.Bottom - rc.Top);
        return new Windows.Graphics.RectInt32(0, 0, 1920, 1080);
    }
}
