using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Marevo.Core;
using Monitor = Marevo.Core.Monitor;
using Marevo.UI;

namespace Marevo;

/// <summary>Monitor de Atividade: a aba nativa e a faixa que flutua sobre a página.</summary>
public partial class BrowserWindow
{
    StripWindow strip_;
    readonly Border monitorBar = new() { Height = 32, Margin = new Thickness(16, 0, 16, 6), Visibility = Visibility.Collapsed };
    bool night, clear;
    internal bool ClearNow => clear;
    /// <summary>Nas telas do navegador o fundo é o vidro da janela: as janelas de trás aparecem desfocadas.</summary>
    void Backing()
    {
        clear = current?.IsNative == true || (Theme.Glass && current?.IsStart == true);
        // As cores do monitor escuro valem só com o sistema escuro; no claro ele usa as do aplicativo.
        var dim = night && Theme.Dark;
        if (dim != root.Resources.MergedDictionaries.Contains(Theme.Night))
        {
            if (dim) root.Resources.MergedDictionaries.Add(Theme.Night); else root.Resources.MergedDictionaries.Remove(Theme.Night);
        }
        SetResourceReference(BackgroundProperty, "Window");
        // Nas telas do sistema a janela é um vidro só, de cima a baixo.
        if (clear) content.Background = Brushes.Transparent;
        else content.SetResourceReference(Panel.BackgroundProperty, "Surface");
        Theme.Backdrop(this);
    }

    /// <summary>Com o monitor à frente, as telas dele tomam o lugar dos favoritos e a janela inteira fica de uma cor só.</summary>
    void ShowMonitorBar()
    {
        var native = current?.IsNative == true;
        var monitor = current?.IsMonitor == true;
        favoritesBar.Visibility = !native && Data.Settings.ShowFavoritesBar ? Visibility.Visible : Visibility.Collapsed;
        monitorBar.Visibility = current?.Native is IHeaded ? Visibility.Visible : Visibility.Collapsed;
        if (current?.Native is IHeaded { Head: var head } && monitorBar.Child != head)
        {
            if (head.Parent is Border old) old.Child = null;
            monitorBar.Child = head;
        }
        strip_?.Follow();
        night = monitor;
        Backing();
    }

    internal IReadOnlyList<BrowserTab> Tabs => tabs;
    internal BrowserTab Current => current;
    internal static BrowserWindow OfTab(BrowserTab tab) => Application.Current.Windows.OfType<BrowserWindow>().FirstOrDefault(w => w.tabs.Contains(tab));

    internal void Notify(string text) => Toast(text);

    internal void Reveal(BrowserTab tab)
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        Select(tab);
    }

    /// <summary>Uma aba de monitor por janela: se já existe, vem para a frente.</summary>
    internal void OpenMonitor() => OpenMonitor(null);

    /// <param name="part">Indicador clicado na página inicial: abre direto a tela dele.</param>
    internal void OpenMonitor(string part)
    {
        var tab = tabs.FirstOrDefault(t => t.IsMonitor) ?? AddTab(Engine.MonitorUrl, current);
        Select(tab);
        if (part == null) return;
        if (tab.Native is MonitorView view) view.Open(part);
        else Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () => (tab.Native as MonitorView)?.Open(part));
    }

    /// <summary>Ajustes e Downloads também são abas, uma de cada por janela.</summary>
    internal BrowserTab OpenPage(string url)
    {
        var tab = tabs.FirstOrDefault(t => t.Url == url) ?? AddTab(url, current);
        Select(tab);
        return tab;
    }

    internal void ToggleStrip()
    {
        if (strip_ is { } open) { strip_ = null; open.Close(); return; }
        strip_ = new StripWindow(this);
        strip_.Closed += (s, _) => { if (strip_ == s) strip_ = null; };
        strip_.Follow();
        if (current?.IsNative == true) Toast("A faixa aparece sobre as páginas das outras abas.");
    }
}

/// <summary>Faixa pequena sobre a janela, inclusive com um vídeo em tela cheia. Arraste para mudar de lugar.</summary>
sealed class StripWindow : Window
{
    readonly Gauge cpu = Make(Ui.Cpu, Hue.Cpu, "Processador"), gpu = Make(Ui.Layers, Hue.Gpu, "Placa de vídeo"), memory = Make(Ui.Memory, Hue.Memory, "Memória do Marevo"),
        fps = Make(Ui.Gauge, Hue.Fps, "Quadros por segundo da página"), power = Make(Ui.Bolt, Hue.Power, "Energia do processador");
    readonly BrowserWindow owner;
    static bool mini;
    static int hertz = 60;

