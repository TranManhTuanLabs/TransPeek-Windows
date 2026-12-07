// Spike overlay window (bước 0): draws the probed word frames over the app being
// read. Transparent + click-through + never takes focus, on top of the trigger
// icon's TransparentWindow recipe: the recipe alone gives transparency, the
// WS_EX_TRANSPARENT bit is what lets mouse clicks fall through to the app below.
// The window covers one whole monitor (the one holding the paragraph); the
// frames are drawn in DIPs, converted from the probe's physical pixels.

using System.Drawing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using TransPeek.Interop;
// Alias rather than "using Windows.UI": both System.Drawing and
// Windows.UI declare a Color class, and importing both namespaces
// makes every Color.X reference ambiguous (CS0104, Build #309 —
// same pattern as TransparentWindow.cs).
using Color = Windows.UI.Color;
using WinRT.Interop;

namespace TransPeek.OnPage;

public sealed partial class OnPageHighlightOverlay : Window
{
    private bool _transparentApplied;

    public OnPageHighlightOverlay()
    {
        InitializeComponent();
        // Loaded runs while the window is first shown, so the handle is ready
        // (same pattern as SpeakerIndicatorWindow).
        if (Content is FrameworkElement contentRoot)
        {
            contentRoot.Loaded += (_, _) => ApplyClickThroughTransparency();
        }
    }

    // Transparent + click-through: the icon's 6-step recipe first, then the
    // WS_EX_TRANSPARENT bit on top. The applied bits are read back and logged,
    // so the spike can tell whether the style actually stuck.
    private void ApplyClickThroughTransparency()
    {
        if (_transparentApplied)
            return;
        if (!TransparentWindow.MakeTransparent(this))
        {
            OnPageSpikeLog.AppendLine("[Overlay] MakeTransparent failed");
            return;
        }
        var hwnd = WindowNative.GetWindowHandle(this);
        var exStyle = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
        exStyle |= (long)NativeMethods.WS_EX_TRANSPARENT;
        NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(exStyle));
        NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER |
            NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_FRAMECHANGED);
        var applied = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
        _transparentApplied = true;
        OnPageSpikeLog.AppendLine($"[Overlay] transparent applied={((applied & (long)NativeMethods.WS_EX_TRANSPARENT) != 0)} layered={((applied & (long)NativeMethods.WS_EX_LAYERED) != 0)} noactivate={((applied & (long)NativeMethods.WS_EX_NOACTIVATE) != 0)} toolwindow={((applied & (long)NativeMethods.WS_EX_TOOLWINDOW) != 0)}");
    }

    // Draw the probed word frames over the given monitor (physical pixels).
    // First word (the word-start anchor) is drawn stronger; the rest use the
    // reader word highlight fill (#5666F0, alpha 0.30).
    public void ShowFrames(IReadOnlyList<WordFrame> frames, Rectangle monitorBounds)
    {
        var scale = WindowHelpers.DpiScale(this);
        WindowHelpers.MoveAndResize(this, monitorBounds.X, monitorBounds.Y, monitorBounds.Width, monitorBounds.Height);
        FrameCanvas.Children.Clear();
        for (var i = 0; i < frames.Count; i++)
        {
            var frame = frames[i];
            if (frame.Rect.IsEmpty)
                continue;
            var border = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(i == 0 ? (byte)0x73 : (byte)0x4D, 0x56, 0x66, 0xF0)),
                Width = Math.Max(1, frame.Rect.Width / scale),
                Height = Math.Max(1, frame.Rect.Height / scale),
            };
            Canvas.SetLeft(border, (frame.Rect.X - monitorBounds.X) / scale);
            Canvas.SetTop(border, (frame.Rect.Y - monitorBounds.Y) / scale);
            FrameCanvas.Children.Add(border);
        }
        WindowHelpers.ShowWithoutActivation(this);
    }

    // Hide the overlay and drop its frames (session ended).
    public void HideOverlay()
    {
        FrameCanvas.Children.Clear();
        WindowHelpers.Hide(this);
    }
}
