using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace Voica.UI;

/// <summary>
/// One look of the dictation bubble (designs 1–6). A skin builds the visual for each state and moves it every frame
/// from the time since the state began and the smoothed microphone level, so the recording animation follows the
/// voice. The same skins draw the bubble on screen and the preview in Settings.
/// </summary>
public abstract class BubbleSkin
{
    protected static readonly Color Amber = Color.FromRgb(0xFF, 0xB0, 0x20);
    protected static readonly SolidColorBrush Surface = Frozen(Color.FromRgb(0x23, 0x27, 0x2E));
    protected static readonly SolidColorBrush Edge = Frozen(Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF));
    protected static readonly SolidColorBrush Ink = Frozen(Color.FromRgb(0xE8, 0xEA, 0xED));
    protected const string MicGlyph = "";   // Segoe MDL2 Assets: present on Windows 10 and 11

    protected readonly Color Accent;
    protected readonly SolidColorBrush AccentBrush;

    /// <summary>Click on a compact recording bubble: stop and transcribe.</summary>
    public Action? Finish { get; set; }
    /// <summary>Right click on a compact recording bubble (or ×): throw the recording away.</summary>
    public Action? Cancel { get; set; }

    protected BubbleSkin(Color accent)
    {
        Accent = accent;
        AccentBrush = Frozen(accent);
    }

    public abstract FrameworkElement Idle(bool elevated);
    public abstract FrameworkElement Recording();
    public abstract FrameworkElement Transcribing();

    /// <summary>Moves the current state's visual: <paramref name="t"/> seconds since it began, level 0..1.</summary>
    public abstract void Animate(double t, double level);

    public static BubbleSkin Create(BubbleStyle style, Color accent) => style switch
    {
        BubbleStyle.Pill => new PillSkin(accent),
        BubbleStyle.Slim => new SlimSkin(accent),
        BubbleStyle.Dot => new DotSkin(accent),
        BubbleStyle.Speech => new SpeechSkin(accent),
        BubbleStyle.Ring => new RingSkin(accent),
        _ => new OrbSkin(accent),
    };

    // --- small building blocks ---

    protected static SolidColorBrush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    protected static DropShadowEffect Shadow() =>
        new() { BlurRadius = 18, ShadowDepth = 3, Direction = 270, Opacity = 0.45, Color = Colors.Black };

    protected static DropShadowEffect Glow(Color c, double radius) =>
        new() { BlurRadius = radius, ShadowDepth = 0, Opacity = 0.9, Color = c };

    protected static TextBlock Glyph(string glyph, double size, Brush fg) => new()
    {
        Text = glyph,
        FontFamily = new FontFamily("Segoe MDL2 Assets"),
        FontSize = size,
        Foreground = fg,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };

    protected static Ellipse Circle(double size, Brush? fill, Brush? stroke = null, double strokeThickness = 0) => new()
    {
        Width = size,
        Height = size,
        Fill = fill,
        Stroke = stroke,
        StrokeThickness = strokeThickness,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        RenderTransformOrigin = new Point(0.5, 0.5),
    };

    protected static Rectangle Bar(Brush fill, double width = 4) => new()
    {
        Width = width,
        Height = 6,
        RadiusX = width / 2,
        RadiusY = width / 2,
        Fill = fill,
        Margin = new Thickness(2, 0, 2, 0),
        VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>Compact recording visuals: left click finishes, right click discards.</summary>
    protected T Clickable<T>(T element) where T : FrameworkElement
    {
        element.Cursor = Cursors.Hand;
        element.ToolTip = S.BubbleRecordingTip;
        element.MouseLeftButtonUp += (_, e) => { e.Handled = true; Finish?.Invoke(); };
        element.MouseRightButtonUp += (_, e) => { e.Handled = true; Cancel?.Invoke(); };
        return element;
    }

    /// <summary>A round button drawn as a border (stays focus-free inside the no-activate window).</summary>
    protected static Border RoundButton(string glyph, Brush bg, Brush fg, string tip, Action? onClick)
    {
        var b = new Border
        {
            Width = 32,
            Height = 32,
            CornerRadius = new CornerRadius(16),
            Background = bg,
            Cursor = Cursors.Hand,
            ToolTip = tip,
            Child = Glyph(glyph, 12, fg),
        };
        b.MouseLeftButtonUp += (_, e) => { e.Handled = true; onClick?.Invoke(); };
        return b;
    }

    protected static void SetBars(IList<Rectangle> bars, double[] heights)
    {
        for (int i = 0; i < bars.Count && i < heights.Length; i++) bars[i].Height = heights[i];
    }
}

