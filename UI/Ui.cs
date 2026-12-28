using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Shell;

namespace Marevo.UI;

/// <summary>Ícones próprios (grade 24×24, traço) e construtores de controles.</summary>
public static class Ui
{
    public const string Back = "M15,5 L8,12 L15,19";
    public const string Forward = "M9,5 L16,12 L9,19";
    public const string Reload = "M18.5,14.5 A7,7 0 1 1 17,7.1 M18,3.5 V8.5 H13";
    public const string Close = "M5.5,5.5 L18.5,18.5 M18.5,5.5 L5.5,18.5";
    public const string Plus = "M12,5 L12,19 M5,12 L19,12";
    public const string Sidebar = "M3,5 H21 V19 H3 Z M9,5 V19";
    public const string Grid = "M4,4 H10 V10 H4 Z M14,4 H20 V10 H14 Z M4,14 H10 V20 H4 Z M14,14 H20 V20 H14 Z";
    public const string Share = "M12,4 V15 M7.5,8 L12,3.5 L16.5,8 M8,11 H5 V21 H19 V11 H16";
    public const string Download = "M12,4 V15 M6.5,10.5 L12,16 L17.5,10.5 M5,20.5 H19";
    public const string Shield = "M12,3 L19.5,6 V12 L16.5,17.5 L12,21 L7.5,17.5 L4.5,12 V6 Z";
    public const string Reader = "M5,5 H19 M5,9.7 H19 M5,14.4 H19 M5,19 H12";
    public const string More = "M4.9,12 H5.1 M11.9,12 H12.1 M18.9,12 H19.1";
    public const string Sound = "M3.5,9 H7.5 L12.5,5 V19 L7.5,15 H3.5 Z M16.5,8.5 L19.5,12 L16.5,15.5";
    public const string Muted = "M3.5,9 H7.5 L12.5,5 V19 L7.5,15 H3.5 Z M16.5,9.5 L21,14.5 M21,9.5 L16.5,14.5";
    public const string Gear = "M9.5,3.5 H14.5 L15.3,6.4 L18.2,5.6 L20.7,9.9 L18.6,12 L20.7,14.1 L18.2,18.4 L15.3,17.6 L14.5,20.5 H9.5 L8.7,17.6 L5.8,18.4 L3.3,14.1 L5.4,12 L3.3,9.9 L5.8,5.6 L8.7,6.4 Z M12,9.5 L14.5,12 L12,14.5 L9.5,12 Z";
    public const string Tabs = "M4,8.5 H15.5 V20 H4 Z M8.5,4 H20 V15.5";
    public const string Pen = "M4,20 L5,15 L15.5,4.5 L19.5,8.5 L9,19 Z M13,7 L17,11";
    public const string Key = "M3.5,12 L7.5,8 L11.5,12 L7.5,16 Z M11.5,12 H20.5 V16 M16.5,12 V15";
    public const string Search = "M10.5,4 A6.5,6.5 0 1 1 10.4,4 Z M15.5,15.5 L20.5,20.5";
    public const string Lock = "M5.5,11 H18.5 V20 H5.5 Z M8.5,11 V6.5 L10.5,4.5 H13.5 L15.5,6.5 V11";
    public const string Hand = "M7,13 V6.5 M10.5,12 V4 M14,12 V4.5 M17.5,13 V7 M7,12 V17 L10,20.5 H14.5 L17.5,17 V12";
    public const string Globe = "M12,3 A9,9 0 1 1 11.9,3 Z M3,12 H21 M12,3 L8,8 V16 L12,21 L16,16 V8 Z";
    public const string Person = "M12,3.5 L16,7.5 L12,11.5 L8,7.5 Z M4.5,20.5 V18 L8,15 H16 L19.5,18 V20.5";
    public const string Puzzle = "M4.5,8 H8.5 V4 H14 V8 H18 V11.5 H21 V17 H18 V20.5 H4.5 Z";
    public const string Sliders = "M4,7 H20 M4,17 H20 M9,4.5 V9.5 M15,14.5 V19.5";
    public const string Star = "M12,3 L14.7,9 L21,9.6 L16.3,14 L17.7,20.5 L12,17 L6.3,20.5 L7.7,14 L3,9.6 L9.3,9 Z";

