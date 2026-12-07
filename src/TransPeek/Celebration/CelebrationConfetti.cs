// Celebration confetti (feature/celebration-confetti, mac parity:
// ConfettiView.swift): 3 self-drawn styles, random, never repeating
// the last one — shootUp (party-popper burst from below), classicFall
// (paper falling straight from above), classicShootUp (the old
// upward burst). The new style has no earth-yellow / yellow; the two
// classics keep the original palette with them. No Lottie (Manh
// 2026-12-03): particles are Composition SpriteVisuals, animated by
// the compositor at 60 FPS independent of the UI thread (Microsoft
// Learn: "Composition animations for WinUI"). The layer never takes
// input (the host is IsHitTestVisible=false) and never steals focus
// (it lives inside the existing window, no new window).

using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;

namespace TransPeek.Celebration;

/// <summary>The three confetti styles (mac ConfettiView.swift).</summary>
public enum CelebrationStyle
{
    ShootUp,
    ClassicFall,
    ClassicShootUp,
}

public static class CelebrationConfetti
{
    // ~90 particles per burst (mac).
    private const int ParticleCount = 90;

    // Classic palette: the original mac colors, with earth-yellow +
    // yellow. The new style uses NewPalette (no yellow at all).
    private static readonly (byte R, byte G, byte B)[] ClassicPalette =
    [
        (0xE5, 0x39, 0x35), // red
        (0xF6, 0x86, 0x1F), // orange (the app's pivot orange)
        (0xFF, 0xC1, 0x07), // gold / yellow
        (0xD9, 0xA4, 0x41), // earth yellow
        (0x43, 0xA0, 0x47), // green
        (0x1E, 0x88, 0xE5), // blue
        (0xEC, 0x40, 0x7A), // pink
        (0x8E, 0x24, 0xAA), // purple
    ];

    private static readonly (byte R, byte G, byte B)[] NewPalette =
    [
        (0xE5, 0x39, 0x35), // red
        (0xF6, 0x86, 0x1F), // orange
        (0xEC, 0x40, 0x7A), // pink
        (0x43, 0xA0, 0x47), // green
        (0x1E, 0x88, 0xE5), // blue
        (0x8E, 0x24, 0xAA), // purple
        (0x00, 0x89, 0x7B), // teal
    ];

    // Last style shown — the next pick never repeats it (mac).
    private static CelebrationStyle? _lastStyle;

    /// <summary>Show a burst over the host element, random style
    /// (never the last one). Fire-and-forget: the layer detaches
    /// itself when the burst ends.</summary>
    public static void Show(FrameworkElement host)
        => Show(host, PickStyle(Random.Shared, _lastStyle));

    /// <summary>Show a burst of the given style over the host.</summary>
    public static void Show(FrameworkElement host, CelebrationStyle style)
    {
        var width = host.ActualWidth;
        var height = host.ActualHeight;
        if (width < 10 || height < 10)
            return; // Nothing to draw on yet (host not laid out).
        _lastStyle = style;

        var compositor = ElementCompositionPreview.GetElementVisual(host).Compositor;
        var container = compositor.CreateContainerVisual();
        container.Size = new Vector2((float)width, (float)height);

        // One scoped batch: its Completed fires when the longest
        // particle animation ends, so cleanup needs no timer.
        var batch = compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
        var random = Random.Shared;
        var palette = style == CelebrationStyle.ShootUp ? NewPalette : ClassicPalette;
        for (var i = 0; i < ParticleCount; i++)
            container.Children.InsertAtTop(CreateParticle(compositor, random, style, palette, width, height));
        ElementCompositionPreview.SetElementChildVisual(host, container);
        batch.End();

        // Detach when the burst ends — or earlier if the host goes
        // away (window closed mid-burst).
        RoutedEventHandler? unloaded = null;
        void Detach()
        {
            ElementCompositionPreview.SetElementChildVisual(host, null);
            if (unloaded is not null)
                host.Unloaded -= unloaded;
        }
        unloaded = (_, _) => Detach();
        host.Unloaded += unloaded;
        batch.Completed += (_, _) => Detach();
    }

    /// <summary>Pick a style at random, never the one just shown.</summary>
    internal static CelebrationStyle PickStyle(Random random, CelebrationStyle? last)
    {
        var styles = new[]
        {
            CelebrationStyle.ShootUp,
            CelebrationStyle.ClassicFall,
            CelebrationStyle.ClassicShootUp,
        };
        CelebrationStyle pick;
        do
        {
            pick = styles[random.Next(styles.Length)];
        }
        while (last.HasValue && pick == last.Value);
        return pick;
    }