/// <summary>1 · Orb: a glowing core; ripples and a breathing core while recording, a turning arc while transcribing.</summary>
internal sealed class OrbSkin : BubbleSkin
{
    private Ellipse? _idleCore, _r1, _r2, _core;
    private RotateTransform? _spin;

    public OrbSkin(Color accent) : base(accent) { }

    private void Reset() { _idleCore = _r1 = _r2 = _core = null; _spin = null; }

    public override FrameworkElement Idle(bool elevated)
    {
        Reset();
        var c = elevated ? Amber : Accent;
        _idleCore = Circle(14, Frozen(c));
        _idleCore.Effect = Glow(c, 14);
        return new Border
        {
            Width = 48, Height = 48, CornerRadius = new CornerRadius(24),
            Background = Surface, BorderBrush = Edge, BorderThickness = new Thickness(1),
            Effect = Shadow(), Child = _idleCore,
        };
    }

    public override FrameworkElement Recording()
    {
        Reset();
        var g = new Grid { Width = 104, Height = 104, Background = Brushes.Transparent };
        _r1 = Circle(66, null, AccentBrush, 2);
        _r2 = Circle(66, null, AccentBrush, 2);
        var body = Circle(66, Surface, Edge, 1);
        body.Effect = Shadow();
        _core = Circle(32, AccentBrush);
        _core.Effect = Glow(Accent, 26);
        _core.RenderTransform = new ScaleTransform(1, 1);
        g.Children.Add(_r1);
        g.Children.Add(_r2);
        g.Children.Add(body);
        g.Children.Add(_core);
        return Clickable(g);
    }

    public override FrameworkElement Transcribing()
    {
        Reset();
        var g = new Grid { Width = 104, Height = 104 };
        var body = Circle(66, Surface, Edge, 1);
        body.Effect = Shadow();
        var track = Circle(54, null, Frozen(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)), 3);
        var arc = Circle(54, null, AccentBrush, 3);
        arc.StrokeDashArray = new DoubleCollection { 13, 40 };
        arc.StrokeDashCap = PenLineCap.Round;
        _spin = new RotateTransform();
        arc.RenderTransform = _spin;
        var dot = Circle(12, AccentBrush);
        dot.Opacity = 0.8;
        g.Children.Add(body);
        g.Children.Add(track);
        g.Children.Add(arc);
        g.Children.Add(dot);
        return g;
    }

    public override void Animate(double t, double level)
    {
        if (_idleCore is not null) _idleCore.Opacity = 0.7 + 0.3 * BubbleMath.Pulse(t, 3.2);
        foreach (var (ring, offset) in new[] { (_r1, 0.0), (_r2, 0.5) })
        {
            if (ring is null) continue;
            double p = BubbleMath.Ripple(t, 1.8, offset);
            ring.RenderTransform = new ScaleTransform(1 + 0.55 * p, 1 + 0.55 * p);
            ring.Opacity = 0.55 * (1 - p);
        }
        if (_core?.RenderTransform is ScaleTransform s)
        {
            double k = BubbleMath.LevelScale(level, 0.82, 1.2) + 0.04 * BubbleMath.Pulse(t, 1.1);
            s.ScaleX = s.ScaleY = k;
        }
        if (_spin is not null) _spin.Angle = t * 360 / 1.1 % 360;
    }
}

/// <summary>2 · Glass pill: a labelled pill; level bars with × and ✓ while recording; hopping dots while transcribing.</summary>
internal sealed class PillSkin : BubbleSkin
{
    private readonly List<Rectangle> _bars = new();
    private readonly List<Ellipse> _dots = new();

    public PillSkin(Color accent) : base(accent) { }

