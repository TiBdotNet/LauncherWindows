using System.Numerics;
using LauncherWindows.App.Services;
using LauncherWindows.Core.Layout;
using LauncherWindows.Core.Model;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;

namespace LauncherWindows.App.Views;

/// <summary>
/// Click and open animations, run on the composition thread (smooth even while the UI thread is busy).
/// Windows' "Animation effects" setting off → nothing moves; elements are simply shown in place.
/// </summary>
internal static class Motion
{
    public static bool Enabled { get; } = new Windows.UI.ViewManagement.UISettings().AnimationsEnabled;

    /// <summary>Quick squash and springy release, played on a clicked icon.</summary>
    public static void Bounce(FrameworkElement element)
    {
        if (!Enabled || element.ActualWidth <= 0)
        {
            return;
        }

        var visual = ElementCompositionPreview.GetElementVisual(element);
        var compositor = visual.Compositor;
        visual.CenterPoint = new Vector3((float)element.ActualWidth / 2, (float)element.ActualHeight / 2, 0);
        var scale = compositor.CreateVector3KeyFrameAnimation();
        scale.InsertKeyFrame(0.25f, new Vector3(0.8f, 0.8f, 1), compositor.CreateCubicBezierEasingFunction(new Vector2(0.3f, 0), new Vector2(0.7f, 1)));
        scale.InsertKeyFrame(1f, Vector3.One, Overshoot(compositor));
        scale.Duration = TimeSpan.FromMilliseconds(420);
        visual.StartAnimation("Scale", scale);
    }

    /// <summary>
    /// Plays the chosen opening on a category band. <paramref name="origin"/> is the category button's centre
    /// in <paramref name="root"/> coordinates; <paramref name="container"/> holds <paramref name="items"/>.
    /// </summary>
    public static void Open(StripAnimation kind, FrameworkElement container, IReadOnlyList<FrameworkElement> items, Windows.Foundation.Point origin, UIElement root)
    {
        if (!Enabled || kind == StripAnimation.None || items.Count == 0)
        {
            return;
        }

        var compositor = ElementCompositionPreview.GetElementVisual(container).Compositor;
        var spring = Overshoot(compositor);
        var smooth = compositor.CreateCubicBezierEasingFunction(new Vector2(0.1f, 0.9f), new Vector2(0.2f, 1f));

        Vector2 CenterOf(FrameworkElement e)
        {
            var p = e.TransformToVisual(root).TransformPoint(new Windows.Foundation.Point(e.ActualWidth / 2, e.ActualHeight / 2));
            return new Vector2((float)p.X, (float)p.Y);
        }

        var o = new Vector2((float)origin.X, (float)origin.Y);
        if (kind == StripAnimation.Zoom)
        {
            // The whole band grows out of the category button.
            var c = CenterOf(container);
            var half = new Vector2((float)container.ActualWidth / 2, (float)container.ActualHeight / 2);
            var pivot = o - (c - half); // Origin in the container's own coordinates.
            Play(container, new Vector3(0, 0, 0), new Vector3(pivot, 0), 0.2f, 0f, TimeSpan.Zero, TimeSpan.FromMilliseconds(360), spring);
            return;
        }

        // Order and delay by distance from the category button, so motion spreads out from it.
        var ordered = items.Select(e => (Element: e, Center: CenterOf(e))).OrderBy(x => Vector2.Distance(x.Center, o)).ToList();
        var bandCenter = ordered.Aggregate(Vector2.Zero, (sum, x) => sum + x.Center) / ordered.Count;
        var towardDock = o - bandCenter;
        towardDock = towardDock.LengthSquared() > 0 ? Vector2.Normalize(towardDock) : Vector2.UnitY;
        var maxDistance = Math.Max(1f, ordered.Max(x => Vector2.Distance(x.Center, o)));

        for (var i = 0; i < ordered.Count; i++)
        {
            var (element, center) = ordered[i];
            var distance = Vector2.Distance(center, o) / maxDistance; // 0..1
            switch (kind)
            {
                case StripAnimation.Spring:
                    Play(element, new Vector3(o - center, 0), Half(element), 0.35f, 0f, Ms(i * Math.Min(28.0, 260.0 / ordered.Count)), Ms(380), spring);
                    break;
                case StripAnimation.Cascade:
                    Play(element, new Vector3(towardDock * 28, 0), Half(element), 0.9f, 0f, Ms(i * Math.Min(40.0, 360.0 / ordered.Count)), Ms(320), smooth);
                    break;
                case StripAnimation.Wave:
                    Play(element, Vector3.Zero, Half(element), 0f, 0f, Ms(distance * 260), Ms(360), spring);
                    break;
                default: // Fade
                    Play(element, Vector3.Zero, Half(element), 0.96f, 0f, Ms(distance * 120), Ms(260), smooth);
                    break;
            }
        }
    }

