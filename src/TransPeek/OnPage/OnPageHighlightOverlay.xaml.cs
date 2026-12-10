// Spike overlay window (bước 0): draws the probed word frames over the app being
// read. Transparent + click-through + never takes focus, on top of the trigger
// icon's TransparentWindow recipe — but WITHOUT blur-behind and WITHOUT
// WS_EX_LAYERED (build #318). The recipe alone gives transparency; blur
// on Win8+ produces no blur effect at all (Microsoft Learn, DWM Blur
// Behind Overview) — it only makes DWM honour the window's alpha, and
// that composition path veils the backdrop grey (#311/#314/#316: the
// paragraph area stayed grey-tinted). LAYERED forces CPU composition, so
// the WinUI swap chain never paints into it (Kenny Kerr, Microsoft
// Learn: layered windows are processed by the CPU; DirectX is "left out
// in the cold") — that is why #313 (blur off + LAYERED) went opaque
// black: only the black-cleared GDI surface showed. Without both, the
// swap chain composites normally through the transparent system backdrop.
// Click-through now comes from WM_NCHITTEST → HTTRANSPARENT in the
// TransparentWindow subclass (same-thread per the Learn doc — whether
// clicks reach Word/Chrome in other processes is test #1 for this
// build; the fallback is WS_EX_LAYERED + WS_EX_TRANSPARENT, which #311
// verified by hand). The window is sized to the paragraph area only
// (build #314). The frames are drawn in DIPs, converted from the probe's
// physical pixels.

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

    // Transparent + click-through, no blur, no LAYERED (build #318):
    // the icon's recipe minus the blur step (which veils the backdrop
    // grey on Win11 — no blur effect, only alpha-honouring, per
    // Microsoft Learn) and minus the LAYERED bit (which hides the swap
    // chain — #313's black box). Click-through comes from WM_NCHITTEST
    // → HTTRANSPARENT in the TransparentWindow subclass; the applied
    // bits are read back and logged, so the spike can tell whether the
    // style stuck. If clicks stick on the overlay in the test, revert
    // to blur + LAYERED (build #316) and try region-limited blur under
    // the highlight strip instead.
    private void ApplyClickThroughTransparency()
    {
        if (_transparentApplied)
            return;
        if (!TransparentWindow.MakeTransparent(this, enableBlurBehind: false, hitTestTransparent: true))
        {
            OnPageSpikeLog.AppendLine("[Overlay] MakeTransparent failed");
            return;
        }
        var hwnd = WindowNative.GetWindowHandle(this);
        var applied = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
        _transparentApplied = true;
        OnPageSpikeLog.AppendLine($"[Overlay] transparent applied=True layered={((applied & (long)NativeMethods.WS_EX_LAYERED) != 0)} noactivate={((applied & (long)NativeMethods.WS_EX_NOACTIVATE) != 0)} toolwindow={((applied & (long)NativeMethods.WS_EX_TOOLWINDOW) != 0)} blur=False hittst=True");
    }

    // Draw the probed word frames in a window sized to the paragraph
    // area (physical pixels). First word (the word-start anchor) is drawn stronger; the rest use the
    // reader word highlight fill (#5666F0, alpha 0.30). Frames are
    // positioned relative to the window's own origin. Returns how many
    // continuous strips were drawn (for the log).
    //
    // Words on the same line are merged into ONE strip (build #318):
    // separate chips left the gaps between words showing the tinted
    // background, which read as divider lines. A strip spans from the
    // first word's left edge to the last word's right edge on that line,
    // so the highlight reads as one continuous band; the anchor word is
    // drawn on top of its strip with the stronger alpha. Same probe
    // frames, same fill colour — only the drawing changes.
    public int ShowFrames(IReadOnlyList<WordFrame> frames, Rectangle windowBounds)
    {
        var scale = WindowHelpers.DpiScale(this);
        WindowHelpers.MoveAndResize(this, windowBounds.X, windowBounds.Y, windowBounds.Width, windowBounds.Height);
        FrameCanvas.Children.Clear();
        // Word rects in DIPs, relative to the window origin.
        var dips = new List<(double Left, double Top, double Right, double Bottom)>();
        var anchor = (Left: 0.0, Top: 0.0, Right: 0.0, Bottom: 0.0);
        var hasAnchor = false;
        for (var i = 0; i < frames.Count; i++)
        {
            var frame = frames[i];
            if (frame.Rect.IsEmpty)
                continue;
            var rect = (
                Left: (frame.Rect.X - windowBounds.X) / scale,
                Top: (frame.Rect.Y - windowBounds.Y) / scale,
                Right: (frame.Rect.Right - windowBounds.X) / scale,
                Bottom: (frame.Rect.Bottom - windowBounds.Y) / scale);
            dips.Add(rect);
            if (i == 0)
            {
                anchor = rect;
                hasAnchor = true;
            }
        }
        var strips = MergeLineStrips(dips);
        foreach (var strip in strips)
            AddStrip(strip, 0x4D);
        // Anchor word on top of its strip, stronger (it composites over
        // the strip fill, so it ends up darker than the old single-chip
        // 0x73 — still the visibly strongest word, which is the point).
        if (hasAnchor)
            AddStrip(anchor, 0x73);
        WindowHelpers.ShowWithoutActivation(this);
        return strips.Count;
    }

    // One filled rectangle for a strip (or the anchor word).
    private void AddStrip((double Left, double Top, double Right, double Bottom) rect, byte alpha)
    {
        var border = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(alpha, 0x56, 0x66, 0xF0)),
            Width = Math.Max(1, rect.Right - rect.Left),
            Height = Math.Max(1, rect.Bottom - rect.Top),
        };
        Canvas.SetLeft(border, rect.Left);
        Canvas.SetTop(border, rect.Top);
        FrameCanvas.Children.Add(border);
    }

    // Group word rects by text line, then merge neighbours on a line
    // into continuous strips. A frame joins the current line when its top
    // is within a third of its own height of the line's top (UIA word
    // tops on one line differ by a few DIPs for ascenders/descenders,
    // far less than a line gap). Two neighbours merge when the gap
    // between them is at most half a line height — a normal word space
    // is ~0.2 line heights, so this covers spaces plus probe jitter
    // without bridging a real break (indent, column gap).
    private static List<(double Left, double Top, double Right, double Bottom)> MergeLineStrips(
        List<(double Left, double Top, double Right, double Bottom)> dips)
    {
        var sorted = dips.OrderBy(r => r.Top).ThenBy(r => r.Left).ToList();
        var strips = new List<(double Left, double Top, double Right, double Bottom)>();
        var lineTop = double.NaN;
        var lineHeight = 0.0;
        var strip = (Left: 0.0, Top: 0.0, Right: 0.0, Bottom: 0.0);
        var hasStrip = false;
        foreach (var rect in sorted)
        {
            var height = rect.Bottom - rect.Top;
            if (!hasStrip || Math.Abs(rect.Top - lineTop) > Math.Max(3.0, 0.3 * height))
            {
                if (hasStrip)
                    strips.Add(strip);
                lineTop = rect.Top;
                lineHeight = height;
                strip = rect;
                hasStrip = true;
                continue;
            }
            lineHeight = Math.Max(lineHeight, height);
            // Same line: merge when the gap is a word space, not a break.
            if (rect.Left - strip.Right <= 0.5 * lineHeight)
            {
                strip = (
                    Math.Min(strip.Left, rect.Left),
                    Math.Min(strip.Top, rect.Top),
                    Math.Max(strip.Right, rect.Right),
                    Math.Max(strip.Bottom, rect.Bottom));
            }
            else
            {
                strips.Add(strip);
                strip = rect;
            }
        }
        if (hasStrip)
            strips.Add(strip);
        return strips;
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
