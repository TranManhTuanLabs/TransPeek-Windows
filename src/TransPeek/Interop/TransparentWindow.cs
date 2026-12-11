// Truly transparent floating window (WinUI 3) — the Action-Wheel pattern.
//
// WinUI 3 has NO built-in transparent window background. A "Transparent"
// XAML background just renders as an opaque box (white in Light mode), so
// the trigger icon's 30 px white circle was invisible against its own
// window and the icon looked like a white square with a drop shadow
// (Manh 2026-11-14, build 78). The earlier fix (MakeToolWindow:
// WS_EX_TOOLWINDOW + SWP_FRAMECHANGED) did not remove the shadow either —
// in WinUI 3 the shadow/outline comes from the frame bits, not from the
// extended style.
//
// The fix that actually works (Action-Wheel, a WinUI 3 radial menu with
// real per-pixel alpha) needs ALL of these together; drop any one and the
// window renders as an opaque box:
//   1. The presenter attached FIRST (AppWindow.SetPresenter) — style
//      changes made before it are silently reverted (measured).
//   2. WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE (no taskbar / Alt+Tab, never
//      steals focus).
//   3. StripWindowFrame: strip WS_CAPTION | WS_BORDER | WS_DLGFRAME |
//      WS_THICKFRAME from GWL_STYLE and the edge bits from GWL_EXSTYLE.
//      OverlappedPresenter.SetBorderAndTitleBar(false, false) clears
//      WS_EX_WINDOWEDGE but LEAVES WS_DLGFRAME — that is what the white
//      outline/shadow was drawn from. Also DWMWA_WINDOW_CORNER_PREFERENCE
//      = DONOTROUND (Win11 rounds top-level windows) and
//      DWMWA_BORDER_COLOR = COLOR_NONE (the faint 1 px accent border).
//   4. DwmEnableBlurBehindWindow(fEnable: true, null region) so DWM
//      composites the window with alpha over the whole client area.
//   5. A custom SystemBackdrop holding a transparent composition brush
//      (the same extension point Mica/Acrylic use) — this is what makes
//      WinUI's swap chain transparent instead of opaque.
//   6. The native client surface cleared to BLACK: WinUI clears it with
//      the theme background (white in Light mode) before drawing XAML,
//      and that clear stays visible through transparent XAML pixels.
//      A window subclass fills WM_ERASEBKGND with a black brush; with
//      DWM alpha composition those untouched pixels become fully
//      transparent instead of a white box.
//
// Only the trigger icon uses the full transparent setup (it is the only
// window that must be a bare circle) — and the on-page overlay, again.
// Five builds settle what the overlay needs (2026-12-10): #310 (blur on,
// no LAYERED) showed the frames but clicks stuck; #311/#314/#316 (blur on
// + LAYERED) showed the frames, clicks fell through, only the paragraph
// area stayed grey-tinted; #313 (blur off + LAYERED) went opaque black;
// #318 (blur off, no LAYERED, WM_NCHITTEST → HTTRANSPARENT) went opaque
// black AND clicks stuck (HTTRANSPARENT only passes the hit test to
// windows in the same thread — Microsoft Learn, WM_NCHITTEST — so it
// cannot reach Word/Chrome in other processes). Conclusion: blur is
// REQUIRED — without it DWM does not honour the window's alpha and the
// window renders black — and LAYERED + TRANSPARENT is REQUIRED for
// cross-process click-through. The #318 attribution of the black box to
// the LAYERED bit was wrong (Kenny Kerr's layered-window note is about
// a different composition path). The overlay is back on blur + LAYERED
// (build #319); the remaining grey tint is addressed by region-limited
// blur (SetBlurRegion), which confines the glass to the highlight
// strips. The panel tried stripping its frame bits too (che-loa fix
// 2026-11-23) but went back to its frame (Manh 2026-11-23: only 2 px
// recovered, rounded corners / shadow / sharp pin lost) — the frame is
// now carried in the panel's minimum-height formula instead. The toast
// keeps the normal window setup (MakeBorderlessTopmost + MakeToolWindow).

