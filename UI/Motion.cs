using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Marevo.Core;
using static Marevo.UI.Hue;

namespace Marevo.UI;

/// <summary>Entradas das telas do monitor. Com as animações do Windows desligadas, tudo aparece no lugar.</summary>
static class Motion
{
    /// <summary>Movimento natural: parte devagar, acelera e freia.</summary>
    public static readonly IEasingFunction Natural = new SineEase { EasingMode = EasingMode.EaseInOut };

    /// <summary>Os itens sobem e aparecem um depois do outro.</summary>
    public static void Enter(IEnumerable<UIElement> items, double from = 18, int step = 55)
    {
        if (!Theme.Motion) return;
        var i = 0;
        foreach (var e in items)
        {
            var wait = TimeSpan.FromMilliseconds(Math.Min(i++ * step, 500));
            var move = new TranslateTransform(0, from);
            e.RenderTransform = move;
            e.Opacity = 0;
            move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(from, 0, TimeSpan.FromMilliseconds(700)) { BeginTime = wait, EasingFunction = Ui.Ease });
            var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(560)) { BeginTime = wait, EasingFunction = Natural };
            fade.Completed += (_, _) => { e.BeginAnimation(UIElement.OpacityProperty, null); e.Opacity = 1; };
            e.BeginAnimation(UIElement.OpacityProperty, fade);
        }
    }

    /// <summary>Troca de tela: a antiga some enquanto a nova aparece, deslizando do lado do botão escolhido.</summary>
    public static void Turn(Panel stage, FrameworkElement next, int side)
    {
        var old = stage.Children.Cast<FrameworkElement>().Where(e => e != next).ToList();
        if (!stage.Children.Contains(next)) stage.Children.Add(next);
        next.IsHitTestVisible = true;
        if (!Theme.Motion || side == 0) { foreach (var e in old) stage.Children.Remove(e); return; }
        foreach (var e in old)
        {
            e.IsHitTestVisible = false;
            var leave = new DoubleAnimation(e.Opacity, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = Natural, FillBehavior = FillBehavior.Stop };
            leave.Completed += (_, _) => { if (!e.IsHitTestVisible) stage.Children.Remove(e); };
            Slide(e, 0, -34 * side, 260);
            e.BeginAnimation(UIElement.OpacityProperty, leave);
        }
        Slide(next, 44 * side, 0, 620);
        next.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(560)) { EasingFunction = Natural, FillBehavior = FillBehavior.Stop });
        static void Slide(UIElement e, double from, double to, int ms)
        {
            var move = new TranslateTransform();
            e.RenderTransform = move;
            move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = Ui.Ease });
        }
    }

    public static void Go(UIElement e, DependencyProperty p, double to, int ms)
    {
        if (!Theme.Motion || !e.IsVisible || !Front(e)) { e.BeginAnimation(p, null); e.SetValue(p, to); return; }
        // Mesmo valor de antes: nada a redesenhar.
        if (Math.Abs((double)e.GetValue(p) - to) <= Math.Max(Math.Abs(to), 1) * .004) { e.BeginAnimation(p, null); e.SetValue(p, to); return; }
        var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(Math.Min(ms, 450))) { EasingFunction = Natural };
        e.BeginAnimation(p, Light(a));
    }

    /// <summary>Com a janela em segundo plano as telas trocam de valor sem animar.</summary>
    public static bool Front(DependencyObject e) => Window.GetWindow(e)?.IsActive != false;

    /// <summary>Para o que é redesenhado a cada quadro: 30 por segundo bastam para uma transição curta.</summary>
    public static T Light<T>(T a) where T : Timeline { Timeline.SetDesiredFrameRate(a, 30); return a; }

    /// <summary>Os gráficos deslizam só 6 pontos por segundo: 24 quadros já dão passos menores que um ponto.</summary>
    public static T Glide<T>(T a) where T : Timeline { Timeline.SetDesiredFrameRate(a, 24); return a; }

    /// <summary>Giro contínuo das ventoinhas: 30 quadros por segundo, para não pesar na placa de vídeo.</summary>
    public static T Smooth<T>(T a) where T : Timeline { Timeline.SetDesiredFrameRate(a, 30); return a; }

    public static FormattedText Write(Visual v, string text, double size, Brush color, bool bold = false) =>
        new(Marevo.Core.Loc.T(text), CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), size, color, VisualTreeHelper.GetDpi(v).PixelsPerDip);
}

