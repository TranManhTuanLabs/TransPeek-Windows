// Celebration confetti (feature/celebration-confetti, mac parity:
// ConfettiView.swift): 3 self-drawn styles, random, never repeating
// the last one — Fountain (party-popper burst from below, 3 fountains
// across the bottom), FallingPetals (paper and ribbons drifting down),
// FloatingEmbers (slow dreamy rise). Shapes follow mac: circles, gold
// stars, fluttering ribbons, rounded paper, dots. Redesign 2026-12-09
// (Manh test #308: all rectangles looked childish; the fall hitched
// mid-frame; one burst was a narrow phone-like column; peaks only
// reached mid-screen): the old port dropped mac's stars and ribbons,
// its fall had a mid waypoint, its shoot-up spawned in the center
// column only and peaked at 25–65% height — mac peaks at 70–100%.
// Each particle is ONE ShapeVisual, a direct child of the top
// container — the flat structure of #308, which rendered. The #312
// nesting (outer ContainerVisual with no Size + inner ShapeVisual)
// showed nothing at all: the log proved Show() ran, attached, and
// the batch lived its full duration with no error, so the nested
// tree never drew. Flattening removes the nesting entirely: flight
// + sway ride one Offset animation (the sway is the lateral offset
// at the sampled keyframes), spin and fade ride the visual itself,
// exactly like #308's SpriteVisual.
// Diagnostic (Manh test #321: still nothing after flattening):
// this build draws HALF the burst as plain #308-style rectangles
// (SpriteVisual + solid ColorBrush, proven to render) and half as
// the current ShapeVisual shapes — same rolls, same flight, same
// fade and tumble, so only the visual type differs. The log line
// "diag rects=N shapes=N" records the split for the next test.
// No Lottie (Manh 2026-12-03): particles are Composition ShapeVisuals
// (API names verified on Microsoft Learn before writing), animated by
// the compositor at 60 FPS independent of the UI thread. The layer
// never takes input (the host is IsHitTestVisible=false) and never
// steals focus (it lives inside the existing window, no new window).

using System.Diagnostics;
using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;

namespace TransPeek.Celebration;

/// <summary>The three confetti styles (mac ConfettiView.swift).</summary>
public enum CelebrationStyle
{
    Fountain,
    FallingPetals,
    FloatingEmbers,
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

    // Gold for the stars (mac ConfettiView.swift: 0.95, 0.72, 0.08).
    private static readonly (byte R, byte G, byte B) Gold = (0xF2, 0xB8, 0x14);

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
        // Diagnostic (#312 shows no confetti at all — see
        // CelebrationLog): record the call before anything can fail.
        CelebrationLog.Line($"show style={style} host={width:F0}x{height:F0}");
        if (width < 10 || height < 10)
        {
            CelebrationLog.Line("show skipped: host too small");
            return; // Nothing to draw on yet (host not laid out).
        }
        _lastStyle = style;