    public const string Clock = "M12,3.5 A8.5,8.5 0 1 1 11.9,3.5 Z M12,7.5 V12.5 H16";
    public const string Home = "M3.5,11.5 L12,4 L20.5,11.5 M6,10.5 V20 H18 V10.5";
    public const string Chevron = "M6,9.5 L12,15.5 L18,9.5";
    public const string UpDown = "M7.5,9.5 L12,5 L16.5,9.5 M7.5,14.5 L12,19 L16.5,14.5";
    public const string Frame = "M3,5 H21 V19 H3 Z M3,9.5 H21";
    public const string Undo = "M8,4.5 L4,8.5 L8,12.5 M4.5,8.5 H16 L19,11.5 V15.5 L16,18.5 H9";
    public const string ZoomIn = "M10.5,4 A6.5,6.5 0 1 1 10.4,4 Z M15.5,15.5 L20.5,20.5 M10.5,8.2 V12.8 M8.2,10.5 H12.8";
    public const string ZoomOut = "M10.5,4 A6.5,6.5 0 1 1 10.4,4 Z M15.5,15.5 L20.5,20.5 M8.2,10.5 H12.8";
    public const string Print = "M7,8 V4 H17 V8 M7,17 H4 V8 H20 V17 H17 M7.5,13.5 H16.5 V20 H7.5 Z";
    public const string Expand = "M13.5,4 H20 V10.5 M10.5,20 H4 V13.5 M20,4 L14,10 M4,20 L10,14";
    public const string Code = "M8,7 L3,12 L8,17 M16,7 L21,12 L16,17 M13.5,5 L10.5,19";
    public const string Copy = "M9,9 H20 V20 H9 Z M15,4 H4 V15";
    public const string Mail = "M3,5.5 H21 V18.5 H3 Z M3.5,6.5 L12,13 L20.5,6.5";
    public const string Trash = "M4.5,7 H19.5 M9,6.5 V3.5 H15 V6.5 M6.5,7 L7.5,20.5 H16.5 L17.5,7";
    public const string Pin = "M8.5,4 H15.5 V10.5 L18,13.5 H6 L8.5,10.5 Z M12,14 V20.5";
    public const string Scissors = "M6.5,15 L9.5,18 L6.5,21 L3.5,18 Z M17.5,15 L20.5,18 L17.5,21 L14.5,18 Z M8.5,16.5 L16,4 M15.5,16.5 L8,4";

    public const string Activity = "M3,12 H7 L10,5 L14,19 L17,12 H21";
    public const string Cpu = "M6,6 H18 V18 H6 Z M10.5,10.5 H13.5 V13.5 H10.5 Z M9,3 V5 M15,3 V5 M9,19 V21 M15,19 V21 M3,9 H5 M3,15 H5 M19,9 H21 M19,15 H21";
    public const string Memory = "M3.5,7.5 H20.5 V15.5 H3.5 Z M7,16 V19 M12,16 V19 M17,16 V19 M8,11 V12 M12,11 V12 M16,11 V12";
    public const string Layers = "M12,3.5 L21,8.5 L12,13.5 L3,8.5 Z M3.5,13.5 L12,18.5 L20.5,13.5";
    public const string Gauge = "M5.6,18.4 A9,9 0 1 1 18.4,18.4 M12,13.5 L16.2,9.3";
    public const string Bolt = "M13,3 L5,13.5 H11 L10,21 L19,10 H12.5 Z";
    public const string Down = "M12,5 V19 M6.5,13.5 L12,19 L17.5,13.5";
    public const string Up = "M12,19 V5 M6.5,10.5 L12,5 L17.5,10.5";
    public const string Heat = "M9.5,14 V4 H14.5 V14 L16.5,16 V18.5 L14,21 H10 L7.5,18.5 V16 Z M12,9 V17";
    public const string Drive = "M3.5,13.5 L6.5,5 H17.5 L20.5,13.5 V19 H3.5 Z M4,13.5 H20 M15.8,16.3 H17";
    public const string Moon = "M19.5,15 L15,20 H9.5 L4.5,15 V9.5 L9.5,4.5 V10 L14,14.5 Z";

    /// <summary>Raio dos cantos de um botão "Push".</summary>
    public static readonly DependencyProperty RadiusProperty =
        DependencyProperty.RegisterAttached("Radius", typeof(CornerRadius), typeof(Ui), new PropertyMetadata(new CornerRadius(15)));
    public static CornerRadius GetRadius(DependencyObject o) => (CornerRadius)o.GetValue(RadiusProperty);
    public static void SetRadius(DependencyObject o, CornerRadius r) => o.SetValue(RadiusProperty, r);

    public static string Count(int n, string one, string many) => $"{n.ToString("N0", Marevo.Core.Loc.Culture)} {Marevo.Core.Loc.T(n == 1 ? one : many)}";