/// <summary>
/// Gráfico que corre sem parar: a cada leitura o desenho é refeito uma vez, vira imagem
/// e a placa de vídeo o desliza até a leitura seguinte.
/// </summary>
abstract class Flow : FrameworkElement
{
    readonly ContainerVisual holder = new(), moving = new();
    readonly DrawingVisual plot = new() { CacheMode = new BitmapCache(1.5) }, mark = new();
    readonly TranslateTransform slide = new();
    readonly ScaleTransform stretch = new();
    Reading last;
    bool leaving;
    double scale = double.NaN;

    protected Flow()
    {
        moving.Transform = slide; plot.Transform = stretch;
        moving.Children.Add(plot); moving.Children.Add(mark);
        holder.Children.Add(moving);
        AddVisualChild(holder);
        SizeChanged += (_, _) => { holder.Clip = new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight)); Redraw(); };
    }

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => holder;

    /// <summary>Desenha tudo o que corre.</summary>
    protected abstract void Plot(DrawingContext d);
    /// <summary>Verdadeiro quando tudo o que aparece é igual: deslizar não mudaria nada.</summary>
    protected virtual bool Still => false;
    /// <summary>Trecho sem leitura, ou todo no mesmo valor (com folga de meio por cento).</summary>
    protected static bool Flat(double[] data, double top)
    {
        var seen = data.Where(v => !double.IsNaN(v)).ToArray();
        return seen.Length == 0 || (seen.Length == data.Length && seen.Max() - seen.Min() <= top * .005);
    }

    /// <summary>Marca sob o mouse; anda junto com o desenho.</summary>
    protected virtual void Mark(DrawingContext d) { }

    protected void Redraw()
    {
        if (leaving || ActualWidth < 1) return;
        using (var d = plot.RenderOpen()) Plot(d);
        Point();
    }
    protected void Point() { using var d = mark.RenderOpen(); if (!leaving) Mark(d); }

    /// <param name="step">Largura de uma leitura.</param>
    /// <param name="top">Valor no alto do gráfico: quando muda, a altura se ajusta aos poucos.</param>
    protected void Advance(double step, double top)
    {
        var fresh = last != Core.Monitor.Now;
        last = Core.Monitor.Now;
        Redraw();
        if (!Theme.Motion || !IsVisible || !Motion.Front(this) || Still) { scale = top; slide.BeginAnimation(TranslateTransform.XProperty, null); return; }
        if (fresh)
        {
            // Se a leitura chegou antes do fim do passo anterior, o que faltava entra neste.
            var from = Math.Min(step * 2, step + Math.Max(0, slide.X));
            slide.BeginAnimation(TranslateTransform.XProperty, Motion.Glide(new DoubleAnimation(from, 0, TimeSpan.FromMilliseconds(1040))));
        }
        if (!double.IsNaN(scale) && scale > 0 && Math.Abs(top / scale - 1) > .01)
        {
            stretch.CenterY = ActualHeight - 1;
            stretch.BeginAnimation(ScaleTransform.ScaleYProperty, Motion.Glide(new DoubleAnimation(Math.Clamp(top / scale, .1, 6), 1, TimeSpan.FromMilliseconds(900)) { EasingFunction = Motion.Natural }));
        }
        scale = top;
    }

    /// <summary>Outra medida no mesmo gráfico: a antiga some, a nova aparece.</summary>
    protected void Swap()
    {
        scale = double.NaN;
        stretch.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        if (!Theme.Motion || !IsVisible) return;
        leaving = true;
        Point();
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(240)) { EasingFunction = Motion.Natural };
        fade.Completed += (_, _) => { leaving = false; Redraw(); BeginAnimation(ShownProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(560)) { EasingFunction = Motion.Natural }); };
        BeginAnimation(ShownProperty, fade);
    }

    static readonly DependencyProperty ShownProperty = DependencyProperty.Register("PlotOpacity", typeof(double), typeof(Flow), new PropertyMetadata(1.0, (o, e) => ((Flow)o).plot.Opacity = (double)e.NewValue));
}

