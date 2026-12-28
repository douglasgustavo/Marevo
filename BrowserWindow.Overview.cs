using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Marevo.Core;
using Marevo.UI;

namespace Marevo;

/// <summary>Visão geral das abas no padrão do Safari do iOS, com barras de vidro flutuantes.</summary>
public partial class BrowserWindow
{
    string overviewSite, overviewQuery = "";
    ScrollViewer cards;
    WrapPanel cardPanel;
    FrameworkElement filterMenu;

    /// <summary>Guarda a miniatura da aba depois que a página termina de desenhar.</summary>
    public async Task CaptureLaterAsync(BrowserTab tab)
    {
        await Task.Delay(900);
        if (tab == current && !overviewOpen) await tab.CaptureAsync();
    }

    bool overviewOpen;
    TextBlock tabCount;
    Border currentPicture, ghost;
    readonly Dictionary<BrowserTab, FrameworkElement> cells = new();

    async void ShowOverview()
    {
        if (overviewOpen) { HideOverview(); return; }
        if (current == null) return;
        overviewOpen = true;
        // A captura não termina se a janela estiver coberta: nesse caso usa a miniatura anterior.
        await Task.WhenAny(current.CaptureAsync(), Task.Delay(400));
        if (!overviewOpen) return;
        EndZoom();
        overviewSite = null;
        overviewQuery = "";
        RenderTabs();
        BuildOverview();
        Views.Visibility = Visibility.Hidden;
        overview.Visibility = Visibility.Visible;
        content.UpdateLayout();
        currentPicture?.BringIntoView();
        content.UpdateLayout();
        Zoom(current, true, null);
    }

    /// <param name="target">Aba escolhida: o cartão dela cresce até ocupar a janela.</param>
    void HideOverview(BrowserTab target = null)
    {
        if (!overviewOpen) return;
        overviewOpen = false;
        filterMenu = null;
        if (overview.Visibility != Visibility.Visible) { RenderTabs(); return; }
        Zoom(target ?? current, false, () =>
        {
            overview.Visibility = Visibility.Collapsed;
            overview.Children.Clear();
            cells.Clear();
            Views.Visibility = Visibility.Visible;
            RenderTabs();
            current?.View?.Focus();
        });
    }

    Action zoomDone;

    /// <summary>Conclui já uma transição em andamento, para nunca fazer a pessoa esperar.</summary>
    void EndZoom()
    {
        var done = zoomDone;
        zoomDone = null;
        if (ghost != null) overview.Children.Remove(ghost);
        ghost = null;
        done?.Invoke();
    }

