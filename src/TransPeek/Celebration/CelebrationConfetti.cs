// Celebration confetti (feature/celebration-confetti, mac parity:
// ConfettiView.swift): 3 self-drawn styles, random, never repeating
// the last one — Fountain (party-popper burst from below, 3 fountains
// across the bottom), FallingPetals (paper and ribbons drifting down),
// FloatingEmbers (slow dreamy rise). Shapes: circles, gold diamonds,
// twisting ribbons, rounded paper, dots. Materials (2026-12-11, Manh:
// native brushes only, no new package): matte solid, foil linear
// gradient, glossy radial bead, glow radial dot — only the brush
// changes, same visual, same clip, same motion.
// (2026-12-11, Manh's call): its FontIcon was hung on the host at
// runtime, the prime crash suspect — #332 crashed twice with the same
// signature (0xc000027b, offset 0x3a7515), both times while a Fountain
// burst (where the glyph spun full turns) was live. The gold diamond
// already replaces the star well enough (Manh offered quadrilateral /
// play button, one is enough). Every remaining shape is a plain
// Composition SpriteVisual, proven safe by #308/#325. Redesign
// 2026-12-11 (Manh test #325: all kinds showed, but only Fountain
// read well; the other two crawled/hopped; ribbons and the star's
// bars read as straight sticks): ribbons now twist around their long
// axis (Y rotation, 2–3 turns) instead of tumbling in-plane; the star
// cross is gone — replaced by a gold diamond (square at 45°); petals
// and embers rock gently instead of spinning like propellers; the
// flight position is a pure function of time (the easing is applied
// to time once, then positions are sampled — before, the easing was
// attached to every sampled keyframe, so each quarter re-ran the
// whole ease curve and the velocity pulsed — that is what read as a
// hop/crawl). Each particle is ONE SpriteVisual, a direct child of
// the top container — the flat structure of #308, which rendered. Verdict from the #322 diagnostic (Manh test: only
// the rectangles showed): ShapeVisual itself never draws in this host
// — it attaches and runs its full duration but paints nothing — so
// ShapeVisual is gone entirely. SpriteVisual pieces are cut to shape
// by a CompositionGeometricClip (Compositor.CreateGeometricClip
// (CompositionGeometry), Visual.Clip — Microsoft Learn): circle/dot
// = ellipse, paper/diamond = rounded rectangle. Flight + sway ride
// one Offset animation (the sway is the lateral offset at the sampled
// keyframes), spin/rock and fade ride the visual itself, exactly like
// #308's SpriteVisual. The log line "diag clipped=90 circle=..
// paper=.. diamond=.. ribbon=.. dot=.." records the shape mix for
// the next test.
// No Lottie (Manh 2026-12-03): particles are Composition
// SpriteVisuals (API names verified on Microsoft Learn before
// writing), animated by the compositor at 60 FPS independent of the
// UI thread. The layer
// never takes input (the host is IsHitTestVisible=false) and never
// steals focus (it lives inside the existing window, no new window).

using System.Diagnostics;
using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;