/// <summary>Termômetro em anel. A cor muda com os limites de cada peça, e a palavra embaixo diz o mesmo.</summary>
sealed class Ring : FrameworkElement
{
    static readonly DependencyProperty ValueProperty = DependencyProperty.Register("Value", typeof(double), typeof(Ring), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    double warm = 80, hot = 90;
    public Ring(double size) => Width = Height = size;
    public void Set(Sensor s) { (warm, hot) = (s.Warm, s.Hot); Motion.Go(this, ValueProperty, s.Value, 900); }

    protected override void OnRender(DrawingContext d)
    {
        double v = (double)GetValue(ValueProperty), r = Width / 2 - 9;
        var c = new Point(Width / 2, Height / 2);
        Brush color = v >= hot ? Red : v >= warm ? Hue.Power : Teal;
        Point At(double part, double radius) { var a = (135 + 270 * part) * Math.PI / 180; return new(c.X + radius * Math.Cos(a), c.Y + radius * Math.Sin(a)); }
        void Arc(double part, Brush b, double w)
        {
            var g = new StreamGeometry();
            using (var o = g.Open()) { o.BeginFigure(At(0, r), false, false); o.ArcTo(At(part, r), new Size(r, r), 0, part * 270 > 180, SweepDirection.Clockwise, true, false); }
            d.DrawGeometry(null, new Pen(b, w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, g);
        }
        Arc(1, Track, 9);
        var part = Math.Clamp(v / (hot + 15), .01, 1);
        d.PushOpacity(.16); Arc(part, color, 17); d.Pop(); // halo
        Arc(part, Shade(color, true), 9);
        d.DrawEllipse(Hue.Text, null, At(part, r), 2.6, 2.6);
        foreach (var limit in new[] { warm, hot }) d.DrawEllipse(Soft, null, At(limit / (hot + 15), r - 12), 1.6, 1.6);
        var number = Motion.Write(this, N(v), Width * .27, Hue.Text, true);
        var unit = Motion.Write(this, "°C", Width * .1, Soft);
        d.DrawText(number, new Point(c.X - number.Width / 2, c.Y - number.Height / 2 - 3));
        d.DrawText(unit, new Point(c.X - unit.Width / 2, c.Y + number.Height / 2 - 8));
    }
}

/// <summary>Cooler de gabinete: a moldura fica parada e o rotor gira na proporção da rotação medida.</summary>
sealed class Propeller : Grid
{
    /// <summary>Tudo no espaço de 100×100. O que não se move é desenhado uma vez só.</summary>
    sealed class Drawn : FrameworkElement
    {
        public Action<DrawingContext> Draw;
        protected override void OnRender(DrawingContext d) { d.PushTransform(new ScaleTransform(Width / 100, Height / 100)); Draw(d); d.Pop(); }
    }

    const int Blades = 9;
    static readonly Geometry blade = MakeBlade();
    readonly RotateTransform turn = new();
    readonly Drawn blur;
    readonly RotateTransform hue = new(); // o RGB gira devagar, à parte das pás
    readonly Drawn light;
    bool lit;
    double speed = -1;
    AnimationClock clock;
    int rpm;
    public int Rpm => rpm;

    static Color Rainbow(double part)
    {
        double C(double shift) { var k = (shift + part * 12) % 12; return .62 - .36 * Math.Max(-1, Math.Min(Math.Min(k - 3, 9 - k), 1)); }
        return Color.FromRgb((byte)(255 * C(0)), (byte)(255 * C(8)), (byte)(255 * C(4)));
    }

    static Geometry MakeBlade()
    {
        static Point At(double degrees, double r) { var a = degrees * Math.PI / 180; return new(50 + r * Math.Cos(a), 50 + r * Math.Sin(a)); }
        var g = new StreamGeometry();
        using (var o = g.Open())
        {
            // Pá curva: nasce estreita no cubo, varre para trás e termina larga perto da moldura.
            o.BeginFigure(At(0, 14), true, true);
            o.QuadraticBezierTo(At(4, 30), At(30, 41), true, true);
            o.ArcTo(At(58, 41), new Size(41, 41), 0, false, SweepDirection.Clockwise, true, true);
            o.QuadraticBezierTo(At(34, 28), At(32, 14), true, true);
        }
        g.Freeze();
        return g;
    }

    /// <param name="color">Nulo: luz de arco-íris, com cada pá de uma cor.</param>
    public Propeller(Brush color, double size = 92)
    {
        var rainbow = color == null;
        color ??= Hue.Calm;
        Width = Height = size;
        var tone = ((SolidColorBrush)color).Color;
        Brush Mix(double k, byte a = 255) { var b = new SolidColorBrush(Color.FromArgb(a, (byte)(tone.R * k), (byte)(tone.G * k), (byte)(tone.B * k))); b.Freeze(); return b; }
        var frame = new Drawn { Width = size, Height = size, Draw = d =>
        {
            d.DrawRoundedRectangle(Raised, new Pen(Edge, 1.5), new Rect(1, 1, 98, 98), 13, 13);
            foreach (var (x, y) in new[] { (11, 11), (89, 11), (11, 89), (89, 89) })
            {
                d.DrawEllipse(Card, new Pen(Edge, 1.5), new Point(x, y), 4.6, 4.6);
                d.DrawLine(new Pen(Calm, 1.2), new Point(x - 2, y - 2), new Point(x + 2, y + 2));
            }
            d.DrawEllipse(Card, null, new Point(50, 50), 46, 46);
            if (!rainbow)
            {
                d.DrawEllipse(null, new Pen(Mix(1, 50), 6), new Point(50, 50), 44.5, 44.5); // luz do anel
                d.DrawEllipse(null, new Pen(color, 1.8), new Point(50, 50), 44.5, 44.5);
            }
        } };
        // Rastro das pás: aparece com a velocidade.
        blur = new Drawn { Width = size, Height = size, Opacity = 0, Draw = d => { d.DrawEllipse(null, new Pen(Mix(.9, 70), 25), new Point(50, 50), 28.5, 28.5); } };
        var rotor = new Drawn { Width = size, Height = size, RenderTransformOrigin = new Point(.5, .5), RenderTransform = turn, Draw = d =>
        {
            Brush skin = new RadialGradientBrush(((SolidColorBrush)Mix(.5)).Color, tone) { MappingMode = BrushMappingMode.Absolute, Center = new Point(50, 50), GradientOrigin = new Point(50, 50), RadiusX = 42, RadiusY = 42 };
            // No arco-íris as pás são claras e deixam passar a luz que gira por baixo.
            if (rainbow) skin = new SolidColorBrush(Color.FromArgb(62, 255, 255, 255));
            skin.Freeze();
            var rim = rainbow ? new Pen(new SolidColorBrush(Color.FromArgb(150, 255, 255, 255)), .8) : new Pen(Mix(.35), .8);
            for (var i = 0; i < Blades; i++) { d.PushTransform(new RotateTransform(i * 360.0 / Blades, 50, 50)); d.DrawGeometry(skin, rim, blade); d.Pop(); }
            d.DrawEllipse(Raised, new Pen(Mix(.6), 1.5), new Point(50, 50), 15, 15);
            // Agulha da bússola no cubo: deixa o giro visível.
            d.DrawGeometry(Orange, null, Geometry.Parse("M50,39 L53.5,50 H46.5 Z"));
            d.DrawGeometry(Hue.Text, null, Geometry.Parse("M50,61 L53.5,50 H46.5 Z"));
        } };
        // As pás viram uma imagem: a placa de vídeo só a gira, sem redesenhar nada a cada quadro.
        rotor.CacheMode = new BitmapCache(2);
        Children.Add(frame);
        if (rainbow)
        {
            // Luz das pás e da borda na mesma camada: giram juntas e viram uma imagem só.
            light = new Drawn { Width = size, Height = size, RenderTransformOrigin = new Point(.5, .5), RenderTransform = hue, CacheMode = new BitmapCache(1.5), Draw = d =>
            {
                for (var i = 0; i < 36; i++)
                {
                    Point At(int k, double r) => new(50 + r * Math.Cos(k * Math.PI / 18), 50 + r * Math.Sin(k * Math.PI / 18));
                    var c = Rainbow(i / 36.0);
                    var wedge = new StreamGeometry();
                    using (var o = wedge.Open()) { o.BeginFigure(new Point(50, 50), true, true); o.LineTo(At(i, 42), false, false); o.ArcTo(At(i + 1, 42), new Size(42, 42), 0, false, SweepDirection.Clockwise, false, false); }
                    d.DrawGeometry(new SolidColorBrush(Color.FromArgb(120, c.R, c.G, c.B)), null, wedge);
                    d.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(60, c.R, c.G, c.B)), 6), At(i, 44.5), At(i + 1, 44.5));
                    d.DrawLine(new Pen(new SolidColorBrush(c), 2), At(i, 44.5), At(i + 1, 44.5));
                }
            } };
            Children.Add(light);
        }
        Children.Add(blur); Children.Add(rotor);
        IsVisibleChanged += (_, _) => { speed = -1; Set(rpm); }; // fora da vista não gasta nada
    }

    void Light(bool on)
    {
        if (light == null || on == lit) return;
        lit = on;
        if (!on) { hue.BeginAnimation(RotateTransform.AngleProperty, null); return; }
        var a = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(9)) { RepeatBehavior = RepeatBehavior.Forever };
        Timeline.SetDesiredFrameRate(a, 15);
        hue.BeginAnimation(RotateTransform.AngleProperty, a);
    }

    public void Set(int value)
    {
        rpm = value;
        // Proporcional à rotação real, para comparar as ventoinhas a olho. A 30 quadros, acima de 1,7 volta por segundo o olho veria as pás voltando.
        Light(value > 0 && IsVisible && Theme.Motion && Motion.Front(this));
        var next = value > 0 && IsVisible && Theme.Motion ? Math.Min(.5 + value / 1800.0, 1.7) : 0;
        if (Math.Abs(next - speed) < .04 * Math.Max(.2, speed)) return;
        speed = next;
        Motion.Go(blur, OpacityProperty, Math.Min(1, next / 1.7), 600);
        if (next < .01)
        {
            var angle = turn.Angle % 360;
            turn.ApplyAnimationClock(RotateTransform.AngleProperty, null);
            clock = null;
            turn.Angle = angle;
            return;
        }
        if (clock == null)
        {
            clock = Motion.Smooth(new DoubleAnimation(turn.Angle, turn.Angle + 360, TimeSpan.FromSeconds(1)) { RepeatBehavior = RepeatBehavior.Forever }).CreateClock();
            turn.ApplyAnimationClock(RotateTransform.AngleProperty, clock);
        }
        clock.Controller.SpeedRatio = next; // muda a velocidade sem recomeçar a volta
    }
}