using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using WinRT.Interop;
// Alias rather than "using Windows.UI": both Microsoft.UI and Windows.UI
// declare a Colors class, and importing the whole namespace makes every
// Colors.X reference ambiguous (Action-Wheel). And Windows.UI.Colors
// itself does not resolve in this project (net8.0-windows10.0.22000.0 +
// WinAppSDK 1.8, CS0234 in CI #80) — so the transparent color is built
// directly with Color.FromArgb instead of Colors.Transparent.
using Color = Windows.UI.Color;

namespace TransPeek.Interop;

internal static class TransparentWindow
{
    // Per-HWND state, kept alive for the window's lifetime: the black
    // brush (native background clear) and the subclass proc delegate.
    // A collected delegate would crash the next WM_ERASEBKGND, so both
    // are rooted here, not in a local.
    private sealed class State
    {
        public IntPtr Brush;
        public NativeMethods.WindowSubclassProc? Proc;
    }

    private static readonly Dictionary<IntPtr, State> _states = new();
    private static readonly UIntPtr BackgroundSubclassId = new(1);

    /// <summary>Make a WinUI window truly transparent (per-pixel alpha)
    /// with no frame, outline or shadow. Idempotent per HWND — a second
    /// call for the same window is a no-op. Returns false when the
    /// window has no handle yet (the caller may retry on Loaded).
    /// enableBlurBehind=false skips the DWM blur step — tried for the
    /// overlay in builds #313 and #318, both of which rendered as an
    /// opaque black box, so every caller passes true for now.</summary>
    public static bool MakeTransparent(Window window, bool enableBlurBehind = true)
    {
        var hwnd = WindowNative.GetWindowHandle(window);
        if (hwnd == IntPtr.Zero)
            return false;
        lock (_states)
        {
            if (_states.ContainsKey(hwnd))
                return true;
        }

        try
        {
            // 1. Presenter FIRST — style changes before it are reverted.
            var appWindow = window.AppWindow;
            appWindow.SetPresenter(AppWindowPresenterKind.Overlapped);
            if (appWindow.Presenter is OverlappedPresenter presenter)
            {
                presenter.IsAlwaysOnTop = true;
                presenter.IsResizable = false;
                presenter.IsMaximizable = false;
                presenter.IsMinimizable = false;
                presenter.SetBorderAndTitleBar(false, false);
            }
            appWindow.IsShownInSwitchers = false;

            // 2. Tool window + no-activate.
            var exStyle = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
            exStyle |= (long)(NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE);
            NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(exStyle));

            // 3. Strip the frame bits (the real shadow/outline source).
            WindowHelpers.StripWindowFrame(hwnd);

            // 4. DWM alpha composition over the whole client area —
            // without it the window renders as an opaque box (the
            // overlay tried skipping it in builds #313 and #318 and
            // went black on Word both times — the #318 theory that
            // the LAYERED bit caused the black box was wrong, see
            // the file header). On Win8+ this call produces NO blur
            // effect (Microsoft Learn, DWM Blur Behind Overview) —
            // it only makes DWM honour the window's alpha, and the
            // composition veils the backdrop grey. The overlay narrows
            // that veil to the highlight strips with SetBlurRegion below.
            if (enableBlurBehind)
            {
                var blurBehind = new NativeMethods.DWM_BLURBEHIND
                {
                    dwFlags = NativeMethods.DWM_BB_ENABLE,
                    fEnable = true,
                    hRgnBlur = IntPtr.Zero,
                };
                NativeMethods.DwmEnableBlurBehindWindow(hwnd, ref blurBehind);
            }

            // Suppress the faint 1 px accent border Win11 draws around
            // top-level windows.
            int noBorder = NativeMethods.DWMWA_COLOR_NONE;
            NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_BORDER_COLOR, ref noBorder, sizeof(int));

