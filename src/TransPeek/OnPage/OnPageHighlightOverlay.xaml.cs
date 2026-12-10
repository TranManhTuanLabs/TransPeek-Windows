// Spike overlay window (bước 0): draws the probed word frames over the app being
// read. Transparent + click-through + never takes focus, on top of the trigger
// icon's TransparentWindow recipe: the recipe alone gives transparency, the
// WS_EX_LAYERED + WS_EX_TRANSPARENT pair is what lets mouse clicks fall
// through to the app below (Microsoft Learn, "Layered Windows": hit-testing
// a layered window follows its shape and alpha, but with WS_EX_TRANSPARENT
// the shape is ignored and mouse events pass to the windows underneath —
// TRANSPARENT alone, build #310, left clicks stuck on the overlay). Five
// builds settle it (2026-12-10): blur is REQUIRED — skipping it went
// opaque black in both #313 and #318 — and LAYERED is REQUIRED for
// cross-process click-through (#318's WM_NCHITTEST → HTTRANSPARENT only
// passes the hit test within the same thread, so clicks stuck on Word/
// Chrome; reverted in build #319). The remaining grey tint over the
// paragraph area is the next step (region-limited blur under the
// highlight strips — SetBlurRegion, build #319). The window is sized to the
// (build #314): with blur-behind back on, a full-monitor window veils
// the whole screen (#311) — a paragraph-sized one only veils the text
// being read. The frames are drawn in DIPs, converted from the probe's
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
    // Static geometry from the last probe (physical pixels, set by
    // ShowFrames): the paragraph rect, the vertical-line rect, the
    // window bounds, and the DPI scale for the px → DIPs conversion.
    private Rectangle _paragraphRect;
    private Rectangle _lineRect;
    private Rectangle _windowBounds;
    private double _scale = 1.0;
    // Dynamic highlight state (bước 2): the current sentence's
    // merged strips and the current word's rect, both in DIPs
    // relative to the window origin. Empty = no sentence/word fill
    // (the block fill + line still show).
    private List<(double Left, double Top, double Right, double Bottom)> _sentenceStrips = [];
    private (double Left, double Top, double Right, double Bottom)? _wordRectDips;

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
    // opaque black box, builds #313 and #318; the glass only veils the
    // paragraph-sized window now, not the whole monitor), then the
    // WS_EX_LAYERED + WS_EX_TRANSPARENT bits on top (the documented
    // click-through pair — see the file header). The applied bits are read
    // back and logged, so the spike can tell whether the style stuck.
    private void ApplyClickThroughTransparency()
    {
        if (_transparentApplied)
            return;
        // Blur-behind restored (build #319): skipping it made the
        // window opaque black on Word (#313 and #318) — the recipe needs all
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
    //
    // Step 1 adds two layers around the strips (HIGHLIGHT_COLORS_
    // UX_SPEC §2, draw order block -> word -> vertical line): the
    // block fill over the whole paragraph rect, and the vertical line
    // in the gutter left of it. Both arrive in physical pixels and
    // are converted to DIPs like the word frames.
    //
    // Bước 2: the all-words strips + anchor are no longer drawn —
    // the highlight follows the voice now (UpdateHighlight, driven by
    // the session's WPM timer), so the strips live only as the merged
    // strip count for the log + the initial blur region. The drawing
    // itself is DrawAll, from the stored geometry + the current
    // sentence/word state.
    public int ShowFrames(IReadOnlyList<WordFrame> frames, Rectangle paragraphRect, Rectangle lineRect, Rectangle windowBounds)
    {
        // Apply transparency here, not only on Loaded: SetBlurRegion below
        // must run after the whole-window blur is enabled, and the Loaded
        // handler could otherwise run after it and reset the blur to the
        // whole window. MakeTransparent is idempotent per HWND, so the
        // Loaded handler later becomes a no-op backstop.
        ApplyClickThroughTransparency();
        var scale = WindowHelpers.DpiScale(this);
        WindowHelpers.MoveAndResize(this, windowBounds.X, windowBounds.Y, windowBounds.Width, windowBounds.Height);
        // Word rects in DIPs, relative to the window origin.
        var dips = new List<(double Left, double Top, double Right, double Bottom)>();
        foreach (var frame in frames)
        {
            if (frame.Rect.IsEmpty)
                continue;
            dips.Add((
                (frame.Rect.X - windowBounds.X) / scale,
                (frame.Rect.Y - windowBounds.Y) / scale,
                (frame.Rect.Right - windowBounds.X) / scale,
                (frame.Rect.Bottom - windowBounds.Y) / scale));
        }
        var strips = MergeLineStrips(dips);
        // Region-limited blur (build #319): confine the glass to the
        // highlight strips — outside them DWM uses the window's alpha,
        // so the backdrop shows through unmodified instead of
        // grey-tinted. Applied on every segment (the strips move).
        // Step 1: the block fill and the vertical line stay OUT of the
        // blur region on purpose — they are flat washes over an
        // unblurred backdrop, and blurring under them would veil the
        // whole paragraph again.
        var blurRegionOk = TransparentWindow.SetBlurRegion(this, strips, scale);
        OnPageSpikeLog.AppendLine($"[Overlay] blur region strips={strips.Count} ok={blurRegionOk}");
        // Remember the geometry for DrawAll / UpdateHighlight.
        _paragraphRect = paragraphRect;
        _lineRect = lineRect;
        _windowBounds = windowBounds;
        _scale = scale;
        _sentenceStrips = [];
        _wordRectDips = null;
        DrawAll();
        WindowHelpers.ShowWithoutActivation(this);
        return strips.Count;
    }

    // Move the highlight to the current sentence + word (bước 2,
    // driven by the session's WPM timer): the sentence's word frames
    // (physical pixels) become its merged strips, the current word
    // becomes the stronger single-word fill. An empty word rect means
    // no word fill (its frame was degraded — the sentence fill still
    // shows). Re-applies the blur region to the sentence strips, so
    // the glass follows the sentence being read, and redraws.
    public void UpdateHighlight(IReadOnlyList<Rectangle> sentenceWordRects, Rectangle wordRect)
    {
        var dips = new List<(double Left, double Top, double Right, double Bottom)>();
        foreach (var rect in sentenceWordRects)
        {
            if (rect.IsEmpty)
                continue;
            dips.Add(ToDips(rect, _windowBounds, _scale));
        }
        _sentenceStrips = MergeLineStrips(dips);
        _wordRectDips = wordRect.IsEmpty ? null : ToDips(wordRect, _windowBounds, _scale);
        var blurRegionOk = TransparentWindow.SetBlurRegion(this, _sentenceStrips, _scale);
        OnPageSpikeLog.AppendLine($"[Overlay] blur region strips={_sentenceStrips.Count} ok={blurRegionOk}");
        DrawAll();
    }

    // Draw every layer from the stored geometry + the current
    // sentence/word state, in spec order (block -> sentence -> word
    // -> vertical line; paragraph + underline join in step 3).
    private void DrawAll()
    {
        FrameCanvas.Children.Clear();
        // Step 1 block fill first (bottom layer): the whole paragraph
        // rect in pastel green, so the paragraph being read reads as
        // one block behind the sentence fill.
        if (!_paragraphRect.IsEmpty)
            AddFill(ToDips(_paragraphRect, _windowBounds, _scale), 0x4D, 0xBF, 0xF2, 0xB3);
        // Bước 2 sentence fill: the current sentence's merged strips
        // in pale violet (#ABB3FE, alpha 0.30 — spec §2).
        foreach (var strip in _sentenceStrips)
            AddFill(strip, 0x4D, 0xAB, 0xB3, 0xFE);
        // The current word on top of its sentence, stronger (the
        // reader word fill #5666F0 at the old anchor alpha 0x73).
        if (_wordRectDips.HasValue)
            AddFill(_wordRectDips.Value, 0x73, 0x56, 0x66, 0xF0);
        // Step 1 vertical line last (top layer): the thin solid bar in
        // the gutter left of the paragraph, full paragraph height.
        if (!_lineRect.IsEmpty)
            AddFill(ToDips(_lineRect, _windowBounds, _scale), 0xFF, 0x8C, 0xBF, 0xFF);
    }

    // One filled rectangle (a strip, the anchor word, the block fill,
    // or the vertical line) in DIPs, relative to the window origin.
    private void AddFill((double Left, double Top, double Right, double Bottom) rect, byte alpha, byte red, byte green, byte blue)
    {
        var border = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(alpha, red, green, blue)),
            Width = Math.Max(1, rect.Right - rect.Left),
            Height = Math.Max(1, rect.Bottom - rect.Top),
        };
        Canvas.SetLeft(border, rect.Left);
        Canvas.SetTop(border, rect.Top);
        FrameCanvas.Children.Add(border);
    }

    // A physical-pixel rect to DIPs, relative to the window origin
    // (same conversion as the word frames above).
    private static (double Left, double Top, double Right, double Bottom) ToDips(Rectangle rect, Rectangle windowBounds, double scale) => (
        (rect.X - windowBounds.X) / scale,
        (rect.Y - windowBounds.Y) / scale,
        (rect.Right - windowBounds.X) / scale,
        (rect.Bottom - windowBounds.Y) / scale);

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