/// <summary>Barra que cresce até o valor.</summary>
sealed class Grow : FrameworkElement
{
    static readonly DependencyProperty PartProperty = DependencyProperty.Register("Part", typeof(double), typeof(Grow), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    readonly Brush color;
    double target;
    public Grow(Brush color, double height = 8)
    {
        (this.color, Height) = (color, height);
        VerticalAlignment = VerticalAlignment.Center;
        IsVisibleChanged += (_, _) => { if (IsVisible) Motion.Go(this, PartProperty, target, 950); };
    }
    public double Value { set { target = double.IsNaN(value) ? 0 : Math.Clamp(value, 0, 1); if (IsVisible) Motion.Go(this, PartProperty, target, 950); } }
    protected override void OnRender(DrawingContext d)
    {
        var r = Height / 2;
        d.DrawRoundedRectangle(Track, null, new Rect(0, 0, ActualWidth, Height), r, r);
        var w = (double)GetValue(PartProperty) * ActualWidth;
        if (w > .5) d.DrawRoundedRectangle(Shade(color, true), null, new Rect(0, 0, Math.Max(Height, w), Height), r, r);
    }
}

/// <summary>Uma medida ao longo de horas ou dias. O gráfico se desenha da esquerda para a direita.</summary>
sealed class Period : FrameworkElement
{
    static readonly DependencyProperty DrawnProperty = DependencyProperty.Register("Drawn", typeof(double), typeof(Period), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));
    double[] data = Array.Empty<double>();
    DateTime from, to;
    Brush color = Hue.Cpu;
    double top = 1;
    Func<double, string> text = v => N(v);
    double? hover;
    public Period() { Height = 220; Focusable = false; }