    public static Path Icon(string data, double size = 16, string brush = "Label")
    {
        var p = new Path
        {
            Data = Geometry.Parse(data), Width = 24, Height = 24, StrokeThickness = 2.1, // traço reto e firme, como o dos botões da janela
            StrokeStartLineCap = PenLineCap.Square, StrokeEndLineCap = PenLineCap.Square, StrokeLineJoin = PenLineJoin.Miter, StrokeMiterLimit = 3,
            LayoutTransform = new ScaleTransform(size / 24, size / 24), IsHitTestVisible = false,
        };
        p.SetResourceReference(Shape.StrokeProperty, brush);
        return p;
    }

    public static Button Tool(string icon, string tip, Action click, double size = 17)
    {
        var b = new Button { Content = Icon(icon, size), ToolTip = tip, Style = (Style)Application.Current.FindResource("Tool") };
        AutomationProperties.SetName(b, tip);
        b.Click += (_, _) => click();
        return b;
    }

    public static Button Push(string text, Action click)
    {
        var b = new Button { Content = text, Style = (Style)Application.Current.FindResource("Push") };
        // O nome que o leitor de tela fala acompanha o texto do botão e passa pela tradução.
        if (text.Length > 0) b.SetBinding(AutomationProperties.NameProperty, new System.Windows.Data.Binding(nameof(Button.Content)) { Source = b });
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>Botão da ação principal, com fundo na cor de destaque. No máximo um por painel.</summary>
    public static Button Prominent(string text, Action click)
    {
        var b = Push(text, click);
        b.SetResourceReference(Control.BackgroundProperty, "AccentFill");
        b.Foreground = Brushes.White;
        b.BorderThickness = new Thickness(0);
        return b;
    }

    /// <summary>Botão que abre uma lista de opções, com as setas do menu suspenso do Mac.</summary>
    public static Button PopUp(string text, Action click, string glyph = UpDown)
    {
        var b = Push("", click);
        var icon = Icon(glyph, 12, "Label2");
        icon.StrokeThickness = 2.4;
        icon.Margin = new Thickness(8, 1, 0, 0);
        icon.VerticalAlignment = VerticalAlignment.Center;
        b.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { Text(text), icon } };
        AutomationProperties.SetName(b, text);
        return b;
    }

    public static TextBlock Text(string text, double size = 13, string brush = "Label", FontWeight? weight = null)
    {
        var t = new TextBlock
        {
            Text = text, FontSize = size, FontWeight = weight ?? FontWeights.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
        };
        t.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return t;
    }

    public static Border Box(UIElement child, string background, double radius, Thickness padding = default)
    {
        var b = new Border { Child = child, CornerRadius = new CornerRadius(radius), Padding = padding };
        b.SetResourceReference(Border.BackgroundProperty, background);
        return b;
    }

    public static MenuItem Item(string header, Action click, string gesture = null, bool check = false, bool enabled = true, string icon = null)
    {
        var m = new MenuItem { Header = Marevo.Core.Loc.T(header).Replace("_", "__"), InputGestureText = gesture ?? "", IsChecked = check, IsEnabled = enabled };
        if (icon != null)
        {
            var p = Icon(icon, 15);
            // O ícone acompanha a cor do texto, inclusive no item destacado.
            p.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground") { Source = m });
            m.Icon = p;
        }
        m.Click += (_, _) => click();
        return m;
    }

    /// <summary>Folga transparente em volta dos painéis, onde a sombra é desenhada.</summary>
    const double Shade = 24;

    /// <summary>Menu de um botão: abre alinhado a ele.</summary>
    public static void Menu(FrameworkElement anchor, params object[] items) => Menu(anchor, null, items);

    /// <summary>Menu do botão direito: abre sob o mouse, ou no elemento quando chamado pelo teclado.</summary>
    public static void ContextMenu(FrameworkElement anchor, ContextMenuEventArgs e, params object[] items) =>
        Menu(anchor, e.CursorLeft < 0 ? null : System.Windows.Input.Mouse.GetPosition(anchor), items);

    public static void MenuAt(FrameworkElement anchor, Point at, params object[] items) => Menu(anchor, at, items);

    static void Menu(FrameworkElement anchor, Point? at, object[] items)
    {
        var menu = new ContextMenu { PlacementTarget = anchor, Placement = PlacementMode.Relative };
        foreach (var i in items) if (i != null) menu.Items.Add(i);
        Glass glass = null; // menus são opacos: o desfoque fica só na barra
        menu.Opened += (_, _) =>
        {
            menu.UpdateLayout();
            var origin = Place(anchor, menu.ActualWidth, false, 4, out var x, out var y, at);
            menu.HorizontalOffset = x;
            menu.VerticalOffset = y;
            menu.Dispatcher.BeginInvoke(() => { if (menu.Template.FindName("glass", menu) is Panel host) glass?.Fill(host, 16); },
                System.Windows.Threading.DispatcherPriority.Render);
            Grow(menu, origin);
        };
        menu.IsOpen = true;
    }

