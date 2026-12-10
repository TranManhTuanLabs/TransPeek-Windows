// P/Invoke surface for the Win32 calls the app needs (hotkeys, input
// simulation, window styles, GDI capture, D3D interop). Plain DllImport
// declarations — no CsWin32 codegen — so the surface is reviewable in one
// file. Every method is used by exactly one service; see the callers.

using System.Runtime.InteropServices;

namespace TransPeek.Interop;

internal static class NativeMethods
{
    // ----- user32: hotkeys -----
    public const int WM_HOTKEY = 0x0312;
    public const uint WM_MOUSEWHEEL = 0x020A;
    public const int WM_QUIT = 0x0012;
    public const uint MOD_ALT = 0x0001;
    public const uint MOD_CONTROL = 0x0002;
    public const uint MOD_SHIFT = 0x0004;
    public const uint MOD_WIN = 0x0008;

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    // ----- user32: input simulation (clipboard fallback: Ctrl+C) -----
    public const uint INPUT_KEYBOARD = 1;
    public const uint KEYEVENTF_KEYUP = 0x0002;
    public const ushort VK_CONTROL = 0x11;
    public const ushort VK_C = 0x43;

    // ----- user32: global key state (Alt preview, Style B) -----
    // GetAsyncKeyState reads the GLOBAL hardware key state — it works
    // whatever app is frontmost, unlike GetKeyStateForCurrentThread,
    // which only reflects keys delivered to this thread's windows. The
    // float icon must see Alt held while the user selects text in
    // ANOTHER app (mac bug, build #235: a local flags monitor never
    // fired there). High bit (0x8000) = key is down. Polled every 0.1s
    // while the icon is visible; see TriggerIconWindow.
    public const ushort VK_MENU = 0x12;

    [DllImport("user32.dll")]
    public static extern short GetAsyncKeyState(ushort vKey);

    [StructLayout(LayoutKind.Sequential)]
    public struct INPUT
    {
        public uint type;
        public InputUnion U;
        public static int Size => Marshal.SizeOf<INPUT>();
    }

    [StructLayout(LayoutKind.Explicit)]
    public struct InputUnion
    {
        [FieldOffset(0)] public KEYBDINPUT ki;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    public static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    // ----- user32: windows -----
    public const int GWL_EXSTYLE = -20;
    public const uint WS_EX_TOOLWINDOW = 0x00000080;
    public const uint WS_EX_TOPMOST = 0x00000008;
    public const uint WS_EX_NOACTIVATE = 0x08000000;
    public const uint WS_EX_LAYERED = 0x00080000;
    // Click-through (spike bước 0, on-page overlay): with this bit the window
    // manager skips the window during mouse hit-testing, so clicks fall through
    // to the app below (Microsoft Learn, Extended Window Styles). Only used by
    // the overlay so far — the icon/panel must keep receiving clicks.
    public const uint WS_EX_TRANSPARENT = 0x00000020;
    public const int SW_HIDE = 0;
    public const int SW_SHOW = 5;
    public const int SW_RESTORE = 9;

    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    public static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(IntPtr hWnd);

    // AttachThreadInput (winuser.h, User32.dll — Microsoft Learn):
    // share one thread's input state with another's, so a
    // SetForegroundWindow that the foreground lockdown refused (a timer
    // firing while the user works in another app) can still bring our
    // window forward. A thread cannot attach to itself. Fails if either
    // thread has no message queue — both sides here are UI threads.
    [DllImport("user32.dll")]
    public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

    // ----- user32: foreground window (alternative icon gate) -----
    // GetForegroundWindow returns the HWND of the window the user is
    // currently working in. The alternative icon only watches a Read
    // surface, so App's gate compares it against the Fast Read
    // window's and the panel's HWNDs (captured on the UI thread at
    // creation — a WinUI Window must not be touched from the
    // monitor's background thread). Microsoft Learn:
    // GetForegroundWindow, winuser.h, User32.dll.
    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
        int x, int y, int cx, int cy, uint uFlags);