    public void Set(double[] values, DateTime from, DateTime to, Brush color, double? max, Func<double, string> text)
    {
        (data, this.from, this.to, this.color, this.text) = (values, from, to, color, text);
        top = max ?? Math.Max(1, data.Where(v => !double.IsNaN(v)).DefaultIfEmpty(1).Max() * 1.15);
        SetValue(DrawnProperty, 0.0);
        if (!Theme.Motion) { BeginAnimation(DrawnProperty, null); SetValue(DrawnProperty, 1.0); }
        else BeginAnimation(DrawnProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(1400)) { EasingFunction = Motion.Natural });
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e) { hover = e.GetPosition(this).X; InvalidateVisual(); }
    protected override void OnMouseLeave(MouseEventArgs e) { hover = null; InvalidateVisual(); }

    protected override void OnRender(DrawingContext d)
    {
        double w = ActualWidth, h = ActualHeight - 20;
        if (w < 40 || data.Length < 2) return;
        d.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, ActualHeight));
        var line = new Pen(Edge, 1);
        foreach (var part in new[] { 0, .5, 1 })
        {
            var y = Math.Round(1 + (h - 2) * (1 - part)) + .5;
            d.DrawLine(line, new Point(0, y), new Point(w, y));
            if (part > 0) d.DrawText(Motion.Write(this, text(top * part), 11, Soft), new Point(2, y + 1));
        }
        var days = (to - from).TotalDays;
        for (var i = 0; i <= 4; i++)
        {
            var t = Motion.Write(this, (from + (to - from) * (i / 4.0)).ToString(days > 1.5 ? "dd/MM" : "HH:mm"), 11, Soft);
            d.DrawText(t, new Point(Math.Clamp(w * i / 4 - t.Width / 2, 0, w - t.Width), h + 3));
        }
        double X(int i) => w * (i + .5) / data.Length;
        double Y(double v) => h - 1 - Math.Clamp(v / top, 0, 1) * (h - 4);
        var stroke = new StreamGeometry(); var fill = new StreamGeometry();
        var alone = new List<Point>();
        using (var s = stroke.Open())
        using (var f = fill.Open())
            for (var i = 0; i < data.Length; i++)
            {
                if (double.IsNaN(data[i])) continue;
                var start = i;
                while (i + 1 < data.Length && !double.IsNaN(data[i + 1])) i++;
                if (start == i) { alone.Add(new(X(i), Y(data[i]))); continue; }
                s.BeginFigure(new(X(start), Y(data[start])), false, false);
                f.BeginFigure(new(X(start), h), true, true);
                for (var k = start; k <= i; k++) { var p = new Point(X(k), Y(data[k])); if (k > start) s.LineTo(p, true, true); f.LineTo(p, false, false); }
                f.LineTo(new(X(i), h), false, false);
            }
        d.PushClip(new RectangleGeometry(new Rect(0, 0, w * (double)GetValue(DrawnProperty), ActualHeight)));
        if (Paint.Style != "line") d.DrawGeometry(Fade(color, .55, .02), null, fill);
        d.DrawGeometry(null, new Pen(color, 2) { LineJoin = PenLineJoin.Round }, stroke);
        foreach (var p in alone) d.DrawEllipse(color, null, p, 2.5, 2.5);
        d.Pop();
        if (hover is not { } x) return;
        var at = Math.Clamp((int)(x / w * data.Length), 0, data.Length - 1);
        var when = (from + (to - from) * ((at + .5) / data.Length)).ToString(days > 1.5 ? "dd/MM HH:mm" : "HH:mm");
        var tip = Motion.Write(this, double.IsNaN(data[at]) ? when + Marevo.Core.Loc.T("  sem gravação") : $"{when}  {text(data[at])}", 12, Hue.Text);
        d.DrawLine(new Pen(Calm, 1), new(X(at), 0), new(X(at), h));
        if (!double.IsNaN(data[at])) d.DrawEllipse(color, new Pen(Card, 2), new(X(at), Y(data[at])), 5, 5);
        var left = Math.Clamp(X(at) - tip.Width / 2 - 8, 0, Math.Max(0, w - tip.Width - 16));
        d.DrawRoundedRectangle(Raised, new Pen(Edge, 1), new Rect(left, 2, tip.Width + 16, tip.Height + 8), 8, 8);
        d.DrawText(tip, new Point(left + 8, 6));
    }
}

