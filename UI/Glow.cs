using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Marevo.UI;

/// <summary>
/// Manchas de cor que sobem da base até o meio e se movem bem devagar, como na faixa da página inicial.
/// Cada mancha é uma imagem pequena em cache, só deslocada pela placa de vídeo, a 8 quadros por segundo.
/// </summary>
public sealed class Glow : FrameworkElement
{
    readonly VisualCollection spots;
    readonly List<(DrawingVisual Visual, double X, double Width, double Height, string Color, int Seconds)> layout = new();

    public Glow()
    {
        spots = new VisualCollection(this);
        IsHitTestVisible = false;
        ClipToBounds = true;
        foreach (var (x, w, h, color, seconds) in new[] { (.02, .62, .56, "#00868B", 17), (.34, .56, .46, "#6667AB", 23), (.62, .6, .52, "#1F6FB2", 19), (.9, .5, .42, "#FF7F6E", 29) })
        {
            var v = new DrawingVisual { CacheMode = new BitmapCache(.25) };
            spots.Add(v);
            layout.Add((v, x, w, h, color, seconds));
        }
        SizeChanged += (_, _) => Lay();
        IsVisibleChanged += (_, _) => Lay();
        // Janela em segundo plano: o fundo fica parado e não custa nada.
        EventHandler turn = (_, _) => Lay();
        Window host = null;
        Loaded += (_, _) => { host = Window.GetWindow(this); if (host != null) { host.Activated += turn; host.Deactivated += turn; } Lay(); };
        Unloaded += (_, _) => { if (host != null) { host.Activated -= turn; host.Deactivated -= turn; } host = null; };
    }

    protected override int VisualChildrenCount => spots.Count;
    protected override Visual GetVisualChild(int index) => spots[index];

    void Lay()
    {
        double w = ActualWidth, h = ActualHeight;
        foreach (var (visual, x, width, height, hex, seconds) in layout)
        {
            var move = new TranslateTransform();
            visual.Transform = move;
            if (!IsVisible || w < 1 || h < 1) continue; // parado e sem custo fora da vista
            var color = (Color)ColorConverter.ConvertFromString(hex);
            var brush = new RadialGradientBrush(Color.FromArgb(0x52, color.R, color.G, color.B), Color.FromArgb(0, color.R, color.G, color.B));
            using (var d = visual.RenderOpen()) d.DrawEllipse(brush, null, new Point(x * w, h), width * w / 2, height * h);
            if (!Theme.Motion || !Motion.Front(this)) continue;
            void Drift(DependencyProperty p, double reach, double time)
            {
                var a = new DoubleAnimation(-reach, reach, TimeSpan.FromSeconds(time)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = Motion.Natural };
                Timeline.SetDesiredFrameRate(a, 8);
                move.BeginAnimation(p, a);
            }
            Drift(TranslateTransform.XProperty, w * .09, seconds);
        }
    }
}