    private static Border Shell(double height, Thickness padding) => new()
    {
        Height = height,
        CornerRadius = new CornerRadius(height / 2),
        Padding = padding,
        Background = Frozen(Color.FromArgb(0xEB, 0x28, 0x2C, 0x34)),
        BorderBrush = Frozen(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)),
        BorderThickness = new Thickness(1),
        Effect = Shadow(),
    };

    public override FrameworkElement Idle(bool elevated)
    {
        _bars.Clear(); _dots.Clear();
        var fg = elevated ? Frozen(Amber) : Ink;
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(Glyph(MicGlyph, 15, fg));
        row.Children.Add(new TextBlock
        {
            Text = S.MenuDictate, Foreground = fg, FontSize = 13, FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
        });
        var shell = Shell(40, new Thickness(16, 0, 16, 0));
        shell.Child = row;
        return shell;
    }

    public override FrameworkElement Recording()
    {
        _bars.Clear(); _dots.Clear();
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(RoundButton("", Frozen(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)), Ink, S.OverlayCancelTip, () => Cancel?.Invoke()));
        var bars = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, 12, 0), Height = 28 };
        for (int i = 0; i < 9; i++) { var b = Bar(AccentBrush); _bars.Add(b); bars.Children.Add(b); }
        row.Children.Add(bars);
        row.Children.Add(RoundButton("", AccentBrush, Frozen(Color.FromRgb(0x0D, 0x11, 0x17)), S.OverlayStopTip, () => Finish?.Invoke()));
        var shell = Shell(48, new Thickness(8, 0, 8, 0));
        shell.Child = row;
        return shell;
    }

    public override FrameworkElement Transcribing()
    {
        _bars.Clear(); _dots.Clear();
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        for (int i = 0; i < 3; i++)
        {
            var d = Circle(7, AccentBrush);
            d.Margin = new Thickness(2.5, 0, 2.5, 0);
            d.RenderTransform = new TranslateTransform();
            _dots.Add(d);
            row.Children.Add(d);
        }
        row.Children.Add(new TextBlock
        {
            Text = S.OverlayTranscribing, Foreground = Ink, FontSize = 13, FontWeight = FontWeights.Medium,
            Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
        });
        var shell = Shell(40, new Thickness(18, 0, 18, 0));
        shell.Child = row;
        return shell;
    }

    public override void Animate(double t, double level)
    {
        if (_bars.Count > 0) SetBars(_bars, BubbleMath.Bars(t, level, _bars.Count, 4, 26));
        for (int i = 0; i < _dots.Count; i++)
        {
            double p = BubbleMath.Pulse(t, 1.1, -i * 0.14);
            ((TranslateTransform)_dots[i].RenderTransform).Y = -5 * p;
            _dots[i].Opacity = 0.35 + 0.65 * p;
        }
    }
}

/// <summary>3 · Slim bar: an almost invisible bar; a dot wave while recording; a sweep of light while transcribing.</summary>
internal sealed class SlimSkin : BubbleSkin
{
    private readonly List<Ellipse> _dots = new();
    private Ellipse? _rec;
    private Rectangle? _sweep;

    public SlimSkin(Color accent) : base(accent) { }

    private static readonly SolidColorBrush Bg = Frozen(Color.FromArgb(0xF2, 0x1E, 0x21, 0x27));
    private static readonly SolidColorBrush Line = Frozen(Color.FromArgb(0x29, 0xFF, 0xFF, 0xFF));

    public override FrameworkElement Idle(bool elevated)
    {
        _dots.Clear(); _rec = null; _sweep = null;
        var bar = new Border
        {
            Width = 64, Height = 10, CornerRadius = new CornerRadius(5),
            Background = Frozen(Color.FromArgb(0xE6, 0x30, 0x34, 0x3C)),
            BorderBrush = elevated ? Frozen(Amber) : Frozen(Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1), Effect = Shadow(),
        };
        // A bigger, nearly invisible hit area: a 10 px bar alone is hard to click.
        return new Border { Padding = new Thickness(10), Background = Frozen(Color.FromArgb(0x01, 0, 0, 0)), Child = bar };
    }

    public override FrameworkElement Recording()
    {
        _dots.Clear(); _sweep = null;
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _rec = Circle(8, Frozen(Color.FromRgb(0xFF, 0x5A, 0x5F)));
        _rec.Margin = new Thickness(0, 0, 10, 0);
        row.Children.Add(_rec);
        for (int i = 0; i < 10; i++)
        {
            var d = Circle(5, AccentBrush);
            d.Margin = new Thickness(2.5, 0, 2.5, 0);
            d.RenderTransform = new TranslateTransform();
            _dots.Add(d);
            row.Children.Add(d);
        }
        return Clickable(new Border
        {
            Height = 34, CornerRadius = new CornerRadius(17), Padding = new Thickness(16, 0, 16, 0),
            Background = Bg, BorderBrush = Line, BorderThickness = new Thickness(1), Effect = Shadow(), Child = row,
        });
    }