/// <summary>Quando o computador foi usado: uma linha por dia, uma coluna por hora. Mais claro, mais uso.</summary>
sealed class Activity : FrameworkElement
{
    static readonly DependencyProperty DrawnProperty = DependencyProperty.Register("Drawn", typeof(double), typeof(Activity), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));
    double[,] minutes = new double[7, 24];
    int seen = -1;
    public Activity() { Height = 7 * 22 + 18; ToolTip = new ToolTip(); ToolTipService.SetInitialShowDelay(this, 0); }

    public void Set(List<Minute> data)
    {
        minutes = new double[7, 24];
        foreach (var m in data) { var back = (DateTime.Today - m.Time.Date).Days; if (back is >= 0 and < 7) minutes[6 - back, m.Time.Hour] += m.Used / 60; }
        if (Theme.Motion) BeginAnimation(DrawnProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(1000)));
        InvalidateVisual();
    }

    double Cell => (ActualWidth - 44) / 24;
    protected override void OnMouseMove(MouseEventArgs e)
    {
        var p = e.GetPosition(this);
        int row = (int)(p.Y / 22), col = (int)((p.X - 44) / Cell), id = row * 24 + col;
        if (row is < 0 or > 6 || col is < 0 or > 23 || p.X < 44 || id == seen) return;
        seen = id;
        var tip = (ToolTip)ToolTip;
        tip.Content = Marevo.Core.Loc.F("{0}, {1}h: {2} min de uso", DateTime.Today.AddDays(row - 6).ToString("dddd", Marevo.Core.Loc.Culture), col, N(Math.Min(60, minutes[row, col])));
    }

    protected override void OnRender(DrawingContext d)
    {
        var drawn = (double)GetValue(DrawnProperty);
        d.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
        for (var r = 0; r < 7; r++)
        {
            d.DrawText(Motion.Write(this, r == 6 ? "hoje" : DateTime.Today.AddDays(r - 6).ToString("ddd", Marevo.Core.Loc.Culture).TrimEnd('.'), 11, Soft), new Point(0, r * 22 + 3));
            for (var c = 0; c < 24; c++)
            {
                var show = Math.Clamp(drawn * 2 - (r + c) / 31.0, 0, 1);
                if (show <= 0) continue;
                var box = new Rect(44 + c * Cell + 1, r * 22 + 1, Math.Max(1, Cell - 2), 20);
                d.DrawRoundedRectangle(Faint, null, box, 4, 4);
                var part = Math.Min(1, minutes[r, c] / 60);
                if (part <= 0) continue;
                d.PushOpacity((.25 + .75 * part) * show); d.DrawRoundedRectangle(Hue.Cpu, null, box, 4, 4); d.Pop();
            }
        }
        for (var c = 0; c < 24; c += 3) d.DrawText(Motion.Write(this, c + "h", 11, Soft), new Point(44 + c * Cell, 7 * 22 + 2));
    }
}