            // 5. Transparent composition brush as the system backdrop.
            window.SystemBackdrop = new TransparentSystemBackdrop();

            // 6. Clear the native surface to black so untouched pixels
            // are transparent instead of theme-white.
            var brush = NativeMethods.CreateSolidBrush(0);
            var proc = new NativeMethods.WindowSubclassProc(TransparentWindowProc);
            lock (_states)
            {
                _states[hwnd] = new State { Brush = brush, Proc = proc };
            }
            NativeMethods.SetWindowSubclass(hwnd, proc, BackgroundSubclassId, UIntPtr.Zero);
            var hdc = NativeMethods.GetDC(hwnd);
            if (hdc != IntPtr.Zero)
            {
                ClearNativeBackground(hwnd, hdc, brush);
                NativeMethods.ReleaseDC(hwnd, hdc);
            }

            // Topmost without showing — the caller shows the window.
            NativeMethods.SetWindowPos(hwnd, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0,
                NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
            return true;
        }
        catch
        {
            return false;
        }
    }

    // Region-limited blur (on-page overlay only, build #319): confine the
    // DWM blur to the highlight strips, so the glass veil — the grey tint
    // over the whole paragraph window in #311/#314/#316 — only darkens the
    // backdrop UNDER the highlight fill, where it is invisible. Outside
    // the region DWM uses the window's alpha channel instead (Microsoft
    // Learn, DWM Blur Behind Overview), so alpha-0 pixels stay fully
    // transparent. The strips arrive in DIPs relative to the window
    // origin; the region is in client-area physical pixels (the window
    // is frameless, so client origin == window origin). The region is
    // owned by the caller and is freed as soon as the call returns
    // (Microsoft Learn, DwmEnableBlurBehindWindow), so it is deleted in
    // a finally. Returns false when the window has no handle yet. Call
    // after every ShowFrames (the strips move with each segment); an
    // empty strip list clears the blur to nowhere, leaving the whole
    // window transparent.
    public static bool SetBlurRegion(Window window, IReadOnlyList<(double Left, double Top, double Right, double Bottom)> strips, double scale)
    {
        var hwnd = WindowNative.GetWindowHandle(window);
        if (hwnd == IntPtr.Zero)
            return false;
        IntPtr region = IntPtr.Zero;
        try
        {
            // One rect per strip, OR-ed together; an empty list leaves an
            // empty region (no blur anywhere — the whole window stays
            // transparent instead of showing a stale strip's veil).
            region = NativeMethods.CreateRectRgn(0, 0, 0, 0);
            if (region == IntPtr.Zero)
                return false;
            foreach (var strip in strips)
            {
                // Round outward so the blur fully covers under the
                // highlight; a sub-pixel rim past the fill is invisible.
                var left = (int)Math.Floor(strip.Left * scale);
                var top = (int)Math.Floor(strip.Top * scale);
                var right = (int)Math.Ceiling(strip.Right * scale);
                var bottom = (int)Math.Ceiling(strip.Bottom * scale);
                var rect = NativeMethods.CreateRectRgn(left, top, Math.Max(right, left + 1), Math.Max(bottom, top + 1));
                if (rect == IntPtr.Zero)
                    continue;
                try
                {
                    NativeMethods.CombineRgn(region, region, rect, NativeMethods.RGN_OR);
                }
                finally
                {
                    NativeMethods.DeleteObject(rect);
                }
            }
            var blurBehind = new NativeMethods.DWM_BLURBEHIND
            {
                dwFlags = NativeMethods.DWM_BB_ENABLE | NativeMethods.DWM_BB_BLURREGION,
                fEnable = true,
                hRgnBlur = region,
            };
            return NativeMethods.DwmEnableBlurBehindWindow(hwnd, ref blurBehind) == 0;
        }
        finally
        {
            if (region != IntPtr.Zero)
                NativeMethods.DeleteObject(region);
        }
    }

    private static IntPtr TransparentWindowProc(
        IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam, UIntPtr subclassId, UIntPtr referenceData)
    {
        if (message == NativeMethods.WM_ERASEBKGND)
        {
            IntPtr brush;
            lock (_states)
            {
                brush = _states.TryGetValue(hwnd, out var s) ? s.Brush : IntPtr.Zero;
            }
            if (ClearNativeBackground(hwnd, wParam, brush))
                return new IntPtr(1);
        }
        return NativeMethods.DefSubclassProc(hwnd, message, wParam, lParam);
    }

    private static bool ClearNativeBackground(IntPtr hwnd, IntPtr hdc, IntPtr brush)
    {
        if (hdc == IntPtr.Zero || brush == IntPtr.Zero)
            return false;
        if (!NativeMethods.GetClientRect(hwnd, out var rect))
            return false;
        return NativeMethods.FillRect(hdc, ref rect, brush) != 0;
    }

    /// <summary>A SystemBackdrop (the same extension point Mica/Acrylic
    /// use) that hands the window a fully transparent composition brush
    /// instead of a material. ICompositionSupportsSystemBackdrop expects
    /// a Windows.UI.Composition.CompositionBrush from the OS-level
    /// compositor — not the Microsoft.UI.Composition.Compositor used for
    /// XAML element visuals — so a dedicated Compositor is created here
    /// (the standard pattern for custom system backdrops).</summary>
    private sealed class TransparentSystemBackdrop : SystemBackdrop
    {
        private WindowsSystemDispatcherQueueHelper? _dispatcherQueueHelper;
        private Windows.UI.Composition.Compositor? _compositor;

        protected override void OnTargetConnected(
            Microsoft.UI.Composition.ICompositionSupportsSystemBackdrop connectedTarget, XamlRoot xamlRoot)
        {
            base.OnTargetConnected(connectedTarget, xamlRoot);
            _dispatcherQueueHelper = new WindowsSystemDispatcherQueueHelper();
            _dispatcherQueueHelper.EnsureWindowsSystemDispatcherQueueController();
            _compositor = new Windows.UI.Composition.Compositor();
            // Fully transparent (A=0). Built with FromArgb, not
            // Colors.Transparent — Windows.UI.Colors does not resolve in
            // this project (CS0234, CI #80).
            connectedTarget.SystemBackdrop = _compositor.CreateColorBrush(Color.FromArgb(0, 0, 0, 0));
        }

        protected override void OnTargetDisconnected(
            Microsoft.UI.Composition.ICompositionSupportsSystemBackdrop disconnectedTarget)
        {
            disconnectedTarget.SystemBackdrop = null;
            _compositor?.Dispose();
            _compositor = null;
            base.OnTargetDisconnected(disconnectedTarget);
        }
    }

    /// <summary>Ensures the current thread has a DispatcherQueue, which
    /// Windows.UI.Composition.Compositor requires to construct. The app's
    /// UI thread already has one by the time a window is created, so in
    /// practice this is a cheap no-op guard.</summary>
    private sealed class WindowsSystemDispatcherQueueHelper
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct DispatcherQueueOptions
        {
            internal int dwSize;
            internal int threadType;
            internal int apartmentType;
        }

        [DllImport("CoreMessaging.dll")]
        private static extern int CreateDispatcherQueueController(
            [In] DispatcherQueueOptions options,
            [In, Out, MarshalAs(UnmanagedType.IUnknown)] ref object? dispatcherQueueController);

        private object? _dispatcherQueueController;

        public void EnsureWindowsSystemDispatcherQueueController()
        {
            if (Windows.System.DispatcherQueue.GetForCurrentThread() != null)
                return;

            if (_dispatcherQueueController == null)
            {
                var options = new DispatcherQueueOptions
                {
                    dwSize = Marshal.SizeOf<DispatcherQueueOptions>(),
                    threadType = 2,    // DQTYPE_THREAD_CURRENT
                    apartmentType = 2, // DQTAT_COM_STA
                };
                CreateDispatcherQueueController(options, ref _dispatcherQueueController);
            }
        }
    }
}
