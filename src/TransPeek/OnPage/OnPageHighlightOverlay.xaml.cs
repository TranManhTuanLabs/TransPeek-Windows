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
    // ShowFrames): the paragraph rect, the window bounds, and the
    // DPI scale for the px → DIPs conversion.
    private Rectangle _paragraphRect;
    private Rectangle _windowBounds;
    private double _scale = 1.0;
    // Dynamic highlight state (bước 2/3): the current sentence's
    // merged strips, the current word's rect, the cluster rect and
    // the vertical-line rect — all in DIPs relative to the window
    // origin. Empty = that layer has no frame (the block fill still
    // shows). The underline is derived from the strips + word rect
    // at draw time (one 1.5pt bar under each).
    private List<(double Left, double Top, double Right, double Bottom)> _sentenceStrips = [];
    private (double Left, double Top, double Right, double Bottom)? _wordRectDips;
    private (double Left, double Top, double Right, double Bottom)? _clusterRectDips;
    private (double Left, double Top, double Right, double Bottom)? _lineRectDips;
    // The blur region's rects (bước 5): the shown fills' rects, not
    // the sentence strips — the two differ when a fill is off.
    private List<(double Left, double Top, double Right, double Bottom)> _blurRects = [];

    // The DPI scale of this window (physical px per DIP) — the
    // session needs it to size the vertical bar in points (step 3).
    public double DpiScale => _scale;

    // The underline's height in DIPs: 1.5pt, at 96 DPI (thinned from
    // 2.5pt — Manh 2026-12-11: the on-page underline read too thick).
    private const double UnderlineHeightDips = 1.5 * 4.0 / 3.0;

    // The fill layers' fixed opacity: 0.30 (spec §2). The line +
    // underline are solid (0xFF, passed directly).
    private const byte FillAlpha = 0x4D;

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
        _windowBounds = windowBounds;
        _scale = scale;
        _sentenceStrips = [];
        _blurRects = [];
        _wordRectDips = null;
        _clusterRectDips = null;
        _lineRectDips = lineRect.IsEmpty ? null : ToDips(lineRect, windowBounds, scale);
        DrawAll();
        WindowHelpers.ShowWithoutActivation(this);
        return strips.Count;
    }

    // Move the highlight to the current sentence + word + cluster
    // (bước 2/3, driven by the session's WPM timer): the frame
    // arrives in physical pixels and is converted to DIPs here. The
    // blur region covers only the fills that are actually shown
    // (bước 5: the glass stays under the highlight, never under a
    // hidden layer — and never under the block fill or the line,
    // step 1: blurring under those would veil the whole paragraph
    // again). An empty list means no blur anywhere. Re-applied only
    // when the blur rects actually changed — the word moves every
    // tick and re-applying the blur each time would be a wasted DWM
    // call per word. An empty sentence list clears the sentence/word
    // fill (the sentence has no probe frames — e.g. past the 60-word
    // probe cap); the block fill + line still show.
    public void UpdateHighlight(HighlightFrame frame)
    {
        var dips = new List<(double Left, double Top, double Right, double Bottom)>();
        foreach (var rect in frame.SentenceWordRects)
        {
            if (rect.IsEmpty)
                continue;
            dips.Add(ToDips(rect, _windowBounds, _scale));
        }
        _sentenceStrips = MergeLineStrips(dips);
        _wordRectDips = frame.WordRect.IsEmpty ? null : ToDips(frame.WordRect, _windowBounds, _scale);
        _clusterRectDips = frame.ClusterRect.IsEmpty ? null : ToDips(frame.ClusterRect, _windowBounds, _scale);
        _lineRectDips = frame.LineRect.IsEmpty ? null : ToDips(frame.LineRect, _windowBounds, _scale);
        var blurRects = new List<(double Left, double Top, double Right, double Bottom)>();
        if (OnPageHighlightStyle.SentenceShown)
            blurRects.AddRange(_sentenceStrips);
        if (OnPageHighlightStyle.WordShown && _wordRectDips.HasValue)
            blurRects.Add(_wordRectDips.Value);
        if (OnPageHighlightStyle.ParagraphShown && _clusterRectDips.HasValue)
            blurRects.Add(_clusterRectDips.Value);
        var blurChanged = !blurRects.SequenceEqual(_blurRects);
        if (blurChanged)
        {
            _blurRects = blurRects;
            var blurRegionOk = TransparentWindow.SetBlurRegion(this, _blurRects, _scale);
            OnPageSpikeLog.AppendLine($"[Overlay] blur region strips={_blurRects.Count} ok={blurRegionOk}");
        }
        DrawAll();
    }

    // Draw every layer from the stored geometry + the current
    // sentence/word/cluster/line state, in spec order (block ->
    // cluster -> sentence -> word -> vertical line -> underline).
    // Each layer draws only when its Show toggle is on (bước 5) and
    // in its settings color — a change in Settings takes effect on
    // the next redraw, no restart.
    private void DrawAll()
    {
        FrameCanvas.Children.Clear();
        // Step 1 block fill first (bottom layer): the whole paragraph
        // rect, so the paragraph being read reads as one block behind
        // the sentence fill.
        if (OnPageHighlightStyle.BlockShown && !_paragraphRect.IsEmpty)
            AddFill(ToDips(_paragraphRect, _windowBounds, _scale), OnPageHighlightStyle.BlockColor, FillAlpha);
        // Bước 3 cluster fill: the group of sentences around the
        // current one. Only set when the paragraph holds more than one
        // cluster (a single cluster is the whole block, already covered).
        if (OnPageHighlightStyle.ParagraphShown && _clusterRectDips.HasValue)
            AddFill(_clusterRectDips.Value, OnPageHighlightStyle.ParagraphColor, FillAlpha);
        // Bước 2 sentence fill: the current sentence's merged strips.
        if (OnPageHighlightStyle.SentenceShown)
            foreach (var strip in _sentenceStrips)
                AddFill(strip, OnPageHighlightStyle.SentenceColor, FillAlpha);
        // The current word on top of its sentence (spec §2: the word
        // fill is 0.30 like the other fills — the 0x73 alpha from the
        // spike's anchor is gone with the anchor).
        if (OnPageHighlightStyle.WordShown && _wordRectDips.HasValue)
            AddFill(_wordRectDips.Value, OnPageHighlightStyle.WordColor, FillAlpha);
        // The vertical line (step 1, now following the Line-follows
        // unit in step 3): the thin solid bar in the gutter left of
        // the paragraph, spanning the followed unit's height.
        if (OnPageHighlightStyle.LineShown && _lineRectDips.HasValue)
            AddFill(_lineRectDips.Value, OnPageHighlightStyle.LineColor, 0xFF);
        // Bước 3 underline last (top layer): a 1.5pt solid bar under
        // each sentence strip and under the word. It shows even when
        // the fills are off (spec §2) — the strips exist whether or
        // not their fill is drawn.
        if (OnPageHighlightStyle.UnderlineShown)
        {
            foreach (var strip in _sentenceStrips)
                AddFill(UnderlineRect(strip), OnPageHighlightStyle.UnderlineColor, 0xFF);
            if (_wordRectDips.HasValue)
                AddFill(UnderlineRect(_wordRectDips.Value), OnPageHighlightStyle.UnderlineColor, 0xFF);
        }
    }

    // A 1.5pt solid bar directly under a strip/word rect: the
    // underline sits at the rect's bottom edge, just below the text.
    private static (double Left, double Top, double Right, double Bottom) UnderlineRect(
        (double Left, double Top, double Right, double Bottom) rect) => (
        rect.Left, rect.Bottom, rect.Right, rect.Bottom + UnderlineHeightDips);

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

    // One filled rectangle in a settings color + an alpha (bước 5):
    // the color comes from OnPageHighlightStyle, the alpha is the
    // layer's fixed opacity (fills 0.30, line/underline solid).
    private void AddFill((double Left, double Top, double Right, double Bottom) rect, Color color, byte alpha)
        => AddFill(rect, alpha, color.R, color.G, color.B);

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

// The highlight state for one redraw (step 3): the sentence's word
// frames, the word at the timer pointer, the cluster around the
// current sentence, and the vertical bar's rect — all physical px
// (the overlay converts to DIPs). An empty rect means that layer has
// no frame — draw nothing for it.
public sealed record HighlightFrame(
    IReadOnlyList<Rectangle> SentenceWordRects,
    Rectangle WordRect,
    Rectangle ClusterRect,
    Rectangle LineRect);