    private static TimeSpan Ms(double ms) => TimeSpan.FromMilliseconds(ms);

    private static Vector3 Half(FrameworkElement e) => new((float)e.ActualWidth / 2, (float)e.ActualHeight / 2, 0);

    /// <summary>Animates an element from (translation, scale, opacity) to its resting state.</summary>
    private static void Play(FrameworkElement element, Vector3 fromTranslation, Vector3 centerPoint, float fromScale, float fromOpacity, TimeSpan delay, TimeSpan duration, CompositionEasingFunction easing)
    {
        ElementCompositionPreview.SetIsTranslationEnabled(element, true);
        var visual = ElementCompositionPreview.GetElementVisual(element);
        var compositor = visual.Compositor;
        visual.CenterPoint = centerPoint;

        void Start(string property, KeyFrameAnimation animation)
        {
            animation.Duration = duration;
            animation.DelayTime = delay;
            animation.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
            visual.StartAnimation(property, animation);
        }

        if (fromTranslation != Vector3.Zero)
        {
            var move = compositor.CreateVector3KeyFrameAnimation();
            move.InsertKeyFrame(0f, fromTranslation);
            move.InsertKeyFrame(1f, Vector3.Zero, easing);
            Start("Translation", move);
        }

        var scale = compositor.CreateVector3KeyFrameAnimation();
        scale.InsertKeyFrame(0f, new Vector3(fromScale, fromScale, 1));
        scale.InsertKeyFrame(1f, Vector3.One, easing);
        Start("Scale", scale);

        var fade = compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0f, fromOpacity);
        fade.InsertKeyFrame(0.45f, 1f);
        fade.InsertKeyFrame(1f, 1f);
        Start("Opacity", fade);
    }

    /// <summary>Ease-out that slightly overshoots, then settles (a light spring).</summary>
    private static CubicBezierEasingFunction Overshoot(Compositor compositor) =>
        compositor.CreateCubicBezierEasingFunction(new Vector2(0.34f, 1.45f), new Vector2(0.64f, 1f));
}

/// <summary>
/// A category drawn as a fan of its first three shortcuts. It opens on hover, and stays open while the
/// category's band is shown.
/// </summary>
internal sealed class FanTile
{
    private readonly List<(UIElement Element, Pose Closed, Pose Open)> _poses = [];
    private bool _hover;
    private bool _open;

    public FanTile(DockMetrics m, IReadOnlyList<ShortcutEntry> preview, double rasterScale, IconCache icons)
    {
        var s = m.IconSize;
        Root = new Grid { Width = s, Height = s };
        var c = Math.Round(s * 0.66);
        var spread = s * 0.2;

        // Back to front: second (left), third (right), then the first on top.
        foreach (var (index, side) in new[] { (1, -1), (2, 1), (0, 0) })
        {
            if (index >= preview.Count)
            {
                continue;
            }

            var icon = DockVisuals.Icon(preview[index], c, rasterScale, icons);
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Center;
            Root.Children.Add(icon);

            var closed = new Pose(side * s * 0.04, 0, side * 6);
            var open = side == 0 ? new Pose(0, -s * 0.08, 0) : new Pose(side * spread, -s * 0.02, side * 16);
            icon.CenterPoint = new Vector3((float)(c / 2), (float)(c / 2), 0);
            if (Motion.Enabled)
            {
                var duration = TimeSpan.FromMilliseconds(side == 0 ? 220 : 300);
                icon.TranslationTransition = new Vector3Transition { Duration = duration };
                icon.RotationTransition = new ScalarTransition { Duration = duration };
            }

            Apply(icon, closed);
            _poses.Add((icon, closed, open));
        }
    }

    public Grid Root { get; }

    public void SetHover(bool hover)
    {
        _hover = hover;
        Update();
    }

    /// <summary>The category's band is open: keep the fan spread out.</summary>
    public void SetOpen(bool open)
    {
        _open = open;
        Update();
    }

    private void Update()
    {
        foreach (var (element, closed, open) in _poses)
        {
            Apply(element, _hover || _open ? open : closed);
        }
    }

    private static void Apply(UIElement element, Pose pose)
    {
        element.Translation = new Vector3((float)pose.X, (float)pose.Y, 0);
        element.Rotation = pose.Rotation;
    }

    private readonly record struct Pose(double X, double Y, float Rotation);
}
