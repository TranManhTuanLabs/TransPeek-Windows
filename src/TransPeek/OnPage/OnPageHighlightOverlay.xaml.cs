// Spike overlay window (bước 0): draws the probed word frames over the app being
// read. Transparent + click-through + never takes focus, on top of the trigger
// icon's TransparentWindow recipe: the recipe alone gives transparency, the
// WS_EX_LAYERED + WS_EX_TRANSPARENT pair is what lets mouse clicks fall
// through to the app below (Microsoft Learn, "Layered Windows": hit-testing
// a layered window follows its shape and alpha, but with WS_EX_TRANSPARENT
// the shape is ignored and mouse events pass to the windows underneath —
// TRANSPARENT alone, build #310, left clicks stuck on the overlay). The
// window is sized to the paragraph area only (build #314): with blur-behind
// back on, a full-monitor window veils the whole screen (#311) — a
// paragraph-sized one only veils the text being read. The frames are
// drawn in DIPs, converted from the probe's physical pixels.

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

    // Transparent + click-through: the icon's 6-step recipe in full
    // (blur-behind back on — without it the window renders as an
    // opaque black box, build #313; the glass only veils the
    // paragraph-sized window now, not the whole monitor), then the
    // WS_EX_LAYERED + WS_EX_TRANSPARENT bits on top (the documented
    // click-through pair — see the file header). The applied bits are read
    // back and logged, so the spike can tell whether the style stuck.
    private void ApplyClickThroughTransparency()
    {
        if (_transparentApplied)
            return;
        // Blur-behind restored (build #314): skipping it made the
        // window opaque black on Word (#313) — the recipe needs all
        // six steps; the window is paragraph-sized now, so the glass
        // darkening stays over the text being read.
        if (!TransparentWindow.MakeTransparent(this, enableBlurBehind: true))
        {
            OnPageSpikeLog.AppendLine("[Overlay] MakeTransparent failed");
            return;
        }
        var hwnd = WindowNative.GetWindowHandle(this);
        var exStyle = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
        exStyle |= (long)(NativeMethods.WS_EX_TRANSPARENT | NativeMethods.WS_EX_LAYERED);
        NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(exStyle));
        NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER |
            NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_FRAMECHANGED);
        var applied = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
        _transparentApplied = true;
        OnPageSpikeLog.AppendLine($"[Overlay] transparent applied={((applied & (long)NativeMethods.WS_EX_TRANSPARENT) != 0)} layered={((applied & (long)NativeMethods.WS_EX_LAYERED) != 0)} noactivate={((applied & (long)NativeMethods.WS_EX_NOACTIVATE) != 0)} toolwindow={((applied & (long)NativeMethods.WS_EX_TOOLWINDOW) != 0)} blur=True");
    }

    // Draw the probed word frames in a window sized to the paragraph
    // area (physical pixels). First word (the word-start anchor) is drawn stronger; the rest use the
    // reader word highlight fill (#5666F0, alpha 0.30). Frames are
    // positioned relative to the window's own origin.
    public void ShowFrames(IReadOnlyList<WordFrame> frames, Rectangle windowBounds)
    {
        var scale = WindowHelpers.DpiScale(this);
        WindowHelpers.MoveAndResize(this, windowBounds.X, windowBounds.Y, windowBounds.Width, windowBounds.Height);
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
            Canvas.SetLeft(border, (frame.Rect.X - windowBounds.X) / scale);
            Canvas.SetTop(border, (frame.Rect.Y - windowBounds.Y) / scale);
            FrameCanvas.Children.Add(border);
        }
        WindowHelpers.ShowWithoutActivation(this);
    }

    // Hide the overlay and drop its frames (session ended).
    public void HideOverlay()
    {
        FrameCanvas.Children.Clear();
        WindowHelpers.Hide(this);
        // Logged so the next test round can prove the overlay really hid
        // (the 09/12 company log had no hide line at all).
        OnPageSpikeLog.AppendLine("[Spike] overlay hidden");
    }
}
