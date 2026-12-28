using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Marevo.Core;
using Monitor = Marevo.Core.Monitor;

namespace Marevo.UI;

/// <summary>Cores do monitor: cada medida tem a sua, em todas as telas.</summary>
static class Hue
{
    public static readonly SolidColorBrush Teal = B("#3FC1B4"), Red = B("#FF6B5E"), Orange = B("#FF7F6E");
    // As cores das medidas podem ser trocadas em Ajustes, Desempenho.
    public static readonly (string Key, string Name, string Default, SolidColorBrush Brush)[] Measures =
    {
        ("cpu", "Processador", "#3F8FD6", N("#3F8FD6")), ("gpu", "Placa de vídeo", "#9384E0", N("#9384E0")), ("memory", "Memória", "#66A636", N("#66A636")),
        ("fps", "Quadros por segundo", "#E0678F", N("#E0678F")), ("power", "Energia", "#C98F1E", N("#C98F1E")),
    };
    public static SolidColorBrush Cpu => Measures[0].Brush;
    public static SolidColorBrush Gpu => Measures[1].Brush;
    public static SolidColorBrush Memory => Measures[2].Brush;
    public static SolidColorBrush Fps => Measures[3].Brush;
    public static SolidColorBrush Power => Measures[4].Brush;

    public static void Colorize()
    {
        foreach (var m in Measures)
            m.Brush.Color = (Color)ColorConverter.ConvertFromString(Marevo.Core.Data.Settings.ChartColors.GetValueOrDefault(m.Key) ?? m.Default);
    }

    // Os neutros mudam de cor com o tema: quem já desenhou com eles acompanha sozinho.
    public static readonly SolidColorBrush MemoryDim = N("#35541F"), Faint = N("#1C272E"), Calm = N("#A2B0B6"), Text = N("#F1F6F6"), Soft = N("#B0BEC4"),
        Track = N("#2B3840"), Card = N("#111A20"), Raised = N("#212D35"), Edge = N("#34434C");

    public static void Apply(bool dark)
    {
        foreach (var (brush, night, day) in new[] { (MemoryDim, "#35541F", "#B9D9A2"), (Faint, "#1C272E", "#D9E2E5"), (Calm, "#A2B0B6", "#52636B"),
            (Text, "#F1F6F6", "#14222A"), (Soft, "#B0BEC4", "#42535B"), (Track, "#2B3840", "#D3DDE0"), (Card, "#111A20", "#EEF4F4"),
            (Raised, "#212D35", "#FFFFFF"), (Edge, "#34434C", "#B9C8CC") })
            brush.Color = (Color)ColorConverter.ConvertFromString(dark ? night : day);
        Colorize();
    }