    /// <summary>Alinha o painel ao botão sem deixar que ele passe da borda da janela.</summary>
    static Point Place(FrameworkElement anchor, double width, bool center, double gap, out double x, out double y, Point? at = null)
    {
        y = anchor.ActualHeight + gap - Shade;
        x = center ? (anchor.ActualWidth - width) / 2 : -Shade;
        if (at is { } mouse) (x, y) = (mouse.X - Shade, mouse.Y - Shade);
        if (Window.GetWindow(anchor)?.Content is FrameworkElement root && root.IsAncestorOf(anchor))
        {
            var left = anchor.TranslatePoint(new Point(), root).X;
            var max = root.ActualWidth - 8 - (width - Shade);
            x = Math.Max(8 - Shade, Math.Min(left + x, max)) - left;
        }
        return new Point(Math.Clamp(((at?.X ?? anchor.ActualWidth / 2) - x) / Math.Max(1, width), 0, 1), 0);
    }

    /// <summary>Painel flutuante: sombra, vidro, tom e conteúdo.</summary>
    public static (Grid Root, Grid Glass) Floating(UIElement content, double radius, Thickness padding)
    {
        var shadow = new Border
        {
            CornerRadius = new CornerRadius(radius),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 24, ShadowDepth = 5, Direction = 270, Opacity = .26 },
        };
        shadow.SetResourceReference(Border.BackgroundProperty, "Menu");
        var glass = new Grid { IsHitTestVisible = false };
        var tint = Box(content, "MenuTint", radius, padding);
        tint.BorderThickness = new Thickness(1);
        tint.SetResourceReference(Border.BorderBrushProperty, "Stroke");
        return (new Grid { Margin = new Thickness(Shade), Children = { shadow, glass, tint } }, glass);
    }

    static readonly List<Popup> open = new();

    /// <summary>Fecha os painéis abertos (tecla Esc). Devolve falso se não havia nenhum.</summary>
    public static bool HasPopovers => open.Count > 0;

    public static bool ClosePopovers()
    {
        var any = open.Count > 0;
        foreach (var p in open.ToList()) p.IsOpen = false;
        return any;
    }

    /// <param name="persistent">Fica aberto até a pessoa responder; some e volta com a janela.</param>
    public static Popup Popover(FrameworkElement anchor, UIElement content, double width, bool persistent = false)
    {
        var window = Window.GetWindow(anchor);
        Glass glass = null; // painéis são opacos, como os menus
        var (root, backdrop) = Floating(content, 18, new Thickness(14));
        root.Width = width;
        var p = new Popup
        {
            Child = new Grid { Children = { root } }, PlacementTarget = anchor, Placement = PlacementMode.Relative,
            AllowsTransparency = true, StaysOpen = persistent, PopupAnimation = Theme.Motion ? PopupAnimation.Fade : PopupAnimation.None,
        };
        var origin = Place(anchor, width + 2 * Shade, true, 6, out var x, out var y);
        p.HorizontalOffset = x;
        p.VerticalOffset = y;
        var suspended = false;
        p.Opened += (_, _) =>
        {
            open.Add(p);
            root.UpdateLayout();
            glass?.Fill(backdrop, 18);
            if (!suspended) Grow(root, origin);
            suspended = false;
        };
        // O conteúdo pode mudar de altura (sugestões, downloads): o vidro acompanha.
        root.SizeChanged += (_, _) => { if (p.IsOpen) glass?.Fill(backdrop, 18); };
        root.PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) { p.IsOpen = false; e.Handled = true; } };
        void Away(object s, EventArgs e) { if (!p.IsOpen) return; suspended = persistent; p.IsOpen = false; }
        void Return(object s, EventArgs e) { if (suspended) p.IsOpen = true; }
        void Moved(object s, EventArgs e) { if (p.IsOpen) { p.HorizontalOffset += .1; p.HorizontalOffset -= .1; } }
        window.Deactivated += Away;
        window.Activated += Return;
        window.LocationChanged += Moved;
        p.Closed += (_, _) =>
        {
            open.Remove(p);
            if (suspended) return;
            window.Deactivated -= Away;
            window.Activated -= Return;
            window.LocationChanged -= Moved;
        };
        p.IsOpen = true;
        return p;
    }

    /// <summary>O painel nasce do botão que o abriu, com desaceleração suave.</summary>
    public static void Grow(FrameworkElement e, Point origin, double from = .92)
    {
        if (!Theme.Motion) return;
        var scale = new ScaleTransform();
        e.RenderTransformOrigin = origin;
        e.RenderTransform = scale;
        var a = new DoubleAnimation(from, 1, TimeSpan.FromMilliseconds(240)) { EasingFunction = Ease };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, a);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, a);
    }

    public static readonly IEasingFunction Ease = Soft();
    static QuinticEase Soft() { var e = new QuinticEase { EasingMode = EasingMode.EaseOut }; e.Freeze(); return e; }

    /// <summary>Desliza um elemento de onde ele estava até a posição atual.</summary>
    public static void Slide(UIElement e, double x, double y = 0, int ms = 280)
    {
        var move = new TranslateTransform();
        e.RenderTransform = move;
        var t = TimeSpan.FromMilliseconds(ms);
        move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(x, 0, t) { EasingFunction = Ease });
        move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(y, 0, t) { EasingFunction = Ease });
    }

    /// <summary>Botões da janela: sem cor em repouso, coloridos com o mouse em cima.</summary>
    public static void WindowButtons(StackPanel panel, Window window, params (string Name, Action Click)[] actions)
    {
        // Desenho próprio, fechar e minimizar em traços retos da mesma espessura; maximizar são cantos que se abrem.
        var shapes = new[] { "M4.5,3.8 L8,7.3 L11.5,3.8 L12.2,4.5 L8.7,8 L12.2,11.5 L11.5,12.2 L8,8.7 L4.5,12.2 L3.8,11.5 L7.3,8 L3.8,4.5 Z", "M3.4,7.5 H12.6 V8.5 H3.4 Z", "M9,2.5 H13.5 V7 Z M7,13.5 H2.5 V9 Z" };
        var colors = new[] { "#FF7F6E", "#F2B63C", "#3FC1B4" };
        for (int i = 0; i < actions.Length; i++)
        {
            var (name, click) = actions[i];
            var shape = new Path { Data = Geometry.Parse(shapes[i]), Width = 16, Height = 16, StrokeThickness = 1.1, StrokeLineJoin = i == 2 ? PenLineJoin.Round : PenLineJoin.Miter };
            var fill = (Brush)new BrushConverter().ConvertFromString(colors[i]);
            var ink = (Brush)new BrushConverter().ConvertFromString("#102028");
            var grow = new ScaleTransform(.7, .7);
            var pill = new Border { Width = 30, Height = 22, CornerRadius = new CornerRadius(8), Background = fill, Opacity = 0, RenderTransform = grow, RenderTransformOrigin = new Point(.5, .5) };
            var b = new Button { Content = new Grid { Children = { pill, shape } }, Width = 34, Height = 28, ToolTip = name, Style = (Style)Application.Current.FindResource("Light") };
            AutomationProperties.SetName(b, name);
            b.Click += (_, _) => click();
            void Paint(bool on)
            {
                if (on) shape.Fill = shape.Stroke = ink;
                else { shape.SetResourceReference(Shape.FillProperty, "LightOff"); shape.SetResourceReference(Shape.StrokeProperty, "LightOff"); }
                shape.Opacity = on || window.IsActive ? 1 : .55;
                Motion.Go(pill, UIElement.OpacityProperty, on ? 1 : 0, 160);
                foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
                    if (Theme.Motion) grow.BeginAnimation(p, new DoubleAnimation(on ? 1 : .7, TimeSpan.FromMilliseconds(220)) { EasingFunction = Ease });
                    else { grow.BeginAnimation(p, null); grow.SetValue(p, 1.0); }
            }
            b.MouseEnter += (_, _) => Paint(true);
            b.MouseLeave += (_, _) => Paint(false);
            window.Activated += (_, _) => Paint(b.IsMouseOver);
            window.Deactivated += (_, _) => Paint(false);
            Paint(false);
            panel.Children.Add(b);
        }
    }

    public static void Appear(FrameworkElement e, double from = -8, int ms = 220)
    {
        if (!Theme.Motion) return;
        var move = new TranslateTransform();
        e.RenderTransform = move;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var t = TimeSpan.FromMilliseconds(ms);
        e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, t) { FillBehavior = FillBehavior.Stop });
        move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(from, 0, t) { EasingFunction = ease });
    }

    /// <summary>Marca um elemento como clicável dentro da barra de título.</summary>
    public static T Hit<T>(T e) where T : UIElement
    {
        WindowChrome.SetIsHitTestVisibleInChrome(e, true);
        return e;
    }
}