        try
        {
            var compositor = ElementCompositionPreview.GetElementVisual(host).Compositor;
            var container = compositor.CreateContainerVisual();
            container.Size = new Vector2((float)width, (float)height);

            // One scoped batch: its Completed fires when the longest
            // particle animation ends, so cleanup needs no timer.
            var batch = compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
            var random = Random.Shared;
            var palette = style == CelebrationStyle.Fountain ? NewPalette : ClassicPalette;
            // Diagnostic: alternate rectangles and shapes, and count
            // each half, so the next test's log tells which type drew.
            var rects = 0;
            var shapes = 0;
            for (var i = 0; i < ParticleCount; i++)
            {
                var rect = i % 2 == 0;
                if (rect)
                    rects++;
                else
                    shapes++;
                container.Children.InsertAtTop(CreateParticle(compositor, random, style, palette, width, height, rect));
            }
            CelebrationLog.Line($"diag rects={rects} shapes={shapes}");
            ElementCompositionPreview.SetElementChildVisual(host, container);
            CelebrationLog.Line("show attached");
            batch.End();

            // Detach when the burst ends — or earlier if the host goes
            // away (window closed mid-burst). The elapsed time tells
            // whether the batch ended at once (nothing could show) or
            // lived the full burst.
            var shownAt = Stopwatch.StartNew();
            RoutedEventHandler? unloaded = null;
            void Detach(string reason)
            {
                ElementCompositionPreview.SetElementChildVisual(host, null);
                CelebrationLog.Line($"detached after {shownAt.ElapsedMilliseconds}ms via {reason}");
                if (unloaded is not null)
                    host.Unloaded -= unloaded;
            }
            unloaded = (_, _) => Detach("unloaded");
            host.Unloaded += unloaded;
            batch.Completed += (_, _) => Detach("batch");
        }
        catch (Exception ex)
        {
            // Celebration must never break a finished read: log the
            // failure and let the caller carry on (auto-exit / countdown).
            CelebrationLog.Line($"show exception: {ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>Pick a style at random, never the one just shown.</summary>
    internal static CelebrationStyle PickStyle(Random random, CelebrationStyle? last)
    {
        var styles = new[]
        {
            CelebrationStyle.Fountain,
            CelebrationStyle.FallingPetals,
            CelebrationStyle.FloatingEmbers,
        };
        CelebrationStyle pick;
        do
        {
            pick = styles[random.Next(styles.Length)];
        }
        while (last.HasValue && pick == last.Value);
        return pick;
    }

    // Particle kinds — mac has circle/rectangle/star/ribbon; Windows
    // adds a tiny dot for the ember style.
    private enum ParticleKind { Circle, Paper, Star, Ribbon, Dot }

    // One particle: a ShapeVisual shape — or, diagnostic, a plain
    // SpriteVisual rectangle. It rides the flight path (with the
    // sway baked in as the lateral offset at the sampled keyframes)
    // and fades, and tumbles in place, so the motion stays floaty
    // without a second visual.
    private static Visual CreateParticle(
        Compositor compositor, Random random, CelebrationStyle style,
        (byte R, byte G, byte B)[] palette, double width, double height, bool rect)
    {
        var (kind, color, size, duration, delay, sway, spin) = RollParticle(random, style, palette);
        // Diagnostic: rects are #308-style SpriteVisuals, shapes are
        // the current ShapeVisuals — same roll, same animations.
        Visual visual = rect
            ? CreateRect(compositor, random, color, size)
            : CreateShape(compositor, random, kind, color, size);

        var (start, keys) = style switch
        {
            CelebrationStyle.Fountain => FountainPath(compositor, random, width, height),
            CelebrationStyle.FallingPetals => FallPath(compositor, random, width, height),
            _ => EmberPath(compositor, random, width, height),
        };
        var flight = FlightWithSway(compositor, keys, sway);
        flight.Duration = duration;
        flight.DelayTime = delay;
        visual.Offset = start;
        visual.StartAnimation("Offset", flight);

        // Hold full opacity, then fade out at the end.
        var fade = compositor.CreateScalarKeyFrameAnimation();
        fade.Duration = duration;
        fade.DelayTime = delay;
        fade.InsertKeyFrame(0f, 1f);
        fade.InsertKeyFrame(0.75f, 1f);
        fade.InsertKeyFrame(1f, 0f);
        visual.StartAnimation("Opacity", fade);

        // Tumble in place (dots are round, nothing to tumble).
        if (spin != 0f)
        {
            var startAngle = (float)(random.NextDouble() * 2 * Math.PI);
            var spinAnimation = compositor.CreateScalarKeyFrameAnimation();
            spinAnimation.Duration = duration;
            spinAnimation.DelayTime = delay;
            spinAnimation.InsertKeyFrame(0f, startAngle);
            spinAnimation.InsertKeyFrame(1f, startAngle + spin);
            visual.RotationAngle = startAngle;
            visual.StartAnimation("RotationAngle", spinAnimation);
        }

        return visual;
    }

    // Roll one particle's traits (mac ConfettiView.swift): shape mix,
    // size, flight time, stagger delay, sway, tumble.
    private static (ParticleKind Kind, (byte R, byte G, byte B) Color, float Size,
        TimeSpan Duration, TimeSpan Delay, float Sway, float Spin)
        RollParticle(Random random, CelebrationStyle style, (byte R, byte G, byte B)[] palette)
    {
        var roll = random.NextDouble();
        var kind = style switch
        {
            CelebrationStyle.Fountain => roll < 0.20 ? ParticleKind.Star
                : roll < 0.40 ? ParticleKind.Ribbon
                : random.Next(2) == 0 ? ParticleKind.Circle : ParticleKind.Paper,
            CelebrationStyle.FallingPetals => roll < 0.10 ? ParticleKind.Star
                : roll < 0.35 ? ParticleKind.Ribbon
                : roll < 0.60 ? ParticleKind.Circle
                : roll < 0.75 ? ParticleKind.Dot : ParticleKind.Paper,
            _ => roll < 0.15 ? ParticleKind.Star
                : roll < 0.25 ? ParticleKind.Ribbon
                : roll < 0.55 ? ParticleKind.Dot
                : roll < 0.85 ? ParticleKind.Circle : ParticleKind.Paper,
        };
        var color = kind == ParticleKind.Star ? Gold : palette[random.Next(palette.Length)];
        var size = kind switch
        {
            ParticleKind.Star => (float)(10 + random.NextDouble() * 6),
            ParticleKind.Ribbon => (float)(28 + random.NextDouble() * 14),
            ParticleKind.Dot => (float)(3 + random.NextDouble() * 2),
            _ => (float)(6 + random.NextDouble() * 6),
        };

        double durationSeconds;
        double delaySeconds;
        switch (style)
        {
            case CelebrationStyle.Fountain:
                durationSeconds = kind == ParticleKind.Ribbon
                    ? 1.5 + random.NextDouble()
                    : 1.2 + random.NextDouble() * 0.8;
                delaySeconds = random.NextDouble() * 0.5;
                break;
            case CelebrationStyle.FallingPetals:
                durationSeconds = 2.5 + random.NextDouble() * 1.5;
                delaySeconds = random.NextDouble() * 0.6;
                break;
            default:
                durationSeconds = 4.0 + random.NextDouble();
                delaySeconds = random.NextDouble() * 0.8;
                break;
        }

        var sway = kind == ParticleKind.Ribbon
            ? (float)(20 + random.NextDouble() * 25)
            : style == CelebrationStyle.FloatingEmbers
                ? (float)(8 + random.NextDouble() * 12)
                : (float)(10 + random.NextDouble() * 20);
        if (random.Next(2) == 0)
            sway = -sway;
        var spin = kind switch
        {
            ParticleKind.Ribbon => (float)((random.NextDouble() * 180 - 90) * Math.PI / 180),
            ParticleKind.Dot => 0f,
            _ => (float)((random.NextDouble() < 0.5 ? -1 : 1) * (360 + random.NextDouble() * 360) * Math.PI / 180),
        };
        return (kind, color, size,
            TimeSpan.FromSeconds(durationSeconds), TimeSpan.FromSeconds(delaySeconds),
            sway, spin);
    }

    // Plain #308-style rectangle: SpriteVisual + solid ColorBrush.
    // Same proportions as the paper piece, so the two halves of
    // the burst differ only in visual type, not in size.
    private static SpriteVisual CreateRect(
        Compositor compositor, Random random,
        (byte R, byte G, byte B) color, float size)
    {
        var brush = compositor.CreateColorBrush(Windows.UI.Color.FromArgb(255, color.R, color.G, color.B));
        var visual = compositor.CreateSpriteVisual();
        var w = size;
        var h = size * (0.7f + (float)random.NextDouble() * 0.3f);
        visual.Size = new Vector2(w, h);
        visual.Brush = brush;
        visual.CenterPoint = new Vector3(w / 2, h / 2, 0);
        visual.RotationAxis = new Vector3(0, 0, 1);
        return visual;
    }

    // One shape visual, drawn around its own center so the tumble
    // spins it in place.
    private static ShapeVisual CreateShape(
        Compositor compositor, Random random, ParticleKind kind,
        (byte R, byte G, byte B) color, float size)
    {
        var brush = compositor.CreateColorBrush(Windows.UI.Color.FromArgb(255, color.R, color.G, color.B));
        var visual = compositor.CreateShapeVisual();
        switch (kind)
        {
            case ParticleKind.Circle:
            case ParticleKind.Dot:
                // Round piece (mac circle). Size first: a ShapeVisual
                // clips its shapes to its Size, so the Size must be
                // set before the shapes are appended.
                var radius = size / 2;
                visual.Size = new Vector2(size, size);
                var ellipse = compositor.CreateEllipseGeometry();
                ellipse.Center = new Vector2(radius, radius);
                ellipse.Radius = new Vector2(radius, radius);
                visual.Shapes.Append(FilledShape(compositor, ellipse, brush));
                break;
            case ParticleKind.Star:
                // Gold 4-point sparkle: two crossed rounded bars. Mac's
                // star is a 5-point path — no path geometry without
                // Win2D, so a tumbling cross reads as a sparkle here.
                var t = size * 0.3f;
                visual.Size = new Vector2(size, size);
                var barV = compositor.CreateRoundedRectangleGeometry();
                barV.Offset = new Vector2((size - t) / 2, 0);
                barV.Size = new Vector2(t, size);
                barV.CornerRadius = new Vector2(t / 2, t / 2);
                visual.Shapes.Append(FilledShape(compositor, barV, brush));
                var barH = compositor.CreateRoundedRectangleGeometry();
                barH.Offset = new Vector2(0, (size - t) / 2);
                barH.Size = new Vector2(size, t);
                barH.CornerRadius = new Vector2(t / 2, t / 2);
                visual.Shapes.Append(FilledShape(compositor, barH, brush));
                break;
            case ParticleKind.Ribbon:
                // Long fluttering streamer (mac ribbon is a stroked wave
                // — no path geometry without Win2D, so a thin capsule
                // that sways wide and tumbles slowly).
                var w = 3.5f;
                visual.Size = new Vector2(size, size);
                var strip = compositor.CreateRoundedRectangleGeometry();
                strip.Offset = new Vector2((size - w) / 2, 0);
                strip.Size = new Vector2(w, size);
                strip.CornerRadius = new Vector2(w / 2, w / 2);
                visual.Shapes.Append(FilledShape(compositor, strip, brush));
                break;
            default:
                // Rounded paper (mac rectangle, corners softened).
                var pw = size;
                var ph = size * (0.7f + (float)random.NextDouble() * 0.3f);
                visual.Size = new Vector2(pw, ph);
                var paper = compositor.CreateRoundedRectangleGeometry();
                paper.Offset = new Vector2(0, 0);
                paper.Size = new Vector2(pw, ph);
                var r = Math.Min(pw, ph) * 0.4f;
                paper.CornerRadius = new Vector2(r, r);
                visual.Shapes.Append(FilledShape(compositor, paper, brush));
                break;
        }
        visual.CenterPoint = new Vector3(visual.Size.X / 2, visual.Size.Y / 2, 0);
        visual.RotationAxis = new Vector3(0, 0, 1);
        return visual;
    }

    // Sprite shape filled with one color.
    private static CompositionSpriteShape FilledShape(
        Compositor compositor, CompositionGeometry geometry, CompositionColorBrush brush)
    {
        var shape = compositor.CreateSpriteShape(geometry);
        shape.FillBrush = brush;
        return shape;
    }

    // Flight + sway in one Offset animation: the sway is the lateral
    // offset at each sampled keyframe — sway * sin(pi * t), zero at
    // both ends, widest mid-flight (mac sway is a sine on x). Sample
    // times are the path's own keyframe times plus quarter points, so
    // the apex timing survives and the sine reads smooth. The easing
    // of a path keyframe is kept on its own sample.
    private static Vector3KeyFrameAnimation FlightWithSway(
        Compositor compositor,
        (float Time, Vector3 Position, CompositionEasingFunction? Ease)[] keys, float sway)
    {
        var animation = compositor.CreateVector3KeyFrameAnimation();
        var times = new List<float> { 0f, 0.25f, 0.5f, 0.75f, 1f };
        foreach (var (time, _, _) in keys)
        {
            if (!times.Contains(time))
                times.Add(time);
        }
        times.Sort();
        foreach (var t in times)
        {
            var position = PositionAt(keys, t);
            position.X += sway * MathF.Sin(MathF.PI * t);
            var ease = Array.Find(keys, k => k.Time == t).Ease;
            if (ease is null)
                animation.InsertKeyFrame(t, position);
            else
                animation.InsertKeyFrame(t, position, ease);
        }
        return animation;
    }

    // Linear interpolation between the path's keyframes at time t.
    private static Vector3 PositionAt(
        (float Time, Vector3 Position, CompositionEasingFunction? Ease)[] keys, float t)
    {
        for (var i = 0; i < keys.Length - 1; i++)
        {
            var (t0, p0, _) = keys[i];
            var (t1, p1, _) = keys[i + 1];
            if (t <= t1)
            {
                var f = t1 > t0 ? (t - t0) / (t1 - t0) : 0f;
                return Vector3.Lerp(p0, p1, f);
            }
        }
        return keys[^1].Position;
    }

    // Fountain burst (mac shootUp): 3 fountains across the bottom, wide
    // spread, arc up near the top (mac peak 0.7–1.0), then fall below.
    // Flight keys: (time, position, easing into that keyframe).
    private static (Vector3 Start, (float Time, Vector3 Position, CompositionEasingFunction? Ease)[] Keys) FountainPath(
        Compositor compositor, Random random, double width, double height)
    {
        var fountains = new[] { 1.0 / 6, 0.5, 5.0 / 6 };
        var fx = (float)(width * fountains[random.Next(fountains.Length)]
            + (random.NextDouble() - 0.5) * width * 0.16);
        var drift = (float)((random.NextDouble() - 0.5) * width * 0.5);
        var peak = (float)(height * (0.7 + random.NextDouble() * 0.3));
        var start = new Vector3(fx, (float)height + 20, 0);
        var apex = new Vector3(fx + drift * 0.4f, (float)height - peak, 0);
        var end = new Vector3(fx + drift, (float)height + 30, 0);
        return (start, [(0f, start, null), (0.45f, apex, EaseOut(compositor)), (1f, end, EaseIn(compositor))]);
    }

    // Petals falling straight from above (mac classicFall): no mid
    // waypoint, accelerating fall (gravity) — the old mid keyframe is
    // what read as a hitch halfway down.
    private static (Vector3 Start, (float Time, Vector3 Position, CompositionEasingFunction? Ease)[] Keys) FallPath(
        Compositor compositor, Random random, double width, double height)
    {
        var x0 = (float)(random.NextDouble() * width);
        var drift = (float)((random.NextDouble() - 0.5) * 60);
        var start = new Vector3(x0, -24, 0);
        var end = new Vector3(x0 + drift, (float)height + 24, 0);
        return (start, [(0f, start, null), (1f, end, EaseIn(compositor))]);
    }

    // Embers floating up (new dreamy rise): slow, decelerating, full
    // width, fades at the top instead of falling back.
    private static (Vector3 Start, (float Time, Vector3 Position, CompositionEasingFunction? Ease)[] Keys) EmberPath(
        Compositor compositor, Random random, double width, double height)
    {
        var x0 = (float)(random.NextDouble() * width);
        var drift = (float)((random.NextDouble() - 0.5) * 120);
        var start = new Vector3(x0, (float)height + 20, 0);
        var end = new Vector3(x0 + drift, -30, 0);
        return (start, [(0f, start, null), (1f, end, EaseOut(compositor))]);
    }

    // Standard cubic easings (decelerate up, accelerate down).
    private static CompositionEasingFunction EaseOut(Compositor compositor)
        => compositor.CreateCubicBezierEasingFunction(new Vector2(0.215f, 0.61f), new Vector2(0.355f, 1f));

    private static CompositionEasingFunction EaseIn(Compositor compositor)
        => compositor.CreateCubicBezierEasingFunction(new Vector2(0.55f, 0.055f), new Vector2(0.675f, 0.19f));
}