    // Window region (float icon, 2026-11-15): cut the icon window into a
    // circle so it stays round even when DWM blur-behind fails and the
    // transparent backdrop shows a grey square (Lenovo T460S). The region
    // is in PHYSICAL pixels. After a successful SetWindowRgn the OS owns
    // the region — do NOT DeleteObject it; on failure, delete it.
    // (Microsoft Learn: SetWindowRgn, winuser.h, User32.dll;
    // CreateEllipticRgn, wingdi.h, Gdi32.dll.)
    [DllImport("user32.dll", SetLastError = true)]
    public static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool bRedraw);

    [DllImport("gdi32.dll", SetLastError = true)]
    public static extern IntPtr CreateEllipticRgn(int nLeftRect, int nTopRect, int nRightRect, int nBottomRect);

    // Region-limited blur (on-page overlay, build #319): CreateRectRgn
    // builds one rect of the blur region, CombineRgn ORs them together
    // (Microsoft Learn, DWM Blur Behind Overview — the blur applies only
    // inside hRgnBlur; outside it the window's alpha is used). The region
    // is in physical pixels, in client-area coordinates. (wingdi.h,
    // Gdi32.dll — same pattern as CreateEllipticRgn above.)
    [DllImport("gdi32.dll", SetLastError = true)]
    public static extern IntPtr CreateRectRgn(int nLeftRect, int nTopRect, int nRightRect, int nBottomRect);

    [DllImport("gdi32.dll", SetLastError = true)]
    public static extern int CombineRgn(IntPtr hrgnDest, IntPtr hrgnSrc1, IntPtr hrgnSrc2, int fnCombineMode);
    public const int RGN_OR = 2;

    public static readonly IntPtr HWND_TOPMOST = new(-1);
    public const uint SWP_NOMOVE = 0x0002;
    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_NOZORDER = 0x0004;
    public const uint SWP_SHOWWINDOW = 0x0040;
    public const uint SWP_FRAMECHANGED = 0x0020;

    // Dragging a borderless window: SendMessage(WM_NCLBUTTONDOWN,
    // HTCAPTION) hands the drag to Windows (smooth, multi-monitor aware).
    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    public const uint WM_NCLBUTTONDOWN = 0x00A1;
    public const int HTCAPTION = 2;

    [DllImport("user32.dll")]
    public static extern bool GetCursorPos(out POINT lpPoint);

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    public static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

    [DllImport("user32.dll")]
    public static extern uint GetDpiForWindow(IntPtr hWnd);

    // ----- message-only window for the hotkey thread -----
    public const uint WS_OVERLAPPED = 0x00000000;
    public const int HWND_MESSAGE = -3;

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern ushort RegisterClassEx([In] ref WNDCLASSEX lpwcx);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct WNDCLASSEX
    {
        public uint cbSize;
        public uint style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public IntPtr hInstance;
        public IntPtr hIcon;
        public IntPtr hCursor;
        public IntPtr hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
        public IntPtr hIconSm;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr CreateWindowEx(
        uint dwExStyle, string lpClassName, string lpWindowName, uint dwStyle,
        int x, int y, int nWidth, int nHeight,
        IntPtr hWndParent, IntPtr hMenu, IntPtr hInstance, IntPtr lpParam);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool DestroyWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern int GetMessage(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll")]
    public static extern bool TranslateMessage([In] ref MSG lpMsg);

    [DllImport("user32.dll")]
    public static extern IntPtr DispatchMessage([In] ref MSG lpMsg);

    [DllImport("user32.dll")]
    public static extern IntPtr DefWindowProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern void PostQuitMessage(int nExitCode);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool PostThreadMessage(uint idThread, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll")]
    public static extern uint GetCurrentThreadId();

    [StructLayout(LayoutKind.Sequential)]
    public struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public POINT pt;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr GetModuleHandle(string? lpModuleName);

    // ----- gdi32: BitBlt fallback capture -----
    public const uint SRCCOPY = 0x00CC0020;

    [DllImport("gdi32.dll", SetLastError = true)]
    public static extern IntPtr CreateCompatibleDC(IntPtr hdc);

    [DllImport("gdi32.dll", SetLastError = true)]
    public static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int nWidth, int nHeight);

    [DllImport("gdi32.dll", SetLastError = true)]
    public static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);

    [DllImport("gdi32.dll", SetLastError = true)]
    public static extern bool BitBlt(IntPtr hdcDest, int nXDest, int nYDest, int nWidth, int nHeight,
        IntPtr hdcSrc, int nXSrc, int nYSrc, uint dwRop);

    [DllImport("gdi32.dll", SetLastError = true)]
    public static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll", SetLastError = true)]
    public static extern bool DeleteObject(IntPtr hObject);

    [DllImport("gdi32.dll", SetLastError = true)]
    public static extern int GetDIBits(IntPtr hdc, IntPtr hbmp, uint uStartScan, uint cScanLines,
        IntPtr lpvBits, ref BITMAPINFO lpbmi, uint uUsage);

    public const uint DIB_RGB_COLORS = 0;

    [StructLayout(LayoutKind.Sequential)]
    public struct BITMAPINFOHEADER
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct BITMAPINFO
    {
        public BITMAPINFOHEADER bmiHeader;
        public uint bmiColors;
    }

    // ----- d3d11: WinRT IDirect3DDevice from a DXGI device -----
    // CreateDirect3D11DeviceFromDXGIDevice is the documented bridge between
    // a D3D11 device and Windows.Graphics.Capture's IDirect3DDevice.
    [DllImport("d3d11.dll", ExactSpelling = true)]
    public static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgiDevice, out IntPtr graphicsDevice);

    // ----- user32: monitor work area (DisplayArea.FindAll replacement)
    // -----
    // DisplayArea.FindAll() throws InvalidCastException ("NamedResource
    // Not Found") on some machines: enumerating the WinRT display list
    // fails in unpackaged apps (crash.log, 2026-11-12). MonitorFromPoint
    // + GetMonitorInfo give the same work area with pure Win32 calls.
    public const uint MONITOR_DEFAULTTONEAREST = 2;
    public const uint SPI_GETWORKAREA = 0x0030;

    [DllImport("user32.dll")]
    public static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MONITORINFO
    {
        public uint cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool SystemParametersInfo(uint uiAction, uint uiParam, out RECT pvParam, uint fWinIni);

    // ----- user32: low-level mouse hook (click-outside-to-dismiss) -----
    public const int WH_MOUSE_LL = 14;
    public const int WM_LBUTTONDOWN = 0x0201;
    public const int WM_RBUTTONDOWN = 0x0204;

    // ----- user32: low-level keyboard hook (Esc-to-dismiss) -----
    // The panel is a no-activate window: it never receives keyboard
    // input, so its Esc accelerator is dead until the user clicks into
    // it first (0.1.3.54 test). A WH_KEYBOARD_LL hook sees Esc while
    // the panel is visible, whatever window has focus.
    public const int WH_KEYBOARD_LL = 13;
    public const int WM_KEYDOWN = 0x0100;
    public const int WM_SYSKEYDOWN = 0x0104;
    public const int VK_ESCAPE = 0x1B;

    public delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    public struct MSLLHOOKSTRUCT
    {
        public POINT pt;
        public uint mouseData;
        public uint flags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    // ----- user32: window enumeration (Esc-pill diagnostic) -----
    // A floating white "Esc" pill keeps appearing above the panel and
    // in the capture screen, but no TransPeek XAML or code creates an
    // "Esc" button, tooltip or label (full search 2026-11-14: the only
    // "Esc" strings are comments and the panel/Settings hint texts).
    // This enumeration lists every visible top-level window with its
    // owning process, so the pill's owner can be identified for certain
    // instead of guessed. See WindowDiagnostics.
    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern int GetWindowTextW(IntPtr hWnd, System.Text.StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
    // (RECT is already defined above, line 261 — used by MONITORINFO /
    // SystemParametersInfo — so it is NOT redefined here.)

    // ----- dwmapi / comctl32: truly transparent floating window -----
    // WinUI 3 has no built-in transparent window background: a "Transparent"
    // XAML background renders as an opaque box (white in Light mode), so the
    // 30 px trigger-icon circle was invisible against its own window and the
    // icon looked like a white square with a shadow (Manh 2026-11-14, build
    // 78). The fix that actually works (Action-Wheel pattern, a WinUI 3 radial
    // menu with real per-pixel alpha) needs ALL of these together:
    //   * a custom SystemBackdrop holding a transparent composition brush,
    //   * DwmEnableBlurBehindWindow(fEnable: true, null region) so DWM
    //     composites the window with alpha,
    //   * the native client surface cleared to BLACK (WinUI clears it with
    //     the theme background first; black + alpha composition = fully
    //     transparent pixels), via a window subclass on WM_ERASEBKGND,
    //   * the frame bits stripped (StripWindowFrame) — SetBorderAndTitleBar
    //     leaves WS_DLGFRAME, which is what the white outline/shadow came
    //     from. Drop any one of these and the window is an opaque box.
    public const int GWL_STYLE = -16;
    public const uint WS_CAPTION = 0x00C00000;
    public const uint WS_BORDER = 0x00800000;
    public const uint WS_DLGFRAME = 0x00400000;
    public const uint WS_THICKFRAME = 0x00040000;
    public const uint WS_EX_WINDOWEDGE = 0x00000100;
    public const uint WS_EX_CLIENTEDGE = 0x00000200;
    public const uint WS_EX_STATICEDGE = 0x00020000;
    public const uint WS_EX_DLGMODALFRAME = 0x00000001;
    public const uint SWP_NOACTIVATE = 0x0010;

    [DllImport("dwmapi.dll")]
    public static extern int DwmEnableBlurBehindWindow(IntPtr hWnd, ref DWM_BLURBEHIND pBlurBehind);

    [StructLayout(LayoutKind.Sequential)]
    public struct DWM_BLURBEHIND
    {
        public uint dwFlags;
        [MarshalAs(UnmanagedType.Bool)] public bool fEnable;
        public IntPtr hRgnBlur;
        [MarshalAs(UnmanagedType.Bool)] public bool fTransitionOnMaximized;
    }
    public const uint DWM_BB_ENABLE = 0x1;
    public const uint DWM_BB_BLURREGION = 0x2; // DWM Blur Behind Constants (Microsoft Learn)

    [DllImport("dwmapi.dll")]
    public static extern int DwmSetWindowAttribute(IntPtr hWnd, int dwAttribute, ref int pvAttribute, int cbAttribute);
    public const int DWMWA_BORDER_COLOR = 34;
    public const int DWMWA_COLOR_NONE = unchecked((int)0xFFFFFFFE);
    public const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    public const int DWMWCP_DONOTROUND = 1;

    [DllImport("user32.dll")]
    public static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    public static extern int FillRect(IntPtr hDC, ref RECT lprc, IntPtr hbr);

    [DllImport("gdi32.dll")]
    public static extern IntPtr CreateSolidBrush(uint crColor);

    public delegate IntPtr WindowSubclassProc(
        IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam, UIntPtr uIdSubclass, UIntPtr dwRefData);

    [DllImport("comctl32.dll")]
    public static extern bool SetWindowSubclass(
        IntPtr hWnd, WindowSubclassProc pfnSubclass, UIntPtr uIdSubclass, UIntPtr dwRefData);

    [DllImport("comctl32.dll")]
    public static extern bool RemoveWindowSubclass(
        IntPtr hWnd, WindowSubclassProc pfnSubclass, UIntPtr uIdSubclass);

    [DllImport("comctl32.dll")]
    public static extern IntPtr DefSubclassProc(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam);

    public const uint WM_ERASEBKGND = 0x0014;

    // ----- user32: minimum window size -----
    // WM_GETMINMAXINFO (0x0024): sent when the user drags a window
    // border, before the size changes. Returning a MINMAXINFO with
    // ptMinTrackSize set stops the drag at that size — the OS enforces
    // the minimum, so the window can never go below it (unlike a
    // post-hoc clamp, which lets the window shrink and then snaps it
    // back). Used by the translate panel (Manh 2026-11-16: the output
    // kept hiding when the panel was dragged small).
    public const uint WM_GETMINMAXINFO = 0x0024;

    [StructLayout(LayoutKind.Sequential)]
    public struct MINMAXINFO
    {
        public POINT ptReserved;
        public POINT ptMaxSize;
        public POINT ptMaxPosition;
        public POINT ptMinTrackSize;
        public POINT ptMaxTrackSize;
    }
}