    public override FrameworkElement Transcribing()
    {
        _dots.Clear(); _rec = null;
        var canvas = new Canvas { Width = 150, Height = 34, ClipToBounds = true };
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, Accent.R, Accent.G, Accent.B), 0));
        brush.GradientStops.Add(new GradientStop(Accent, 0.5));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, Accent.R, Accent.G, Accent.B), 1));
        _sweep = new Rectangle { Width = 60, Height = 34, Fill = brush, Opacity = 0.55 };
        canvas.Children.Add(_sweep);
        return new Border
        {
            Width = 150, Height = 34, CornerRadius = new CornerRadius(17), Background = Bg,
            BorderBrush = Line, BorderThickness = new Thickness(1), Effect = Shadow(),
            Clip = new RectangleGeometry(new Rect(0, 0, 150, 34), 17, 17), Child = canvas,
        };
    }

    public override void Animate(double t, double level)
    {
        double lift = 3 + 5 * OverlayLayout.BarScale(level);
        for (int i = 0; i < _dots.Count; i++)
        {
            double p = BubbleMath.Pulse(t, 0.9, -i * 0.08);
            ((TranslateTransform)_dots[i].RenderTransform).Y = -lift * p;
            _dots[i].Opacity = 0.45 + 0.55 * p;
        }
        if (_rec is not null) _rec.Opacity = 1 - 0.65 * BubbleMath.Pulse(t, 1.2);
        if (_sweep is not null) Canvas.SetLeft(_sweep, -72 + 252 * BubbleMath.Ripple(t, 1.3, 0));
    }
}

/// <summary>4 · Dot: a single coloured dot; an equalizer inside it while recording; an orbiting dot while transcribing.</summary>
internal sealed class DotSkin : BubbleSkin
{
    private Ellipse? _halo;
    private readonly List<Rectangle> _bars = new();
    private RotateTransform? _orbit;

    public DotSkin(Color accent) : base(accent) { }

    public override FrameworkElement Idle(bool elevated)
    {
        _bars.Clear(); _orbit = null;
        var c = elevated ? Amber : Accent;
        var g = new Grid { Width = 36, Height = 36, Background = Frozen(Color.FromArgb(0x01, 0, 0, 0)) };
        _halo = Circle(34, Frozen(Color.FromArgb(0x30, c.R, c.G, c.B)));
        var core = Circle(20, Frozen(c), Frozen(Color.FromArgb(0xD9, 0xFF, 0xFF, 0xFF)), 2);
        g.Children.Add(_halo);
        g.Children.Add(core);
        return g;
    }

    public override FrameworkElement Recording()
    {
        _halo = null; _bars.Clear(); _orbit = null;
        var g = new Grid { Width = 60, Height = 60 };
        var body = Circle(56, AccentBrush);
        body.Effect = Shadow();
        g.Children.Add(body);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var dark = Frozen(Color.FromRgb(0x0D, 0x11, 0x17));
        for (int i = 0; i < 5; i++) { var b = Bar(dark); b.Margin = new Thickness(1.5, 0, 1.5, 0); _bars.Add(b); row.Children.Add(b); }
        g.Children.Add(row);
        return Clickable(g);
    }

    public override FrameworkElement Transcribing()
    {
        _halo = null; _bars.Clear();
        var g = new Grid { Width = 64, Height = 64 };
        g.Children.Add(Circle(56, Frozen(Color.FromArgb(0xCC, 0x16, 0x19, 0x1E)), Frozen(Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF)), 2));
        var orbit = new Canvas { Width = 56, Height = 56, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var moon = Circle(8, AccentBrush);
        Canvas.SetLeft(moon, 24);
        Canvas.SetTop(moon, -4);
        orbit.Children.Add(moon);
        _orbit = new RotateTransform(0, 28, 28);
        orbit.RenderTransform = _orbit;
        g.Children.Add(orbit);
        g.Children.Add(Circle(10, AccentBrush));
        return g;
    }

    public override void Animate(double t, double level)
    {
        if (_halo is not null) _halo.Opacity = 0.25 + 0.75 * BubbleMath.Pulse(t, 2.6);
        if (_bars.Count > 0) SetBars(_bars, BubbleMath.Bars(t, level, _bars.Count, 6, 22));
        if (_orbit is not null) _orbit.Angle = t * 360 / 1.4 % 360;
    }
}

/// <summary>5 · Speech bubble in Dictate's colours: bars and running time while recording; typing dots while transcribing.</summary>
internal sealed class SpeechSkin : BubbleSkin
{
    private static readonly SolidColorBrush Base = Frozen(Color.FromRgb(0x4F, 0x57, 0x6D));
    private static readonly CornerRadius Tail48 = new(24, 24, 24, 6);
    private TranslateTransform? _bob;
    private readonly List<Rectangle> _bars = new();
    private readonly List<Ellipse> _dots = new();
    private TextBlock? _time;

    public SpeechSkin(Color accent) : base(accent) { }