    // One particle: a small colored rectangle whose Offset (path),
    // RotationAngle (spin) and Opacity (fade out at the end) are
    // keyframed by the compositor — the UI thread does nothing
    // while the burst plays.
    private static SpriteVisual CreateParticle(
        Compositor compositor, Random random, CelebrationStyle style,
        (byte R, byte G, byte B)[] palette, double width, double height)
    {
        var color = palette[random.Next(palette.Length)];
        var visual = compositor.CreateSpriteVisual();
        visual.Brush = compositor.CreateColorBrush(Windows.UI.Color.FromArgb(255, color.R, color.G, color.B));
        var w = (float)(5 + random.NextDouble() * 4);
        var h = (float)(8 + random.NextDouble() * 6);
        visual.Size = new Vector2(w, h);
        visual.CenterPoint = new Vector3(w / 2, h / 2, 0);
        visual.RotationAxis = new Vector3(0, 0, 1);

        var (keyframes, offsetAnimation, duration) = style switch
        {
            CelebrationStyle.ShootUp => ShootUpPath(compositor, random, width, height),
            CelebrationStyle.ClassicFall => FallPath(compositor, random, width, height),
            _ => ClassicShootUpPath(compositor, random, width, height),
        };
        visual.Offset = keyframes[0];
        visual.StartAnimation("Offset", offsetAnimation);

        // Spin while flying (radians), then fade out at the end.
        var spin = compositor.CreateScalarKeyFrameAnimation();
        spin.Duration = duration;
        spin.InsertKeyFrame(0f, 0f);
        spin.InsertKeyFrame(1f, (float)((random.NextDouble() < 0.5 ? -1 : 1) * (4 + random.NextDouble() * 4) * Math.PI));
        visual.StartAnimation("RotationAngle", spin);

        var fade = compositor.CreateScalarKeyFrameAnimation();
        fade.Duration = duration;
        fade.InsertKeyFrame(0f, 1f);
        fade.InsertKeyFrame(0.8f, 1f);
        fade.InsertKeyFrame(1f, 0f);
        visual.StartAnimation("Opacity", fade);
        return visual;
    }

    // Burst from below (mac shootUp): up fast, arc, fall below the
    // window. Flies 1.2–2.0s, done in 3.5s.
    private static (Vector3[] Keyframes, Vector3KeyFrameAnimation Animation, TimeSpan Duration) ShootUpPath(
        Compositor compositor, Random random, double width, double height)
    {
        var x0 = (float)(random.NextDouble() * width);
        var peak = (float)(height * (0.25 + random.NextDouble() * 0.4));
        var drift = (float)((random.NextDouble() - 0.5) * width * 0.6);
        var duration = TimeSpan.FromSeconds(2.8 + random.NextDouble() * 0.7);
        var animation = compositor.CreateVector3KeyFrameAnimation();
        animation.Duration = duration;
        var start = new Vector3(x0, (float)height, 0);
        var apex = new Vector3(x0 + drift / 2, (float)height - peak, 0);
        var end = new Vector3(x0 + drift, (float)height + 30, 0);
        animation.InsertKeyFrame(0f, start);
        animation.InsertKeyFrame(0.45f, apex, EaseOut(compositor));
        animation.InsertKeyFrame(1f, end, EaseIn(compositor));
        return ([start, apex, end], animation, duration);
    }

    // Paper falling straight from above (mac classicFall): slight
    // sway, 2.5–4.0s, done in 5s.
    private static (Vector3[] Keyframes, Vector3KeyFrameAnimation Animation, TimeSpan Duration) FallPath(
        Compositor compositor, Random random, double width, double height)
    {
        var x0 = (float)(random.NextDouble() * width);
        var sway = (float)((random.NextDouble() - 0.5) * 48);
        var duration = TimeSpan.FromSeconds(2.5 + random.NextDouble() * 1.5);
        var animation = compositor.CreateVector3KeyFrameAnimation();
        animation.Duration = duration;
        var start = new Vector3(x0, -24, 0);
        var mid = new Vector3(x0 + sway, (float)height / 2, 0);
        var end = new Vector3(x0 + sway / 2, (float)height + 24, 0);
        animation.InsertKeyFrame(0f, start);
        animation.InsertKeyFrame(0.5f, mid);
        animation.InsertKeyFrame(1f, end);
        return ([start, mid, end], animation, duration);
    }

    // The old upward burst (mac classicShootUp): narrower and faster
    // than shootUp, straight from the bottom center.
    private static (Vector3[] Keyframes, Vector3KeyFrameAnimation Animation, TimeSpan Duration) ClassicShootUpPath(
        Compositor compositor, Random random, double width, double height)
    {
        var x0 = (float)(width / 2 + (random.NextDouble() - 0.5) * width * 0.3);
        var peak = (float)(height * (0.5 + random.NextDouble() * 0.35));
        var drift = (float)((random.NextDouble() - 0.5) * width * 0.1);
        var duration = TimeSpan.FromSeconds(2.2 + random.NextDouble() * 0.8);
        var animation = compositor.CreateVector3KeyFrameAnimation();
        animation.Duration = duration;
        var start = new Vector3(x0, (float)height, 0);
        var apex = new Vector3(x0 + drift / 2, (float)height - peak, 0);
        var end = new Vector3(x0 + drift, (float)height + 30, 0);
        animation.InsertKeyFrame(0f, start);
        animation.InsertKeyFrame(0.45f, apex, EaseOut(compositor));
        animation.InsertKeyFrame(1f, end, EaseIn(compositor));
        return ([start, apex, end], animation, duration);
    }

    // Standard cubic easings (decelerate up, accelerate down).
    private static CompositionEasingFunction EaseOut(Compositor compositor)
        => compositor.CreateCubicBezierEasingFunction(new Vector2(0.215f, 0.61f), new Vector2(0.355f, 1f));

    private static CompositionEasingFunction EaseIn(Compositor compositor)
        => compositor.CreateCubicBezierEasingFunction(new Vector2(0.55f, 0.055f), new Vector2(0.675f, 0.19f));
}