    static Gauge Make(string glyph, Brush color, string tip) => new(glyph, color, 24, 13, tip) { Margin = new Thickness(0, 0, 14, 0) };

    public StripWindow(BrowserWindow owner)
    {
        this.owner = owner;
        Owner = owner;
        Title = "Faixa de Desempenho";
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false; ShowActivated = false; SizeToContent = SizeToContent.WidthAndHeight; WindowStartupLocation = WindowStartupLocation.Manual;
        FontFamily = (FontFamily)FindResource("UiFont");
        var row = new StackPanel { Orientation = Orientation.Horizontal, Children = { fps, cpu, gpu, memory, power } };
        var close = Hue.Flat(new Dial(Ui.Close, Hue.Calm, 20), "Fechar a faixa", Close);
        row.Children.Add(close);
        var card = new Border
        {
            Child = row, Background = Hue.Raised, BorderBrush = Hue.Edge, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(22), Padding = new Thickness(12, 5, 5, 5), Cursor = Cursors.SizeAll, ToolTip = "Arraste para mover. Clique duas vezes para diminuir.",
        };
        ToolTipService.SetInitialShowDelay(card, 1200);
        card.MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) { mini = !mini; Shrink(); } else if (e.ButtonState == MouseButtonState.Pressed) { var (x, y) = (Left, Top); DragMove(); moved |= x != Left || y != Top; } };
        card.ContextMenuOpening += (_, e) =>
        {
            e.Handled = true;
            Ui.ContextMenu(card, e, Ui.Item("Só os Anéis", () => { mini = !mini; Shrink(); }, check: mini), Ui.Item("Abrir o Monitor de Atividade", owner.OpenMonitor, icon: Ui.Activity), Ui.Item("Fechar a Faixa", Close, icon: Ui.Close));
        };
        card.ContextMenu = new ContextMenu();
        Content = card;
        Shrink();
        Loaded += async (_, _) =>
        {
            Place(null, null);
            Monitor.Watch(this, () => IsVisible && owner.WindowState != WindowState.Minimized, Update);
            hertz = Math.Max(30, (await Machine.ReadAsync()).Hertz);
        };
        // Acompanha a janela, também ao entrar e sair da tela cheia, até a pessoa escolher um lugar.
        owner.Views.SizeChanged += Place;
        owner.LocationChanged += Place;
        SizeChanged += Place;
        Closed += (_, _) => { Monitor.Leave(this); owner.Views.SizeChanged -= Place; owner.LocationChanged -= Place; };
        Update();
    }

    bool moved;

    void Place(object sender, EventArgs e)
    {
        if (moved || !IsLoaded || owner.WindowState == WindowState.Minimized || PresentationSource.FromVisual(owner.Views)?.CompositionTarget is not { } t) return;
        var at = t.TransformFromDevice.Transform(owner.Views.PointToScreen(new Point(owner.Views.ActualWidth, 0)));
        (Left, Top) = (at.X - ActualWidth - 20, at.Y + 14);
    }

    /// <summary>Sobre o próprio monitor a faixa só repetiria os números: aparece nas outras abas.</summary>
    public void Follow()
    {
        var show = owner.Current?.IsNative == false;
        if (show && !IsVisible) Show(); else if (!show && IsVisible) Hide();
    }

    void Shrink() { foreach (var g in new[] { cpu, gpu, memory, fps, power }) { for (int i = 1; i < 3; i++) g.Children[i].Visibility = mini ? Visibility.Collapsed : Visibility.Visible; g.Margin = new Thickness(0, 0, mini ? 7 : 14, 0); } }

    void Update()
    {
        var r = Monitor.Now;
        fps.Set(Hue.N(r.Fps), "fps", r.Fps / hertz);
        fps.ToolTip = double.IsNaN(r.VideoFps) ? "Quadros por segundo da página" : $"Vídeo a {Hue.N(r.VideoFps)} fps, {Ui.Count(r.Dropped, "quadro perdido", "quadros perdidos")}";
        cpu.Set(Hue.N(r.Cpu), "%", r.Cpu / 100);
        gpu.Set(Hue.N(r.Gpu), "%", r.Gpu / 100);
        var (v, u) = Hue.Size(r.OwnMemory);
        memory.Set(v, u, r.MemoryTotal == 0 ? double.NaN : (double)r.OwnMemory / r.MemoryTotal);
        power.Visibility = double.IsNaN(r.Watts) ? Visibility.Collapsed : Visibility.Visible;
        power.Set(Hue.N(r.Watts), "W", r.Watts / 125);
    }
}