    public override FrameworkElement Idle(bool elevated)
    {
        _bars.Clear(); _dots.Clear(); _time = null;
        _bob = new TranslateTransform();
        return new Border
        {
            Width = 48, Height = 48, CornerRadius = Tail48,
            Background = elevated ? Frozen(Amber) : AccentBrush, Effect = Shadow(),
            Child = Glyph(MicGlyph, 20, Brushes.White), RenderTransform = _bob,
        };
    }

    public override FrameworkElement Recording()
    {
        _bob = null; _dots.Clear(); _bars.Clear();
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        for (int i = 0; i < 5; i++) { var b = Bar(Brushes.White); _bars.Add(b); row.Children.Add(b); }
        _time = new TextBlock
        {
            Text = "0:00", Foreground = Brushes.White, FontSize = 13, FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
        };
        row.Children.Add(_time);
        return Clickable(new Border
        {
            Height = 56, CornerRadius = new CornerRadius(28, 28, 28, 8), Padding = new Thickness(22, 0, 22, 0),
            Background = AccentBrush, Effect = Shadow(), Child = row,
        });
    }

    public override FrameworkElement Transcribing()
    {
        _bob = null; _bars.Clear(); _time = null; _dots.Clear();
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        for (int i = 0; i < 3; i++)
        {
            var d = Circle(8, Brushes.White);
            d.Margin = new Thickness(3, 0, 3, 0);
            d.RenderTransform = new ScaleTransform(1, 1);
            _dots.Add(d);
            row.Children.Add(d);
        }
        return new Border { Height = 48, CornerRadius = Tail48, Padding = new Thickness(18, 0, 18, 0), Background = Base, Effect = Shadow(), Child = row };
    }

    public override void Animate(double t, double level)
    {
        if (_bob is not null) _bob.Y = -3 * BubbleMath.Pulse(t, 3);
        if (_bars.Count > 0) SetBars(_bars, BubbleMath.Bars(t, level, _bars.Count, 7, 24));
        if (_time is not null) _time.Text = BubbleMath.Elapsed(t);
        for (int i = 0; i < _dots.Count; i++)
        {
            double p = BubbleMath.Pulse(t, 1.2, -i * 0.17);
            var s = (ScaleTransform)_dots[i].RenderTransform;
            s.ScaleX = s.ScaleY = 0.8 + 0.2 * p;
            _dots[i].Opacity = 0.3 + 0.7 * p;
        }
    }
}

/// <summary>6 · Ring: a thin see-through ring; a red ring that follows the level while recording; a dashed ring turning while transcribing.</summary>
internal sealed class RingSkin : BubbleSkin
{
    private static readonly Color Rec = Color.FromRgb(0xFF, 0x5A, 0x5F);
    private ScaleTransform? _level;
    private RotateTransform? _spin;

    public RingSkin(Color accent) : base(accent) { }

    public override FrameworkElement Idle(bool elevated)
    {
        _level = null; _spin = null;
        return new Border
        {
            Width = 46, Height = 46, CornerRadius = new CornerRadius(23),
            BorderBrush = elevated ? Frozen(Amber) : Frozen(Color.FromArgb(0x8C, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(2),
            Background = Frozen(Color.FromArgb(0x99, 0x16, 0x1A, 0x1E)),
            Child = Glyph(MicGlyph, 18, elevated ? Frozen(Amber) : Ink),
        };
    }

    public override FrameworkElement Recording()
    {
        _spin = null;
        var g = new Grid { Width = 84, Height = 84, Background = Brushes.Transparent };
        var ring = Circle(66, null, Frozen(Rec), 4);
        _level = new ScaleTransform(1, 1);
        ring.RenderTransform = _level;
        var inner = Circle(50, Surface);
        inner.Effect = Shadow();
        var stop = new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(4), Background = Frozen(Rec) };
        g.Children.Add(ring);
        g.Children.Add(inner);
        g.Children.Add(stop);
        return Clickable(g);
    }

    public override FrameworkElement Transcribing()
    {
        _level = null;
        var g = new Grid { Width = 72, Height = 72 };
        var dashed = Circle(60, null, AccentBrush, 4);
        dashed.StrokeDashArray = new DoubleCollection { 2, 1.5 };
        _spin = new RotateTransform();
        dashed.RenderTransform = _spin;
        dashed.Opacity = 0.9;
        g.Children.Add(dashed);
        g.Children.Add(Circle(44, Surface));
        return g;
    }

    public override void Animate(double t, double level)
    {
        if (_level is not null) _level.ScaleX = _level.ScaleY = BubbleMath.LevelScale(level, 1.0, 1.14);
        if (_spin is not null) _spin.Angle = t * 360 / 1.6 % 360;
    }
}