    /// <summary>Como no Safari, a página encolhe até virar o cartão dela, e o cartão cresce até virar a página.</summary>
    void Zoom(BrowserTab tab, bool opening, Action done)
    {
        EndZoom();
        zoomDone = done;
        var picture = tab != null && cells.TryGetValue(tab, out var cell) && cell is Grid g && g.Children[0] is Button { Content: StackPanel stack } ? stack.Children[0] as Border : null;
        if (!UI.Theme.Motion || tab?.Thumbnail == null || tab.Shielded || picture == null || overview.ActualWidth == 0) { EndZoom(); return; }

        var small = picture.TransformToAncestor(overview).TransformBounds(new Rect(0, 0, picture.ActualWidth, picture.ActualHeight));
        var full = new Rect(0, 0, overview.ActualWidth, overview.ActualHeight);
        var (from, to) = opening ? (full, small) : (small, full);
        var me = ghost = new Border
        {
            CornerRadius = new CornerRadius(20), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false,
            Background = new ImageBrush(tab.Thumbnail) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Top },
        };
        overview.Children.Add(me);
        var time = TimeSpan.FromMilliseconds(opening ? 340 : 260);
        System.Windows.Media.Animation.DoubleAnimation Run(double a, double b) => new(a, b, time) { EasingFunction = Ui.Ease };
        me.BeginAnimation(MarginProperty, new System.Windows.Media.Animation.ThicknessAnimation(new Thickness(from.X, from.Y, 0, 0), new Thickness(to.X, to.Y, 0, 0), time) { EasingFunction = Ui.Ease });
        me.BeginAnimation(HeightProperty, Run(from.Height, to.Height));
        var width = Run(from.Width, to.Width);
        width.Completed += (_, _) => { if (ghost == me) EndZoom(); };
        me.BeginAnimation(WidthProperty, width);
    }

    /// <summary>Redesenha os cartões depois de fechar uma aba; os demais deslizam para o lugar.</summary>
    void RefreshCards()
    {
        if (cardPanel == null || overview.Visibility != Visibility.Visible) return;
        var before = cells.Where(c => c.Value.IsVisible).ToDictionary(c => c.Key, c => c.Value.TranslatePoint(new Point(), cardPanel));
        FillCards();
        tabCount.Text = Ui.Count(tabs.Count, "Aba", "Abas");
        if (!UI.Theme.Motion) return;
        cardPanel.UpdateLayout();
        foreach (var (tab, cell) in cells)
        {
            if (!before.TryGetValue(tab, out var old)) continue;
            var now = cell.TranslatePoint(new Point(), cardPanel);
            if ((old - now).Length > 1) Ui.Slide(cell, old.X - now.X, old.Y - now.Y, 320);
        }
    }

    void BuildOverview()
    {
        overview.Children.Clear();
        filterMenu = null;
        cardPanel = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(16, 62, 16, 84) };
        cards = new ScrollViewer { Content = cardPanel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        cards.SetResourceReference(Control.BackgroundProperty, "Surface");
        overview.Children.Add(cards);
        FillCards();

        // Barra superior: busca, filtro por site e mais opções.
        var search = new TextBox { Width = 200, Style = (Style)FindResource("Field"), Tag = "Buscar abas", Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 8, 0) };
        AutomationProperties.SetName(search, "Buscar abas");
        search.TextChanged += (_, _) => { overviewQuery = search.Text.Trim(); FillCards(); };
        var searchRow = new StackPanel { Orientation = Orientation.Horizontal };
        searchRow.Children.Add(Ui.Tool(Ui.Search, "Buscar abas", () =>
        {
            search.Visibility = search.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            if (search.Visibility == Visibility.Visible) Dispatcher.BeginInvoke(() => search.Focus());
            else search.Text = "";
        }));
        searchRow.Children.Add(search);
        Float(Glass(searchRow, 21), HorizontalAlignment.Left, VerticalAlignment.Top);

        var label = Ui.Text(overviewSite == null ? "Todas as Abas" : $"Filtrado por {overviewSite}", 13, "Label", FontWeights.SemiBold);
        label.MaxWidth = 280;
        var arrow = Ui.Icon(Ui.Chevron, 12);
        arrow.StrokeThickness = 2.6;
        arrow.Margin = new Thickness(7, 2, 0, 0);
        var filter = Pill(new StackPanel { Orientation = Orientation.Horizontal, Children = { label, arrow } }, "Filtrar abas por site", ToggleFilterMenu);
        Float(Glass(filter, 21), HorizontalAlignment.Center, VerticalAlignment.Top);

        Button more = null;
        more = Ui.Tool(Ui.More, "Opções das abas", () => Ui.Menu(more,
            Ui.Item("Nova Janela Privada", () => OpenWindow(true), "Ctrl+Shift+N", icon: Ui.Hand),
            Ui.Item("Novo Grupo com Estas Abas", () => { HideOverview(); NewGroup(); }, enabled: !IsPrivate, icon: Ui.Tabs),
            Ui.Item("Fechar Todas as Abas", () =>
            {
                HideOverview();
                var old = tabs.Where(t => !t.Pinned).ToList();
                NewTab();
                foreach (var t in old) CloseTab(t);
            }, icon: Ui.Close)));
        Float(Glass(more, 21), HorizontalAlignment.Right, VerticalAlignment.Top);

        // Barra inferior flutuante, como no iOS.
        var plus = Ui.Tool(Ui.Plus, "Nova aba", () => NewTab(), 20);
        AcceptDrop(plus);
        Float(Glass(plus, 22), HorizontalAlignment.Left, VerticalAlignment.Bottom);

        tabCount = Ui.Text(Ui.Count(tabs.Count, "Aba", "Abas"), 13, "Label", FontWeights.SemiBold);
        var modes = new StackPanel { Orientation = Orientation.Horizontal };
        modes.Children.Add(Pill(Ui.Text("Privado", 13, "Label", FontWeights.SemiBold), "Janela privada",
            () => { if (!IsPrivate) OpenWindow(true); }, IsPrivate));
        modes.Children.Add(Pill(tabCount, "Abas desta janela",
            () => { if (IsPrivate) OpenWindow(false); }, !IsPrivate));
        Float(Glass(modes, 22), HorizontalAlignment.Center, VerticalAlignment.Bottom);

        var done = Ui.Tool("M5,12.5 L10,17.5 L19,7", "Concluir", () => HideOverview(), 20);
        done.Width = done.Height = 42;
        done.Content = new System.Windows.Controls.Grid
        {
            Children = { Dot(), Check() },
        };
        Float(done, HorizontalAlignment.Right, VerticalAlignment.Bottom);

        static Ellipse Dot()
        {
            var e = new Ellipse { Width = 40, Height = 40 };
            e.SetResourceReference(Shape.FillProperty, "Accent");
            return e;
        }
        static System.Windows.Shapes.Path Check()
        {
            var p = Ui.Icon("M5,12.5 L10,17.5 L19,7", 20);
            p.Stroke = Brushes.White;
            p.StrokeThickness = 2.4;
            p.HorizontalAlignment = HorizontalAlignment.Center;
            p.VerticalAlignment = VerticalAlignment.Center;
            return p;
        }
    }

    void Float(FrameworkElement e, HorizontalAlignment x, VerticalAlignment y)
    {
        e.HorizontalAlignment = x;
        e.VerticalAlignment = y;
        e.Margin = new Thickness(18, 10, 22, 16);
        overview.Children.Add(e);
    }

    Button Pill(UIElement content, string name, Action click, bool selected = false)
    {
        var b = Ui.Push("", click);
        b.Content = content;
        b.BorderThickness = new Thickness(0);
        b.Padding = new Thickness(18, 8, 18, 8);
        b.Background = Brushes.Transparent;
        Ui.SetRadius(b, new CornerRadius(18));
        if (selected) b.SetResourceReference(BackgroundProperty, "Segment");
        AutomationProperties.SetName(b, name);
        return b;
    }

    /// <summary>Vidro real: desfoca as miniaturas que passam por baixo do controle.</summary>
    FrameworkElement Glass(UIElement content, double radius)
    {
        var host = new Grid { MinWidth = radius * 2, MinHeight = radius * 2 };
        if (UI.Theme.Glass)
        {
            var brush = new VisualBrush(cards) { ViewboxUnits = BrushMappingMode.Absolute, Stretch = Stretch.Fill };
            // A sobra em volta evita bordas claras no desfoque.
            var blurred = new Rectangle { Fill = brush, Margin = new Thickness(-24), Effect = new BlurEffect { Radius = 28, RenderingBias = RenderingBias.Performance } };
            var canvas = new Grid { IsHitTestVisible = false, Children = { blurred } };
            host.SizeChanged += (_, e) => canvas.Clip = new RectangleGeometry(new Rect(e.NewSize), radius, radius);
            Rect last = default;
            host.LayoutUpdated += (_, _) =>
            {
                if (!host.IsVisible || host.ActualWidth == 0) return;
                var at = host.TranslatePoint(new Point(), overview);
                var box = new Rect(at.X - 24, at.Y - 24, host.ActualWidth + 48, host.ActualHeight + 48);
                if (box != last) brush.Viewbox = last = box;
            };
            host.Children.Add(canvas);
        }
        var tint = new Border { CornerRadius = new CornerRadius(radius), BorderThickness = new Thickness(1) };
        tint.SetResourceReference(Border.BackgroundProperty, "GlassTint");
        tint.SetResourceReference(Border.BorderBrushProperty, "Stroke");
        tint.Effect = null;
        host.Children.Add(tint);
        host.Children.Add(new Border { Child = content, Padding = new Thickness(4), VerticalAlignment = VerticalAlignment.Center });
        return host;
    }

    void ToggleFilterMenu()
    {
        if (filterMenu != null) { overview.Children.Remove(filterMenu); filterMenu = null; return; }
        var list = new StackPanel { Width = 250 };
        var head = Ui.Text("Filtrar por", 12, "Label2");
        head.Margin = new Thickness(16, 8, 16, 4);
        list.Children.Add(head);
        void Option(string name, int count, string site)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Width = 210 };
            row.Children.Add(Ui.Text(name, 14));
            var number = Ui.Text("  " + count, 14, "Label2");
            row.Children.Add(number);
            list.Children.Add(Pill(row, name, () => { overviewSite = site; BuildOverview(); }, overviewSite == site));
        }
        Option("Todas as Abas", tabs.Count, null);
        foreach (var g in tabs.Where(t => t.Host.Length > 0).GroupBy(t => t.Host.Replace("www.", "")).OrderByDescending(g => g.Count()).Take(10))
            Option(g.Key, g.Count(), g.Key);
        filterMenu = Glass(list, 24);
        filterMenu.HorizontalAlignment = HorizontalAlignment.Center;
        filterMenu.VerticalAlignment = VerticalAlignment.Top;
        filterMenu.Margin = new Thickness(0, 60, 0, 0);
        overview.Children.Add(filterMenu);
        Ui.Grow(filterMenu, new Point(.5, 0));
    }

    void FillCards()
    {
        cardPanel.Children.Clear();
        cells.Clear();
        currentPicture = null;
        foreach (var tab in tabs.ToList())
        {
            if (overviewSite != null && tab.Host.Replace("www.", "") != overviewSite) continue;
            if (overviewQuery.Length > 0 && !tab.Title.Contains(overviewQuery, StringComparison.OrdinalIgnoreCase)
                && !tab.Url.Contains(overviewQuery, StringComparison.OrdinalIgnoreCase)) continue;

            var picture = new Border { Width = 260, Height = 210, CornerRadius = new CornerRadius(20), BorderThickness = new Thickness(tab == current ? 3 : 1) };
            picture.SetResourceReference(Border.BorderBrushProperty, tab == current ? "Accent" : "Stroke");
            if (tab.Thumbnail != null && !tab.Shielded) picture.Background = new ImageBrush(tab.Thumbnail) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Top };
            else
            {
                picture.SetResourceReference(Border.BackgroundProperty, "Hover");
                var glyph = Ui.Icon(tab.Shielded ? Ui.Shield : tab.Glyph, 36, "Label2");
                glyph.HorizontalAlignment = HorizontalAlignment.Center;
                glyph.VerticalAlignment = VerticalAlignment.Center;
                picture.Child = glyph;
            }

            if (tab == current) currentPicture = picture;

            var caption = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 7, 0, 0) };
            if (tab.Icon != null) caption.Children.Add(new Image { Source = tab.Icon, Width = 14, Height = 14, Margin = new Thickness(0, 0, 6, 0) });
            var shown = tab.Shielded && tab != current ? "Aba privada" : tab.Title;
            var name = Ui.Text(shown, 12, "Label", FontWeights.SemiBold);
            name.MaxWidth = 220;
            caption.Children.Add(name);

            var stack = new StackPanel();
            stack.Children.Add(picture);
            stack.Children.Add(caption);
            var card = Ui.Push("", () => Select(tab));
            card.Content = stack;
            card.Background = Brushes.Transparent;
            card.BorderThickness = new Thickness(0);
            card.Padding = new Thickness(4);
            Ui.SetRadius(card, new CornerRadius(24));
            AutomationProperties.SetName(card, Marevo.Core.Loc.T("Abrir ") + Marevo.Core.Loc.T(shown));

            var close = Ui.Tool(Ui.Close, Marevo.Core.Loc.T("Fechar ") + Marevo.Core.Loc.T(shown), () => CloseTab(tab), 11);
            close.Width = close.Height = 28;
            var circle = Ui.Box(close, "Menu", 14);
            circle.HorizontalAlignment = HorizontalAlignment.Right;
            circle.VerticalAlignment = VerticalAlignment.Top;
            circle.Margin = new Thickness(0, 12, 12, 0);

            var cell = new Grid { Margin = new Thickness(8) };
            cell.Children.Add(card);
            cell.Children.Add(circle);
            cardPanel.Children.Add(cell);
            cells[tab] = cell;
        }
    }
}