// One flight key: time, position, and the cubic-bezier easing into
// that keyframe as control points (evaluated in PositionAtEased —
// a CompositionEasingFunction cannot be evaluated in code). The
// types are fully qualified: a using alias is resolved as if the
// file had no using directives (C# spec), so Vector2/Vector3 here
// would not resolve through using System.Numerics.
using FlightKey = (float Time, System.Numerics.Vector3 Position, (System.Numerics.Vector2 C1, System.Numerics.Vector2 C2)? Ease);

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

    // Gold for the diamonds (mac ConfettiView.swift: 0.95, 0.72, 0.08).
    private static readonly (byte R, byte G, byte B) Gold = (0xF2, 0xB8, 0x14);

    // Last style shown — the next pick never repeats it (mac).
    private static CelebrationStyle? _lastStyle;

    // One live burst per host: a new Show detaches the previous
    // burst on the same host first — otherwise the old burst's
    // Detach (batch.Completed) can fire mid-Show and clear the new
    // burst's container, and two bursts can live on top of each
    // other (crash #332 01:14: Petals still live when Fountain
    // attached). UI thread only (Show runs there; Detach is
    // marshalled there), so no lock.
    private static readonly Dictionary<FrameworkElement, Action> _activeBursts = new();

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
            // A previous burst on this host may still be live (its
            // batch has not completed yet): detach it now, synchronously,
            // so its Detach cannot fire mid-Show and kill this burst.
            if (_activeBursts.TryGetValue(host, out var detachOld))
                detachOld();

            var compositor = ElementCompositionPreview.GetElementVisual(host).Compositor;
            var container = compositor.CreateContainerVisual();
            container.Size = new Vector2((float)width, (float)height);

            // One scoped batch: its Completed fires when the longest
            // particle animation ends, so cleanup needs no timer.
            var batch = compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
            var random = Random.Shared;
            var palette = style == CelebrationStyle.Fountain ? NewPalette : ClassicPalette;
            // Shape mix, so the next test's log tells which kinds
            // were drawn (the #322 diagnostic proved only the
            // visual type matters, so there is no control group now).
            var counts = new int[Enum.GetValues<ParticleKind>().Length];
            var foil = 0;
            var bead = 0;
            var glow = 0;
            var longest = TimeSpan.Zero;
            for (var i = 0; i < ParticleCount; i++)
            {
                var (kind, visuals, end, material) = CreateParticle(compositor, random, style, palette, width, height);
                if (end > longest)
                    longest = end;
                counts[(int)kind]++;
                if (material == ParticleMaterial.Foil)
                    foil++;
                else if (material == ParticleMaterial.Bead)
                    bead++;
                else if (material == ParticleMaterial.Glow)
                    glow++;
                foreach (var visual in visuals)
                    container.Children.InsertAtTop(visual);
            }
            CelebrationLog.Line($"diag clipped={ParticleCount} circle={counts[(int)ParticleKind.Circle]} paper={counts[(int)ParticleKind.Paper]} diamond={counts[(int)ParticleKind.Diamond]} ribbon={counts[(int)ParticleKind.Ribbon]} dot={counts[(int)ParticleKind.Dot]} foil={foil} bead={bead} glow={glow}");
            ElementCompositionPreview.SetElementChildVisual(host, container);
            CelebrationLog.Line("show attached");
            batch.End();

            // Detach when the burst ends — or earlier if the host goes
            // away (window closed mid-burst). The elapsed time tells
            // whether the batch ended at once (nothing could show) or
            // lived the full burst.
            var shownAt = Stopwatch.StartNew();
            var detached = false;
            RoutedEventHandler? unloaded = null;
            // Fallback timer (stuck burst — #332 Embers 01:08:07 never
            // detached): force-detach after the longest particle ends
            // + margin, in case the batch never completes.
            var timeout = new DispatcherTimer();
            Action? detachSelf = null;
            void Detach(string reason)
            {
                // batch.Completed can fire off the UI thread
                // (CompositionScopedBatch is agile / ThreadingModel.Both
                // — Microsoft Learn): Detach touches XAML, so marshal
                // it. A throw here used to crash the app (0xc000027b,
                // #332 01:02 + 01:14, same fault offset 0x3a7515):
                // Detach runs outside Show's try, so it must never throw.
                if (!host.DispatcherQueue.HasThreadAccess)
                {
                    if (host.DispatcherQueue.TryEnqueue(() => Detach(reason)))
                        return;
                    // Queue shutting down: run here, guarded — the
                    // try/catch below logs instead of crashing.
                }
                if (detached)
                    return;
                detached = true;
                try
                {
                    // Only clear the child visual if it is still this
                    // burst's container: a newer burst may have attached
                    // its own container since — an old Detach must not
                    // kill it.
                    if (ElementCompositionPreview.GetElementChildVisual(host) == container)
                        ElementCompositionPreview.SetElementChildVisual(host, null);
                    CelebrationLog.Line($"detached after {shownAt.ElapsedMilliseconds}ms via {reason}");
                }
                catch (Exception ex)
                {
                    CelebrationLog.Line($"detach exception: {ex.GetType().Name}: {ex.Message}");
                }
                finally
                {
                    timeout.Stop();
                    if (unloaded is not null)
                        host.Unloaded -= unloaded;
                    if (detachSelf is not null
                        && _activeBursts.TryGetValue(host, out var current)
                        && current == detachSelf)
                        _activeBursts.Remove(host);
                }
            }
            detachSelf = () => Detach("replaced");
            _activeBursts[host] = detachSelf;
            unloaded = (_, _) => Detach("unloaded");
            host.Unloaded += unloaded;
            batch.Completed += (_, _) => Detach("batch");
            timeout.Tick += (_, _) => Detach("timeout");
            timeout.Interval = longest + TimeSpan.FromSeconds(1);
            timeout.Start();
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
    // adds a tiny dot for the ember style. The star cross is gone
    // (#325: its straight bars read as sticks): a gold diamond takes
    // its place (the play triangle glyph was removed 2026-12-11 —
    // prime crash suspect, see the file header).
    private enum ParticleKind { Circle, Paper, Diamond, Ribbon, Dot }

    // Particle material — only the brush differs (Matte = solid color
    // as before; Foil = linear gradient light→color→dark; Bead =
    // radial gradient bright center→color edge; Glow = radial gradient
    // color→transparent). No new visual, no new XAML child.
    private enum ParticleMaterial { Matte, Foil, Bead, Glow }

    // One particle: one SpriteVisual per piece, each cut to its shape
    // by a clip. It rides the flight path (with the sway baked in as
    // the lateral offset at the sampled keyframes) and fades, and
    // tumbles or rocks in place, so the motion stays floaty without a
    // second visual. Returns the particle's end time (delay + duration)
    // so Show can arm the fallback detach timer.
    // Ribbons twist around their long axis (Y rotation) instead of
    // tumbling in-plane — a capsule tumbling in-plane reads as a
    // straight stick.
    private static (ParticleKind Kind, IReadOnlyList<Visual> Visuals, TimeSpan End, ParticleMaterial Material) CreateParticle(
        Compositor compositor, Random random, CelebrationStyle style,
        (byte R, byte G, byte B)[] palette, double width, double height)
    {
        var (kind, color, size, duration, delay, sway, spin, rock, swayWaves) =
            RollParticle(random, style, palette);
        var parts = CreateClipped(compositor, random, kind, color, size);
        // One piece per particle, so the material is the piece's.
        var material = parts[0].Material;

        var (start, keys) = style switch
        {
            CelebrationStyle.Fountain => FountainPath(random, width, height),
            CelebrationStyle.FallingPetals => FallPath(random, width, height),
            _ => EmberPath(random, width, height),
        };
        // One start angle for the whole particle: diamonds start at
        // 45° so they read as diamonds, not squares; everything else
        // starts at a random angle.
        var startAngle = kind == ParticleKind.Diamond
            ? MathF.PI / 4
            : spin != 0f || rock != 0f ? (float)(random.NextDouble() * 2 * Math.PI) : 0f;
        var visuals = new List<Visual>(parts.Count);
        foreach (var (visual, offset, _) in parts)
        {
            // Ribbons twist around their long axis (Y); everything
            // else tumbles/rocks in-plane (Z).
            visual.RotationAxis = kind == ParticleKind.Ribbon
                ? new Vector3(0, 1, 0)
                : new Vector3(0, 0, 1);
            // Flight + sway in one Offset animation, shifted so
            // the piece starts at its place inside the particle.
            var flight = FlightWithSway(compositor, keys, sway, offset, swayWaves);
            flight.Duration = duration;
            flight.DelayTime = delay;
            visual.Offset = start + offset;
            visual.StartAnimation("Offset", flight);

            // Hold full opacity, then fade out at the end.
            var fade = compositor.CreateScalarKeyFrameAnimation();
            fade.Duration = duration;
            fade.DelayTime = delay;
            fade.InsertKeyFrame(0f, 1f);
            fade.InsertKeyFrame(0.75f, 1f);
            fade.InsertKeyFrame(1f, 0f);
            visual.StartAnimation("Opacity", fade);

            // Rock gently (petals/embers) or tumble in place
            // (fountain). Dots are round, nothing to turn.
            if (rock != 0f)
            {
                var rockAnimation = compositor.CreateScalarKeyFrameAnimation();
                rockAnimation.Duration = duration;
                rockAnimation.DelayTime = delay;
                rockAnimation.InsertKeyFrame(0f, startAngle);
                rockAnimation.InsertKeyFrame(0.33f, startAngle + rock);
                rockAnimation.InsertKeyFrame(0.66f, startAngle - rock);
                rockAnimation.InsertKeyFrame(1f, startAngle + rock * 0.5f);
                visual.RotationAngle = startAngle;
                visual.StartAnimation("RotationAngle", rockAnimation);
            }
            else if (spin != 0f)
            {
                var spinAnimation = compositor.CreateScalarKeyFrameAnimation();
                spinAnimation.Duration = duration;
                spinAnimation.DelayTime = delay;
                spinAnimation.InsertKeyFrame(0f, startAngle);
                spinAnimation.InsertKeyFrame(1f, startAngle + spin);
                visual.RotationAngle = startAngle;
                visual.StartAnimation("RotationAngle", spinAnimation);
            }

            visuals.Add(visual);
        }
        return (kind, visuals, delay + duration, material);
    }

    // Roll one particle's traits (mac ConfettiView.swift): shape mix,
    // size, flight time, stagger delay, sway, tumble/rock. Ranges are
    // wide on purpose — #325 read as too uniform. Spin is a full
    // tumble (fountain only); rock is a gentle back-and-forth
    // (petals/embers — a constant full-turn spin is what read as
    // hopping/crawling there). Ribbons spin is the twist around
    // their long axis, counted in full turns.
    private static (ParticleKind Kind, (byte R, byte G, byte B) Color, float Size,
        TimeSpan Duration, TimeSpan Delay, float Sway, float Spin, float Rock, int SwayWaves)
        RollParticle(Random random, CelebrationStyle style,
            (byte R, byte G, byte B)[] palette)
    {
        var roll = random.NextDouble();
        // The play-triangle share rolls into Diamond now (the glyph
        // was removed 2026-12-11 — prime crash suspect): diamonds
        // carry the old play share, so the shape mix stays varied.
        var kind = style switch
        {
            CelebrationStyle.Fountain => roll < 0.35 ? ParticleKind.Diamond
                : roll < 0.60 ? ParticleKind.Ribbon
                : roll < 0.80 ? ParticleKind.Circle : ParticleKind.Paper,
            CelebrationStyle.FallingPetals => roll < 0.25 ? ParticleKind.Diamond
                : roll < 0.50 ? ParticleKind.Ribbon
                : roll < 0.65 ? ParticleKind.Circle
                : roll < 0.80 ? ParticleKind.Dot : ParticleKind.Paper,
            _ => roll < 0.30 ? ParticleKind.Diamond
                : roll < 0.40 ? ParticleKind.Ribbon
                : roll < 0.70 ? ParticleKind.Dot
                : roll < 0.85 ? ParticleKind.Circle : ParticleKind.Paper,
        };
        var color = kind == ParticleKind.Diamond ? Gold : palette[random.Next(palette.Length)];
        var size = kind switch
        {
            ParticleKind.Diamond => (float)(9 + random.NextDouble() * 6),
            ParticleKind.Ribbon => (float)(24 + random.NextDouble() * 24),
            ParticleKind.Dot => (float)(2.5 + random.NextDouble() * 3),
            ParticleKind.Circle => (float)(5 + random.NextDouble() * 9),
            _ => (float)(6 + random.NextDouble() * 10),
        };

        double durationSeconds;
        double delaySeconds;
        switch (style)
        {
            case CelebrationStyle.Fountain:
                durationSeconds = kind == ParticleKind.Ribbon
                    ? 1.2 + random.NextDouble()
                    : 1.0 + random.NextDouble();
                delaySeconds = random.NextDouble() * 0.7;
                break;
            case CelebrationStyle.FallingPetals:
                durationSeconds = 2.2 + random.NextDouble() * 1.8;
                delaySeconds = random.NextDouble() * 0.9;
                break;
            default:
                durationSeconds = 3.5 + random.NextDouble() * 1.5;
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
        // Petals flutter side to side (two sway waves); fountain and
        // embers drift on one arc.
        var swayWaves = style == CelebrationStyle.FallingPetals ? 2 : 1;
        var direction = random.NextDouble() < 0.5 ? -1f : 1f;
        float spin;
        float rock;
        switch (style)
        {
            case CelebrationStyle.Fountain:
                // Energetic burst: full tumble; ribbons twist 2–3 turns.
                spin = kind == ParticleKind.Ribbon
                    ? direction * (720 + (float)random.NextDouble() * 360) * MathF.PI / 180
                    : kind == ParticleKind.Dot ? 0f
                    : direction * (360 + (float)random.NextDouble() * 360) * MathF.PI / 180;
                rock = 0f;
                break;
            case CelebrationStyle.FallingPetals:
                // Flutter, not propeller: gentle rock; ribbons twist.
                spin = kind == ParticleKind.Ribbon
                    ? direction * (720 + (float)random.NextDouble() * 360) * MathF.PI / 180 : 0f;
                rock = kind == ParticleKind.Dot ? 0f
                    : (25 + (float)random.NextDouble() * 20) * MathF.PI / 180;
                break;
            default:
                // Slow dreamy rise: barely any turn; ribbons twist slowly.
                spin = kind == ParticleKind.Ribbon
                    ? direction * (360 + (float)random.NextDouble() * 360) * MathF.PI / 180 : 0f;
                rock = kind == ParticleKind.Dot ? 0f
                    : (10 + (float)random.NextDouble() * 10) * MathF.PI / 180;
                break;
        }
        return (kind, color, size,
            TimeSpan.FromSeconds(durationSeconds), TimeSpan.FromSeconds(delaySeconds),
            sway, spin, rock, swayWaves);
    }

    // One particle's pieces: SpriteVisuals cut to shape by a
    // CompositionGeometricClip (Microsoft Learn: Compositor.
    // CreateGeometricClip(CompositionGeometry), Visual.Clip). The
    // diamond is a square with softened corners, tumbled from 45°.
    // Each piece carries its offset from the particle origin, so the
    // flight animation can shift it into place.
    private static IReadOnlyList<(Visual Visual, Vector3 Offset, ParticleMaterial Material)> CreateClipped(
        Compositor compositor, Random random, ParticleKind kind,
        (byte R, byte G, byte B) color, float size)
    {
        // Material is only the brush (matte/foil/bead/glow) — the
        // visual, clip and motion stay the same for every material.
        var (brush, material) = BrushFor(compositor, random, kind, color);
        switch (kind)
        {
            case ParticleKind.Circle:
            case ParticleKind.Dot:
                // Round piece (mac circle): ellipse clip fills the square.
                var circle = NewClipped(compositor, brush, new Vector2(size, size));
                var radius = size / 2;
                var ellipse = compositor.CreateEllipseGeometry();
                ellipse.Center = new Vector2(radius, radius);
                ellipse.Radius = new Vector2(radius, radius);
                circle.Clip = compositor.CreateGeometricClip(ellipse);
                return [(circle, Vector3.Zero, material)];
            case ParticleKind.Diamond:
                // Gold quadrilateral: a square with softened corners.
                var diamond = NewClipped(compositor, brush, new Vector2(size, size));
                var square = compositor.CreateRoundedRectangleGeometry();
                square.Size = new Vector2(size, size);
                var corner = size * 0.2f;
                square.CornerRadius = new Vector2(corner, corner);
                diamond.Clip = compositor.CreateGeometricClip(square);
                return [(diamond, Vector3.Zero, material)];
            case ParticleKind.Ribbon:
                // Long fluttering streamer: thin capsule. The twist
                // (Y-axis spin) is set on the visual in CreateParticle.
                var w = 3.5f;
                var ribbon = NewClipped(compositor, brush, new Vector2(w, size));
                var strip = compositor.CreateRoundedRectangleGeometry();
                strip.Size = new Vector2(w, size);
                strip.CornerRadius = new Vector2(w / 2, w / 2);
                ribbon.Clip = compositor.CreateGeometricClip(strip);
                return [(ribbon, new Vector3((size - w) / 2, 0, 0), material)];
            default:
                // Rounded paper (mac rectangle, corners softened).
                var pw = size;
                var ph = size * (0.7f + (float)random.NextDouble() * 0.3f);
                var paper = NewClipped(compositor, brush, new Vector2(pw, ph));
                var rounded = compositor.CreateRoundedRectangleGeometry();
                rounded.Size = new Vector2(pw, ph);
                var r = Math.Min(pw, ph) * 0.4f;
                rounded.CornerRadius = new Vector2(r, r);
                paper.Clip = compositor.CreateGeometricClip(rounded);
                return [(paper, Vector3.Zero, material)];
        }
    }

    // Roll one material per particle, by kind: beads read on round
    // pieces, foil on flat pieces, glow on dots. The mix lands near
    // ~50% matte / ~40% gradient / ~10% glow per burst.
    private static ParticleMaterial RollMaterial(Random random, ParticleKind kind)
    {
        var roll = random.NextDouble();
        return kind switch
        {
            ParticleKind.Circle => roll < 0.5 ? ParticleMaterial.Matte : ParticleMaterial.Bead,
            ParticleKind.Dot => roll < 0.4 ? ParticleMaterial.Matte : ParticleMaterial.Glow,
            ParticleKind.Ribbon => roll < 0.6 ? ParticleMaterial.Matte : ParticleMaterial.Foil,
            _ => roll < 0.5 ? ParticleMaterial.Matte : ParticleMaterial.Foil,
        };
    }

    // Particle material brush (Microsoft Learn, Windows App SDK 1.8:
    // Compositor.CreateLinearGradientBrush / CreateRadialGradientBrush,
    // CompositionColorGradientStop (Offset + Color), StartPoint /
    // EndPoint, EllipseCenter / EllipseRadius, GradientOriginOffset;
    // radial rendering needs Windows 10 1903+, target is 22000).
    // Coordinates are 0–1 relative (MappingMode default, as in the
    // Learn examples) — no absolute pixel math.
    private static (CompositionBrush Brush, ParticleMaterial Material) BrushFor(
        Compositor compositor, Random random, ParticleKind kind,
        (byte R, byte G, byte B) color)
    {
        var material = RollMaterial(random, kind);
        var baseColor = Windows.UI.Color.FromArgb(255, color.R, color.G, color.B);
        switch (material)
        {
            case ParticleMaterial.Foil:
                // Metallic foil: light → color → dark. Flat pieces get
                // a random diagonal; ribbons run the sheen along the
                // body for satin. Gold diamonds keep their gold.
                var foil = compositor.CreateLinearGradientBrush();
                foil.ColorStops.Add(compositor.CreateColorGradientStop(0f, Lighten(baseColor, 0.45f)));
                foil.ColorStops.Add(compositor.CreateColorGradientStop(0.5f, baseColor));
                foil.ColorStops.Add(compositor.CreateColorGradientStop(1f, Darken(baseColor, 0.55f)));
                if (kind == ParticleKind.Ribbon)
                {
                    foil.StartPoint = new Vector2(0.5f, 0f);
                    foil.EndPoint = new Vector2(0.5f, 1f);
                }
                else if (random.Next(2) == 0)
                {
                    foil.StartPoint = new Vector2(0f, 0f);
                    foil.EndPoint = new Vector2(1f, 1f);
                }
                else
                {
                    foil.StartPoint = new Vector2(1f, 0f);
                    foil.EndPoint = new Vector2(0f, 1f);
                }
                return (foil, material);
            case ParticleMaterial.Bead:
                // Glossy bead: bright center fading to color at the
                // edge, highlight offset so the light feels off-center.
                var bead = compositor.CreateRadialGradientBrush();
                bead.EllipseCenter = new Vector2(0.5f, 0.5f);
                bead.EllipseRadius = new Vector2(0.5f, 0.5f);
                bead.GradientOriginOffset = new Vector2(
                    (float)(random.NextDouble() - 0.5) * 0.3f,
                    (float)(random.NextDouble() - 0.5) * 0.3f);
                bead.ColorStops.Add(compositor.CreateColorGradientStop(0f, Lighten(baseColor, 0.7f)));
                bead.ColorStops.Add(compositor.CreateColorGradientStop(0.6f, baseColor));
                bead.ColorStops.Add(compositor.CreateColorGradientStop(1f, Darken(baseColor, 0.6f)));
                return (bead, material);
            case ParticleMaterial.Glow:
                // Sparkle dot: color fading to transparent at the edge.
                var glow = compositor.CreateRadialGradientBrush();
                glow.EllipseCenter = new Vector2(0.5f, 0.5f);
                glow.EllipseRadius = new Vector2(0.5f, 0.5f);
                glow.ColorStops.Add(compositor.CreateColorGradientStop(0f, baseColor));
                glow.ColorStops.Add(compositor.CreateColorGradientStop(1f, Windows.UI.Color.FromArgb(0, color.R, color.G, color.B)));
                return (glow, material);
            default:
                return (compositor.CreateColorBrush(baseColor), material);
        }
    }

    // Lerp a color toward white (foil highlight / bead center).
    private static Windows.UI.Color Lighten(Windows.UI.Color color, float amount)
    {
        return Windows.UI.Color.FromArgb(color.A,
            (byte)Math.Clamp(color.R + (255 - color.R) * amount, 0f, 255f),
            (byte)Math.Clamp(color.G + (255 - color.G) * amount, 0f, 255f),
            (byte)Math.Clamp(color.B + (255 - color.B) * amount, 0f, 255f));
    }

    // Scale a color toward black (foil / bead edge).
    private static Windows.UI.Color Darken(Windows.UI.Color color, float factor)
    {
        return Windows.UI.Color.FromArgb(color.A,
            (byte)(color.R * factor),
            (byte)(color.G * factor),
            (byte)(color.B * factor));
    }

    // SpriteVisual (solid or gradient brush), centered for an
    // in-place tumble.
    private static SpriteVisual NewClipped(
        Compositor compositor, CompositionBrush brush, Vector2 size)
    {
        var visual = compositor.CreateSpriteVisual();
        visual.Size = size;
        visual.Brush = brush;
        visual.CenterPoint = new Vector3(size.X / 2, size.Y / 2, 0);
        visual.RotationAxis = new Vector3(0, 0, 1);
        return visual;
    }

    // Flight + sway in one Offset animation: keyframes at equal
    // arc-length steps along the eased path, so the compositor's
    // linear interpolation reads as smooth motion — the easing lives
    // in the uneven TIME spacing between keyframes (slow parts bunch
    // the times, fast parts spread them). Uniform-time samples (#343)
    // bunched where slow and jumped where fast, which read as steps.
    private static Vector3KeyFrameAnimation FlightWithSway(
        Compositor compositor,
        FlightKey[] keys, float sway, Vector3 offset, int swayWaves)
    {
        var animation = compositor.CreateVector3KeyFrameAnimation();
        const int denseSteps = 200;
        const int keyCount = 48;
        // Dense samples of the full position function.
        var dense = new Vector3[denseSteps + 1];
        for (var i = 0; i <= denseSteps; i++)
            dense[i] = PositionAt(keys, (float)i / denseSteps, sway, swayWaves, offset);
        // Cumulative chord length along the dense samples.
        var cumulative = new float[denseSteps + 1];
        for (var i = 1; i <= denseSteps; i++)
            cumulative[i] = cumulative[i - 1] + Vector3.Distance(dense[i], dense[i - 1]);
        var keyTimes = new List<float>();
        var total = cumulative[denseSteps];
        if (total < 1e-3f)
        {
            // Degenerate path (no movement): uniform-time samples.
            for (var i = 0; i <= 16; i++)
                keyTimes.Add(i / 16f);
        }
        else
        {
            for (var k = 0; k <= keyCount; k++)
                keyTimes.Add(TimeAtArcLength(cumulative, total * k / keyCount, denseSteps));
        }
        // The path's own keyframe times survive (the Fountain apex):
        // a keyframe exactly at the apex keeps the turn sharp instead
        // of rounded over by the chord approximation.
        foreach (var (time, _, _) in keys)
        {
            var seen = false;
            foreach (var t in keyTimes)
            {
                if (MathF.Abs(t - time) < 1e-3f)
                {
                    seen = true;
                    break;
                }
            }
            if (!seen)
                keyTimes.Add(time);
        }
        keyTimes.Sort();
        // Strictly increasing times (a near-duplicate would be a
        // zero-length step for the compositor).
        var prev = -1f;
        foreach (var t in keyTimes)
        {
            if (t <= prev + 1e-4f)
                continue;
            prev = t;
            animation.InsertKeyFrame(t, PositionAt(keys, t, sway, swayWaves, offset));
        }
        return animation;
    }

    // Full flight position at normalized time t: eased path position
    // + piece offset + lateral sway. One function, so the dense
    // sampling and the keyframes can never disagree.
    private static Vector3 PositionAt(
        FlightKey[] keys, float t, float sway, int swayWaves, Vector3 offset)
    {
        var position = PositionAtEased(keys, t) + offset;
        position.X += sway * MathF.Sin(swayWaves * MathF.PI * t);
        return position;
    }

    // Time at which the flight has covered `target` length: linear
    // interpolation between the dense samples bracketing it.
    private static float TimeAtArcLength(float[] cumulative, float target, int denseSteps)
    {
        if (target <= 0f)
            return 0f;
        if (target >= cumulative[denseSteps])
            return 1f;
        var lo = 0;
        var hi = denseSteps;
        while (lo < hi)
        {
            var mid = (lo + hi) / 2;
            if (cumulative[mid] < target)
                lo = mid + 1;
            else
                hi = mid;
        }
        var prev = cumulative[lo - 1];
        var span = cumulative[lo] - prev;
        var f = span > 0f ? (target - prev) / span : 0f;
        return ((lo - 1) + f) / denseSteps;
    }

    // Position on the path at time t, with the segment's cubic-bezier
    // easing applied to the local progress: the fall accelerates the
    // whole way down, the rise decelerates the whole way up.
    private static Vector3 PositionAtEased(FlightKey[] keys, float t)
    {
        for (var i = 0; i < keys.Length - 1; i++)
        {
            var (t0, p0, _) = keys[i];
            var (t1, p1, ease) = keys[i + 1];
            if (t <= t1)
            {
                var f = t1 > t0 ? (t - t0) / (t1 - t0) : 0f;
                if (ease is { } e)
                    f = CubicBezierY(e.C1, e.C2, f);
                return Vector3.Lerp(p0, p1, f);
            }
        }
        return keys[^1].Position;
    }

    // Evaluate a cubic-bezier easing curve at progress x: find t with
    // Bx(t) = x (Newton + bisection fallback), return By(t). P0=(0,0),
    // P3=(1,1); control points in [0,1] so Bx is monotonic.
    private static float CubicBezierY(Vector2 c1, Vector2 c2, float x)
    {
        if (x <= 0f)
            return 0f;
        if (x >= 1f)
            return 1f;
        // Newton iterations on Bx(t) − x = 0.
        var t = x;
        for (var i = 0; i < 8; i++)
        {
            var dx = CubicBezierDerivative(c1.X, c2.X, t);
            if (MathF.Abs(dx) < 1e-6f)
                break;
            var next = t - (CubicBezierComponent(c1.X, c2.X, t) - x) / dx;
            if (MathF.Abs(next - t) < 1e-6f)
            {
                t = next;
                break;
            }
            t = Math.Clamp(next, 0f, 1f);
        }
        // Bisection fallback if Newton did not converge.
        if (MathF.Abs(CubicBezierComponent(c1.X, c2.X, t) - x) > 1e-3f)
        {
            var lo = 0f;
            var hi = 1f;
            for (var i = 0; i < 12; i++)
            {
                t = (lo + hi) / 2;
                if (CubicBezierComponent(c1.X, c2.X, t) < x)
                    lo = t;
                else
                    hi = t;
            }
        }
        return CubicBezierComponent(c1.Y, c2.Y, t);
    }

    // One component of a cubic bezier with P0=0, P3=1.
    private static float CubicBezierComponent(float c1, float c2, float t)
    {
        var u = 1f - t;
        return 3f * u * u * t * c1 + 3f * u * t * t * c2 + t * t * t;
    }

    // Derivative of the component above (for Newton's method).
    private static float CubicBezierDerivative(float c1, float c2, float t)
    {
        var u = 1f - t;
        return 3f * u * u * c1 + 6f * u * t * (c2 - c1) + 3f * t * t * (1f - c2);
    }

    // Fountain burst (mac shootUp): 3 fountains across the bottom, wide
    // spread, arc up near the top (mac peak 0.7–1.0), then fall below.
    // Flight keys: (time, position, easing into that keyframe).
    private static (Vector3 Start, FlightKey[] Keys) FountainPath(
        Random random, double width, double height)
    {
        var fountains = new[] { 1.0 / 6, 0.5, 5.0 / 6 };
        var fx = (float)(width * fountains[random.Next(fountains.Length)]
            + (random.NextDouble() - 0.5) * width * 0.16);
        var drift = (float)((random.NextDouble() - 0.5) * width * 0.5);
        var peak = (float)(height * (0.7 + random.NextDouble() * 0.3));
        var start = new Vector3(fx, (float)height + 20, 0);
        var apex = new Vector3(fx + drift * 0.4f, (float)height - peak, 0);
        var end = new Vector3(fx + drift, (float)height + 30, 0);
        return (start, [(0f, start, null), (0.45f, apex, EaseOut), (1f, end, EaseIn)]);
    }

    // Petals falling straight from above (mac classicFall): no mid
    // waypoint, accelerating fall (gravity) — the old mid keyframe is
    // what read as a hitch halfway down.
    private static (Vector3 Start, FlightKey[] Keys) FallPath(
        Random random, double width, double height)
    {
        var x0 = (float)(random.NextDouble() * width);
        var drift = (float)((random.NextDouble() - 0.5) * 60);
        var start = new Vector3(x0, -24, 0);
        var end = new Vector3(x0 + drift, (float)height + 24, 0);
        return (start, [(0f, start, null), (1f, end, EaseIn)]);
    }

    // Embers floating up (new dreamy rise): slow, decelerating, full
    // width, fades at the top instead of falling back.
    private static (Vector3 Start, FlightKey[] Keys) EmberPath(
        Random random, double width, double height)
    {
        var x0 = (float)(random.NextDouble() * width);
        var drift = (float)((random.NextDouble() - 0.5) * 120);
        var start = new Vector3(x0, (float)height + 20, 0);
        var end = new Vector3(x0 + drift, -30, 0);
        return (start, [(0f, start, null), (1f, end, EaseOut)]);
    }

    // Standard cubic easings (decelerate up, accelerate down) as
    // control points — evaluated in PositionAtEased, not as
    // CompositionEasingFunctions (a keyframe's easing would re-run
    // per sampled interval and pulse the velocity).
    private static readonly (Vector2 C1, Vector2 C2) EaseOut =
        (new Vector2(0.215f, 0.61f), new Vector2(0.355f, 1f));

    private static readonly (Vector2 C1, Vector2 C2) EaseIn =
        (new Vector2(0.55f, 0.055f), new Vector2(0.675f, 0.19f));
}