    static SolidColorBrush N(string hex) => new((Color)ColorConverter.ConvertFromString(hex));
    static readonly Dictionary<(Color, double, double, bool), Brush> shades = new();
    /// <summary>Degradê de uma cor: mais clara numa ponta, mais funda na outra.</summary>
    public static Brush Shade(Brush color, bool across = false) => Blend(color, 1, 1, across);
    /// <summary>A mesma cor sumindo de cima para baixo.</summary>
    public static Brush Fade(Brush color, double top, double bottom) => Blend(color, top, bottom, false);
    static Brush Blend(Brush color, double top, double bottom, bool across)
    {
        if (color is not SolidColorBrush { Color: var c }) return color;
        if (shades.TryGetValue((c, top, bottom, across), out var made)) return made;
        Color first = c, last = c;
        if (top == 1 && bottom == 1)
        {
            first = Color.FromRgb((byte)(c.R + (255 - c.R) * .42), (byte)(c.G + (255 - c.G) * .42), (byte)(c.B + (255 - c.B) * .42));
            last = Color.FromRgb((byte)(c.R * .66), (byte)(c.G * .66), (byte)(c.B * .66));
            if (across) (first, last) = (last, first);
        }
        else { first.A = (byte)(255 * top); last.A = (byte)(255 * bottom); }
        var brush = new LinearGradientBrush(first, last, across ? new Point(0, 0) : new Point(0, 0), across ? new Point(1, 0) : new Point(0, 1));
        brush.Freeze();
        return shades[(c, top, bottom, across)] = brush;
    }
    static SolidColorBrush B(string hex) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); b.Freeze(); return b; }

    static readonly CultureInfo pt = CultureInfo.GetCultureInfo("pt-BR");
    public static string N(double v, int digits = 0) => double.IsNaN(v) ? "—" : v.ToString("N" + digits, pt);
    /// <summary>Valor e unidade de uma quantidade em bytes.</summary>
    public static (string Value, string Unit) Size(double bytes)
    {
        if (double.IsNaN(bytes)) return ("—", "");
        if (bytes >= 1L << 30) return (N(bytes / (1L << 30), 1), "GB");
        if (bytes >= 1 << 20) return (N(bytes / (1 << 20), bytes < 10 << 20 ? 1 : 0), "MB");
        return (N(bytes / 1024), "KB");
    }
    public static string SizeText(double bytes) { var (v, u) = Size(bytes); return v + " " + u; }

    /// <summary>Botão sem moldura: só reage ao mouse e ao teclado.</summary>
    public static Button Flat(UIElement content, string name, Action click)
    {
        var b = new Button { Content = content, Template = template, Cursor = Cursors.Hand, FocusVisualStyle = null, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        System.Windows.Automation.AutomationProperties.SetName(b, name);
        b.Click += (_, _) => click();
        return b;
    }
    static readonly ControlTemplate template = (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>
          <Grid>
            <Border x:Name='glass' CornerRadius='10' BorderThickness='1' Opacity='0' IsHitTestVisible='False' Background='{DynamicResource GlassFill}' BorderBrush='{DynamicResource GlassRim}'/>
            <Border x:Name='b' Background='Transparent' CornerRadius='10' Padding='5,4' BorderThickness='1.5' BorderBrush='Transparent'><ContentPresenter/></Border>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'>
              <Trigger.EnterActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName='glass' Storyboard.TargetProperty='Opacity' To='1' Duration='0:0:0.18'/></Storyboard></BeginStoryboard></Trigger.EnterActions>
              <Trigger.ExitActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName='glass' Storyboard.TargetProperty='Opacity' To='0' Duration='0:0:0.35'/></Storyboard></BeginStoryboard></Trigger.ExitActions>
            </Trigger>
            <Trigger Property='Tag' Value='on'><Setter TargetName='b' Property='Background' Value='{DynamicResource Hover}'/></Trigger>
            <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#3FC1B4'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);
}

/// <summary>Símbolo redondo; o arco em volta mostra a fração de uso.</summary>
sealed class Dial : FrameworkElement
{
    Geometry icon;
    public string Glyph { set { icon = Geometry.Parse(value); InvalidateVisual(); } }
    public Brush Color;
    public ImageSource Image;
    static readonly DependencyProperty ShownProperty = DependencyProperty.Register("Shown", typeof(double), typeof(Dial), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    double target = double.NaN;
    public double Value { get => target; set { if (target.Equals(value)) return; target = value; Motion.Go(this, ShownProperty, double.IsNaN(value) ? 0 : value, 950); } }

    public Dial(string glyph, Brush color, double size = 28)
    {
        icon = Geometry.Parse(glyph);
        Color = color;
        Width = Height = size;
        VerticalAlignment = VerticalAlignment.Center;
    }

    protected override void OnRender(DrawingContext d)
    {
        double s = Width, r = s / 2 - 1.5;
        var c = new Point(s / 2, s / 2);
        d.DrawEllipse(Hue.Raised, new Pen(Hue.Edge, 2.4), c, r, r);
        if (Image != null) { var w = s * .54; d.DrawImage(Image, new Rect((s - w) / 2, (s - w) / 2, w, w)); }
        else
        {
            var k = s * .56 / 24;
            d.PushTransform(new MatrixTransform(k, 0, 0, k, s * .22, s * .22));
            d.DrawGeometry(null, new Pen(Color, 2.1) { StartLineCap = PenLineCap.Square, EndLineCap = PenLineCap.Square, LineJoin = PenLineJoin.Miter, MiterLimit = 3 }, icon);
            d.Pop();
        }
        var value = (double)GetValue(ShownProperty);
        if (value < .004) return;
        var pen = new Pen(Color, 2.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        if (value >= .996) { d.DrawEllipse(null, pen, c, r, r); return; }
        var a = value * Math.PI * 2;
        var g = new StreamGeometry();
        using (var o = g.Open())
        {
            o.BeginFigure(new Point(c.X, c.Y - r), false, false);
            o.ArcTo(new Point(c.X + r * Math.Sin(a), c.Y - r * Math.Cos(a)), new Size(r, r), 0, value > .5, SweepDirection.Clockwise, true, false);
        }
        d.DrawGeometry(null, pen, g);
    }
}

/// <summary>Colunas que deslizam até a nova leitura. O traço claro é uma segunda medida (frequência).</summary>
sealed class Columns : FrameworkElement
{
    static readonly DependencyProperty PhaseProperty = DependencyProperty.Register("Phase", typeof(double), typeof(Columns), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));
    double[] from = Array.Empty<double>(), to = Array.Empty<double>(), tickFrom = Array.Empty<double>(), tickTo = Array.Empty<double>();
    readonly Brush color;
    readonly int group;

    public Columns(Brush color, int group = 1) { this.color = color; this.group = group; MinHeight = 60; }

    /// <summary>Frações de 0 a 1.</summary>
    public void Set(double[] values, double[] ticks)
    {
        // Barras paradas no mesmo lugar não precisam de quadros novos.
        bool Same(double[] a, double[] b) => a.Length == b.Length && a.Zip(b).All(x => Math.Abs(x.First - x.Second) < .006 || (double.IsNaN(x.First) && double.IsNaN(x.Second)));
        if (Same(to, values) && Same(tickTo, ticks)) return;
        var p = (double)GetValue(PhaseProperty);
        double[] At(double[] a, double[] b, double[] next) => a.Length == next.Length ? a.Select((v, i) => v + (b[i] - v) * p).ToArray() : next;
        (from, tickFrom) = (At(from, to, values), At(tickFrom, tickTo, ticks));
        (to, tickTo) = (values, ticks);
        if (!Theme.Motion || !Motion.Front(this)) { BeginAnimation(PhaseProperty, null); SetValue(PhaseProperty, 1.0); InvalidateVisual(); return; }
        var a = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(450)) { EasingFunction = Motion.Natural };
        BeginAnimation(PhaseProperty, Motion.Light(a));
    }

    protected override void OnRender(DrawingContext d)
    {
        if (to.Length == 0 || ActualWidth < 4) return;
        var p = (double)GetValue(PhaseProperty);
        double small = to.Length > 24 ? 2 : 3, wide = group > 1 ? 9 : small, h = ActualHeight;
        var gaps = 0.0;
        for (int i = 1; i < to.Length; i++) gaps += i % group == 0 ? wide : small;
        var w = Math.Max(1, (ActualWidth - gaps) / to.Length);
        var radius = Math.Min(6, w / 2.4);
        double x = 0;
        for (int i = 0; i < to.Length; i++)
        {
            if (i > 0) x += i % group == 0 ? wide : small;
            var box = new Rect(x, 0, w, h);
            d.DrawRoundedRectangle(Hue.Track, null, box, radius, radius);
            var v = Math.Clamp(from[i] + (to[i] - from[i]) * p, 0, 1) * h;
            if (v > .5)
            {
                d.PushClip(new RectangleGeometry(box, radius, radius));
                d.DrawRoundedRectangle(Hue.Shade(color), null, new Rect(x, h - v, w, v + radius), radius, radius);
                d.Pop();
            }
            if (i < tickTo.Length && !double.IsNaN(tickTo[i]))
            {
                var t = h - Math.Clamp(tickFrom[i] + (tickTo[i] - tickFrom[i]) * p, .01, .99) * h;
                d.DrawRectangle(Hue.Text, null, new Rect(x + w * .15, t - 1, w * .7, 2));
            }
            x += w;
        }
    }
}

/// <summary>Os últimos dois minutos de uma medida, com leitura do valor sob o mouse.</summary>
sealed class Trace : Flow
{
    double[] data = Array.Empty<double>();
    Brush color = Hue.Cpu;
    double top = 100;
    double? hover;
    public Action<int?> Hovered; // segundos atrás

    public Trace() => Height = 84;

    object kind;

    /// <param name="what">Qual medida é; ao trocar, o gráfico passa de uma para a outra com um fade.</param>
    public void Set(IEnumerable<double> values, Brush brush, double? max, object what = null)
    {
        if (!Equals(kind, what)) { if (kind != null) Swap(); kind = what; }
        data = values?.ToArray() ?? Array.Empty<double>();
        color = brush;
        top = max ?? Math.Max(1e-6, data.Where(v => !double.IsNaN(v)).DefaultIfEmpty(1).Max() * 1.15);
        Advance(Step, top);
    }

    protected override void OnMouseMove(MouseEventArgs e) { hover = e.GetPosition(this).X; Point(); Hovered?.Invoke(Ago()); }
    protected override void OnMouseLeave(MouseEventArgs e) { hover = null; Point(); Hovered?.Invoke(null); }
    public int? Seconds => Ago();
    double Step => ActualWidth / (Monitor.Span - 1);
    int? Ago()
    {
        if (hover is not { } x || Step <= 0) return null;
        var ago = (int)Math.Round((ActualWidth - x) / Step);
        return ago >= 0 && ago < data.Length ? ago : null;
    }

    protected override void OnRender(DrawingContext d)
    {
        double w = ActualWidth, h = ActualHeight;
        d.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        var line = new Pen(Hue.Edge, 1);
        d.DrawLine(line, new Point(0, h - .5), new Point(w, h - .5));
        d.DrawLine(line, new Point(0, h / 2), new Point(w, h / 2));
    }

    double X(int i) => ActualWidth - (data.Length - 1 - i) * Step;
    double Y(double v) => ActualHeight - 1 - Math.Clamp(v / top, 0, 1) * (ActualHeight - 5);

    protected override bool Still => Flat(data, top);

    protected override void Plot(DrawingContext d)
    {
        var values = data.Select(v => v / top).ToArray();
        Paint.Series(d, values, X(0), Step, ActualHeight - 1, ActualHeight - 5, color, Paint.Style);
    }

    protected override void Mark(DrawingContext d)
    {
        var h = ActualHeight;
        if (Ago() is not { } ago || double.IsNaN(data[^(ago + 1)])) return;
        var at = new Point(X(data.Length - 1 - ago), Y(data[^(ago + 1)]));
        d.DrawLine(new Pen(Hue.Calm, 1), new Point(at.X, 0), new Point(at.X, h));
        d.DrawEllipse(color, new Pen(Hue.Card, 2), at, 5, 5);
    }
}

/// <summary>Barra fina em partes, sobre um trilho.</summary>
sealed class Bar : FrameworkElement
{
    (double Part, Brush Color)[] parts = Array.Empty<(double, Brush)>();
    public Bar() => Height = 7;
    public void Set(params (double, Brush)[] p) { parts = p; InvalidateVisual(); }
    protected override void OnRender(DrawingContext d)
    {
        var all = new Rect(0, 0, ActualWidth, Height);
        d.PushClip(new RectangleGeometry(all, 3.5, 3.5));
        d.DrawRectangle(Hue.Track, null, all);
        double x = 0;
        foreach (var (part, color) in parts)
        {
            var w = Math.Max(0, part * ActualWidth);
            d.DrawRectangle(Hue.Shade(color, true), null, new Rect(x, 0, Math.Max(0, w - 2), Height));
            x += w;
        }
        d.Pop();
    }
}
