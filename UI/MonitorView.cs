using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Marevo.Core;
using Monitor = Marevo.Core.Monitor;
using static Marevo.UI.Hue;

namespace Marevo.UI;

/// <summary>Símbolo com arco, valor e unidade.</summary>
sealed class Gauge : StackPanel
{
    public readonly Dial Dial;
    readonly TextBlock value, unit;
    public Gauge(string glyph, Brush color, double dial, double font, string tip, string label = null)
    {
        Orientation = Orientation.Horizontal;
        Dial = new Dial(glyph, color, dial);
        value = new TextBlock { FontSize = font, FontWeight = FontWeights.SemiBold, Foreground = Hue.Text, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        unit = new TextBlock { FontSize = 11, Foreground = Soft, Margin = new Thickness(4, 2, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Documents.Typography.SetNumeralAlignment(value, FontNumeralAlignment.Tabular);
        if (label == null) { Children.Add(Dial); Children.Add(value); Children.Add(unit); }
        else
        {
            // Com nome: o medidor em cima e o nome embaixo, tudo centrado.
            Orientation = Orientation.Vertical;
            Children.Add(new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Children = { Dial, value, unit } });
            Children.Add(new TextBlock { Text = Marevo.Core.Loc.T(label).ToUpper(), FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = Soft, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 3, 0, 0) });
        }
        ToolTip = tip;
    }
    public void Set(string text, string of, double part = double.NaN) { value.Text = text; unit.Text = of; Dial.Value = part; }
}

/// <summary>Monitor de Atividade: tela nativa do navegador, sem página de internet.</summary>
public sealed class MonitorView : Grid, IHeaded
{
    BrowserWindow window;
    readonly Border body = new();
    readonly Grid stage = new() { ClipToBounds = true };
    FrameworkElement screen;
    /// <summary>Seletor das telas: fica na barra do navegador, no lugar dos favoritos.</summary>
    public readonly Grid Head;
    FrameworkElement IHeaded.Head => Head;
    readonly List<Button> modes = new();
    Board board;
    ThisPc pc;
    Charts charts;
    Heat heat;
    Past past;
    Net net;
    Care care;
    Parts parts;
    EnergyScreen energy;
    int mode;

    public MonitorView(BrowserWindow window)
    {
        this.window = window;
        Focusable = true;
        FocusVisualStyle = null;
        Background = Brushes.Transparent; // o vidro escuro é o fundo da janela
        // Os controles comuns daqui para dentro usam as cores do monitor, refeitas a cada troca de tema.
        Tint();
        Loaded += (_, _) => { Theme.Changed -= Tint; Theme.Changed += Tint; Tint(); };
        Unloaded += (_, _) => Theme.Changed -= Tint;
        TextElement();
        var tabs = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (name, i) in new[] { "Painel", "Gráficos", "Peças", "Temperaturas", "Energia", "Rede", "Histórico", "Manutenção", "Este PC" }.Select((n, i) => (n, i)))
        {
            var b = Flat(new TextBlock { Text = name, FontSize = 12, Foreground = Hue.Text, Margin = new Thickness(11, 0, 11, 0) }, name, () => Show(i));
            modes.Add(b);
            tabs.Children.Add(b);
        }
        var strip = Flat(new StackPanel { Orientation = Orientation.Horizontal, Children = { Ui.Icon(Ui.Gauge, 14), new TextBlock { Text = "Flutuar", FontSize = 12, Foreground = Hue.Text, Margin = new Thickness(6, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center } } }, "Faixa flutuante", () => this.window.ToggleStrip());
        strip.ToolTip = "Mostra uma faixa pequena sobre a página, inclusive em vídeo de tela cheia";
        strip.HorizontalAlignment = HorizontalAlignment.Right;
        tabs.HorizontalAlignment = HorizontalAlignment.Center;
        tabs.VerticalAlignment = strip.VerticalAlignment = VerticalAlignment.Center;
        var rail = new ScrollViewer { Content = tabs, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        rail.PreviewMouseWheel += (_, e) => { rail.ScrollToHorizontalOffset(rail.HorizontalOffset - e.Delta); e.Handled = true; };
        Head = new Grid { Children = { Ui.Hit(rail), Ui.Hit(strip) } };
        // Sem espaço para os dois, as telas têm preferência: a faixa continua no menu ⋯.
        Head.SizeChanged += (_, e) => strip.Visibility = e.NewSize.Width < 1060 ? Visibility.Collapsed : Visibility.Visible;
        body.Padding = new Thickness(0, 6, 0, 0);
        body.Child = stage;
        // Aqui o botão direito não faz nada, a não ser colar e copiar nos campos de texto.
        PreviewMouseRightButtonDown += (_, e) => e.Handled = !InField(e.OriginalSource);
        PreviewMouseRightButtonUp += (_, e) => e.Handled = !InField(e.OriginalSource);
        AddHandler(ContextMenuOpeningEvent, new ContextMenuEventHandler((_, e) => { if (!InField(e.OriginalSource)) e.Handled = true; }), true);
        static bool InField(object at)
        {
            for (var e = at as DependencyObject; e != null; e = e is Visual ? VisualTreeHelper.GetParent(e) : LogicalTreeHelper.GetParent(e)) if (e is TextBox) return true;
            return false;
        }
        Children.Add(new Glow()); // atrás das telas
        Children.Add(body);
        Show(0);
        IsVisibleChanged += (_, _) => { if (IsVisible) Monitor.Watch(this, () => IsVisible && this.window.WindowState != WindowState.Minimized, Update); else Monitor.Leave(this); };
        Unloaded += (_, _) => Monitor.Leave(this);
        Loaded += (_, _) => { if (IsVisible) Monitor.Watch(this, () => IsVisible && this.window.WindowState != WindowState.Minimized, Update); };
    }

    void Tint()
    {
        // Sempre uma cópia: o WPF trava (só leitura) o pincel usado pelos estilos, e o original precisa continuar mudando com o tema.
        foreach (var (key, brush) in new[] { ("Label", Hue.Text), ("Label2", Soft), ("Control", Raised), ("Stroke", Edge), ("Hover", Track), ("Surface", Card), ("Menu", Raised), ("Selected", Track) })
            Resources[key] = brush.CloneCurrentValue();
    }

    void TextElement() => System.Windows.Documents.TextElement.SetForeground(this, Hue.Text);
    public void MoveTo(BrowserWindow next) => window = next;

    /// <summary>Abre a tela do indicador: calor em Temperaturas, consumo em Energia, o resto em Peças.</summary>
    public void Open(string part)
    {
        Show(part switch { "heat" => 3, "power" => 4, "cpu" or "gpu" or "memory" => 2, _ => 0 });
        if (mode == 2) parts.Point(part);
    }

    void Show(int i)
    {
        var side = screen == null ? 0 : Math.Sign(i - mode);
        mode = i;
        for (int k = 0; k < modes.Count; k++) { modes[k].Tag = k == i ? "on" : null; AutomationProperties.SetItemStatus(modes[k], k == i ? "Selecionado" : ""); }
        screen = i switch { 0 => board ??= new Board(this), 1 => charts ??= new Charts(), 2 => parts ??= new Parts(), 3 => heat ??= new Heat(), 4 => energy ??= new EnergyScreen(), 5 => net ??= new Net(), 6 => past ??= new Past(), 7 => care ??= new Care(), _ => pc ??= new ThisPc() };
        modes[i].BringIntoView();
        Motion.Turn(stage, screen, side);
        Update();
        (screen as Screen)?.Shown();
    }

    void Update()
    {
        var r = Monitor.Now;
        if (mode == 0) board.Update(r); else if (mode == 1) charts.Update(r); else if (screen is Screen s) { if (r.Cores.Length > 0) s.Update(r); } else pc.Update();
    }

    internal void GoTo(BrowserTab tab) => BrowserWindow.OfTab(tab)?.Reveal(tab);
    internal void Close(BrowserTab tab) => BrowserWindow.OfTab(tab)?.CloseTab(tab);
}

/// <summary>Painel único: núcleos, vídeo, quadros, memória, medidas e quem está usando.</summary>
sealed class Board : ScrollViewer
{
    readonly MonitorView owner;
    readonly Grid panel = new();
    readonly Grid left = new(), right = new();
    readonly Columns cores = new(Hue.Cpu, 2), gpuColumn = new(Hue.Gpu), memoryColumn = new(Hue.Memory);
    readonly Grid coreLabels = new() { Margin = new Thickness(0, 5, 0, 0) };
    readonly TextBlock gpuNote = Note(), memoryNote = Note(), traceTitle = Note(), traceValue = Note();
    readonly Trace trace = new() { Margin = new Thickness(5, 6, 5, 0) };
    readonly StackPanel rows = new();
    readonly Dictionary<string, Row> byId = new();
    readonly Dictionary<string, (Gauge Gauge, Button Button)> gauges = new();
    readonly Dial byCpu = new(Ui.Cpu, Hue.Cpu, 26), byMemory = new(Ui.Memory, Hue.Memory, 26);
    readonly Button scope;
    readonly RowDefinition columnsRow = new();
    string chosen = "cpu", openRow;
    bool memoryFirst, computer;
    int hertz = 60;

    static TextBlock Note() => new() { FontSize = 11, Foreground = Soft, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };

    // Chave do histórico, nome, cor, teto do gráfico (null: ajusta sozinho) e texto do valor.
    static readonly Dictionary<string, (string Name, Brush Color, double? Max, Func<double, string> Text)> measures = new()
    {
        ["cpu"] = ("Processador", Hue.Cpu, 100, v => N(v) + "%"), ["gpu"] = ("Placa de vídeo", Hue.Gpu, 100, v => N(v) + "%"),
        ["fps"] = ("Quadros por segundo", Hue.Fps, null, v => N(v) + " fps"), ["memory"] = ("Memória do computador", Hue.Memory, 100, v => N(v) + "%"),
        ["down"] = ("Baixando", Calm, null, v => SizeText(v) + "/s"), ["up"] = ("Enviando", Calm, null, v => SizeText(v) + "/s"),
        ["watts"] = ("Energia do processador", Hue.Power, null, v => N(v, 1) + " W"), ["vram"] = ("Memória de vídeo", Hue.Gpu, null, v => SizeText(v * 1048576)),
        ["read"] = ("Leitura do disco", Calm, null, v => SizeText(v) + "/s"), ["write"] = ("Gravação no disco", Calm, null, v => SizeText(v) + "/s"),
    };

    public Board(MonitorView owner)
    {
        this.owner = owner;
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        Focusable = false;

        // Os três do alto só mostram o valor: não são botões.
        FrameworkElement Head(string key, string glyph, Brush color, string tip, string label)
        {
            var g = new Gauge(glyph, color, 30, 21, tip, label) { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 4) };
            gauges[key] = (g, null);
            return g;
        }

        Button Add(string key, string glyph, Brush color, string tip, string label, bool big = false)
        {
            var g = new Gauge(glyph, color, big ? 30 : 26, big ? 21 : 14, tip, label);
            // Clicar de novo no escolhido volta o gráfico de baixo para o processador.
            var b = Flat(g, tip, () => { chosen = chosen == key ? "cpu" : key; Mark(); Draw(); });
            b.HorizontalAlignment = HorizontalAlignment.Center;
            gauges[key] = (g, b);
            return b;
        }

        // Núcleos, vídeo e quadros lado a lado.
        var top = new Grid();
        foreach (var w in new[] { 3.6, 1, 1 }) top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w, GridUnitType.Star) });
        void Column(int i, FrameworkElement head, Columns c, UIElement foot)
        {
            var g = new Grid { Margin = new Thickness(i == 0 ? 0 : 14, 0, 0, 0) };
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition());
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            c.Margin = new Thickness(5, 6, 5, 0);
            Grid.SetRow(c, 1); Grid.SetRow(foot, 2);
            g.Children.Add(head); g.Children.Add(c); g.Children.Add(foot);
            Grid.SetColumn(g, i);
            top.Children.Add(g);
        }
        Column(0, Head("cpu", Ui.Cpu, Hue.Cpu, "Processador: uso de cada núcleo. O traço claro é a frequência.", "Processador"), cores, coreLabels);
        gpuNote.HorizontalAlignment = memoryNote.HorizontalAlignment = HorizontalAlignment.Center;
        gpuNote.Margin = memoryNote.Margin = new Thickness(0, 5, 0, 0);
        Column(1, Head("gpu", Ui.Layers, Hue.Gpu, "Placa de vídeo", "Placa de vídeo"), gpuColumn, gpuNote);
        Column(2, Head("memory", Ui.Memory, Hue.Memory, "Memória do computador. O traço claro é a parte do Marevo.", "Memória"), memoryColumn, memoryNote);


        var small = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4, Margin = new Thickness(0, 10, 0, 0) };
        foreach (var b in new[] {
            Add("down", Ui.Down, Calm, "Baixando", "Download"), Add("up", Ui.Up, Calm, "Enviando", "Envio"), Add("watts", Ui.Bolt, Hue.Power, "Energia do processador inteiro", "Energia"), Add("vram", Ui.Memory, Hue.Gpu, "Memória de vídeo em uso", "Memória de vídeo"),
            Add("read", Ui.Drive, Calm, "Leitura do disco", "Leitura"), Add("write", Ui.Drive, Calm, "Gravação no disco", "Gravação"), }) small.Children.Add(b);
        var heat = new Gauge(Ui.Heat, Calm, 26, 14, "Temperatura mais alta entre as peças. Os detalhes estão em Temperaturas.", "Temperatura") { Margin = new Thickness(6.5, 5.5, 0, 5.5) };
        gauges["heat"] = (heat, null);
        small.Children.Add(heat);

        traceValue.HorizontalAlignment = HorizontalAlignment.Right;
        traceValue.Foreground = Hue.Text;
        var history = new StackPanel { Margin = new Thickness(0, 12, 0, 0), Children = { new Grid { Margin = new Thickness(5, 0, 5, 0), Children = { traceTitle, traceValue } }, trace } };
        trace.Hovered = _ => Value();

        left.RowDefinitions.Add(columnsRow);
        for (int i = 1; i < 3; i++) left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        foreach (var (e, i) in new UIElement[] { top, small, history }.Select((e, i) => (e, i))) { Grid.SetRow(e, i); left.Children.Add(e); }

        // Lista de quem está usando.
        var sortCpu = Flat(byCpu, "Ordenar por processador", () => { memoryFirst = false; Mark(); List(); });
        var sortMemory = Flat(byMemory, "Ordenar por memória", () => { memoryFirst = true; Mark(); List(); });
        sortCpu.ToolTip = "Ordenar por processador"; sortMemory.ToolTip = "Ordenar por memória";
        (sorts[0], sorts[1]) = (sortCpu, sortMemory);
        var scopeText = Note(); scopeText.FontSize = 12;
        scope = Flat(scopeText, "Trocar entre o navegador e o computador todo", () => { computer = !computer; openRow = null; List(); });
        scope.HorizontalAlignment = HorizontalAlignment.Right;
        var listHead = new Grid { Margin = new Thickness(0, 0, 0, 6), Children = { new StackPanel { Orientation = Orientation.Horizontal, Children = { sortCpu, sortMemory } }, scope } };
        right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        right.RowDefinitions.Add(new RowDefinition());
        right.Children.Add(listHead);
        list = new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        Grid.SetRow(list, 1);
        right.Children.Add(list);

        panel.Children.Add(left); panel.Children.Add(right);
        panel.ColumnDefinitions.Add(new ColumnDefinition()); panel.ColumnDefinitions.Add(new ColumnDefinition());
        panel.RowDefinitions.Add(new RowDefinition()); panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Content = new Border { Padding = new Thickness(24, 6, 24, 16), MaxWidth = 1560, Child = panel };
        SizeChanged += (_, _) => Arrange();
        Mark();
        _ = HertzAsync();
    }

    readonly Button[] sorts = new Button[2];
    readonly ScrollViewer list;

    async Task HertzAsync() { hertz = Math.Max(30, (await Machine.ReadAsync()).Hertz); }

    /// <summary>Larga: lista ao lado, ocupando a altura. Estreita: tudo empilhado, com rolagem.</summary>
    void Arrange()
    {
        var wide = ActualWidth >= 900;
        Grid.SetColumn(right, wide ? 1 : 0); Grid.SetRow(right, wide ? 0 : 1);
        Grid.SetColumnSpan(left, wide ? 1 : 2); Grid.SetColumnSpan(right, wide ? 1 : 2);
        panel.ColumnDefinitions[0].Width = new GridLength(1.45, GridUnitType.Star);
        right.Margin = wide ? new Thickness(26, 0, 0, 0) : new Thickness(0, 18, 0, 0);
        columnsRow.Height = wide ? new GridLength(1, GridUnitType.Star) : new GridLength(230);
        columnsRow.MinHeight = 170;
        ((FrameworkElement)Content).Height = wide ? Math.Max(560, ActualHeight) : double.NaN;
        list.VerticalScrollBarVisibility = wide ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
    }

    void Mark()
    {
        foreach (var (key, g) in gauges) if (g.Button != null) g.Button.Tag = key == chosen ? "on" : null;
        sorts[0].Tag = memoryFirst ? null : "on"; sorts[1].Tag = memoryFirst ? "on" : null;
    }

    public void Update(Reading r)
    {
        if (r.Cores.Length == 0) return;
        void Set(string key, string v, string unit, double part = double.NaN) => gauges[key].Gauge.Set(v, unit, part);
        void SetSize(string key, double bytes, string tail = "/s") { var (v, u) = Size(bytes); Set(key, v, u + tail); }
        Set("cpu", N(r.Cpu), "%", r.Cpu / 100);
        Set("gpu", N(r.Gpu), "%", r.Gpu / 100);
        var (used, unit) = Size(r.Memory); var (total, of) = Size(r.MemoryTotal);
        Set("memory", used, unit, (double)r.Memory / Math.Max(1, r.MemoryTotal));
        SetSize("down", r.Down); SetSize("up", r.Up); SetSize("read", r.DiskRead); SetSize("write", r.DiskWrite); SetSize("vram", r.GpuMemory, "");
        Set("watts", N(r.Watts), "W", double.IsNaN(r.Watts) ? double.NaN : Math.Min(1, r.Watts / 125));
        Set("heat", N(r.Heat), "°C");

        var fastest = Math.Max(1, topClock = Math.Max(topClock, r.Clocks.DefaultIfEmpty(1).Max()));
        cores.Set(r.Cores.Select(v => v / 100).ToArray(), r.Clocks.Select(v => v / fastest).ToArray());
        gpuColumn.Set(new[] { double.IsNaN(r.Gpu) ? 0 : r.Gpu / 100 }, new[] { r.OwnGpu / 100 });
        CoreLabels(r);
        gpuNote.Text = $"navegador {N(r.OwnGpu)}%";
        gpuNote.ToolTip = "Parte usada pelo Marevo, marcada pelo traço claro";
        double all = Math.Max(1, r.MemoryTotal);
        memoryColumn.Set(new[] { (double)r.Memory / Math.Max(1, r.MemoryTotal) }, new[] { (double)r.OwnMemory / Math.Max(1, r.MemoryTotal) });
        memoryNote.Text = $"de {total} {of}";
        memoryNote.ToolTip = "Marevo " + SizeText(r.OwnMemory) + Marevo.Core.Loc.T(" (o traço claro na coluna)");
        byCpu.Value = r.Cpu / 100; byMemory.Value = (double)r.Memory / all;
        Draw();
        List();
    }

    static double topClock;

    void CoreLabels(Reading r)
    {
        // Com muitos núcleos os números não cabem: ficam só as colunas.
        var fit = r.Cores.Length <= 24 && cores.ActualWidth / r.Cores.Length > 21;
        coreLabels.Visibility = fit ? Visibility.Visible : Visibility.Collapsed;
        if (!fit) return;
        if (coreLabels.Children.Count != r.Cores.Length)
        {
            coreLabels.Children.Clear(); coreLabels.ColumnDefinitions.Clear();
            for (int i = 0; i < r.Cores.Length; i++)
            {
                coreLabels.ColumnDefinitions.Add(new ColumnDefinition());
                var t = new TextBlock { FontSize = 11, Foreground = Hue.Text, TextAlignment = TextAlignment.Center };
                Grid.SetColumn(t, i);
                coreLabels.Children.Add(t);
            }
        }
        for (int i = 0; i < r.Cores.Length; i++)
        {
            var t = (TextBlock)coreLabels.Children[i];
            t.Text = N(r.Cores[i]);
            t.ToolTip = i < r.Clocks.Length ? $"Núcleo lógico {i}: {N(r.Cores[i])}% a {N(r.Clocks[i], 2)} GHz" : null;
        }
    }

    void Draw()
    {
        var m = measures[chosen];
        trace.Set(Monitor.History.GetValueOrDefault(chosen)?.TakeLast(Monitor.Span), m.Color, chosen == "fps" ? hertz : m.Max, chosen);
        traceTitle.Text = Marevo.Core.Loc.T(m.Name + ", últimos 2 minutos").ToUpper();
        Value();
    }

    void Value()
    {
        var data = Monitor.History.GetValueOrDefault(chosen)?.ToArray();
        if (data == null || data.Length == 0) { traceValue.Text = ""; return; }
        var ago = trace.Seconds;
        var v = data[^(Math.Min(ago ?? 0, data.Length - 1) + 1)];
        traceValue.Text = (double.IsNaN(v) ? "sem leitura" : measures[chosen].Text(v)) + (ago > 0 ? $" há {ago} s" : "");
    }

    void List()
    {
        var r = Monitor.Now;
        var source = computer ? r.Computer : r.Browser;
        ((TextBlock)scope.Content).Text = computer ? "Computador todo  ⇄" : "Navegador  ⇄";
        // Média curta, para duas linhas parecidas não ficarem trocando de lugar.
        foreach (var u in source)
        {
            if (!byId.TryGetValue(u.Id, out var row)) byId[u.Id] = row = new Row(owner, u.Id, () => { openRow = openRow == u.Id ? null : u.Id; List(); });
            row.Rank = row.Rank * .6 + (memoryFirst ? u.Memory / 1048576.0 : u.Cpu) * .4;
            row.Data = u;
        }
        var ids = source.Select(u => u.Id).ToHashSet();
        foreach (var gone in byId.Keys.Where(k => !ids.Contains(k)).ToList()) byId.Remove(gone);
        if (sortedBy != memoryFirst) { foreach (var row in byId.Values) row.Rank = memoryFirst ? row.Data.Memory / 1048576.0 : row.Data.Cpu; sortedBy = memoryFirst; }
        var order = byId.Values.OrderByDescending(x => Math.Round(x.Rank, memoryFirst ? 0 : 1)).ThenByDescending(x => x.Data.Memory).Take(computer ? 24 : 60).ToList();
        if (openRow != null && byId.TryGetValue(openRow, out var kept) && !order.Contains(kept)) order.Add(kept);
        if (!rows.Children.Cast<Row>().SequenceEqual(order))
        {
            var places = Theme.Motion ? rows.Children.Cast<Row>().Where(x => x.IsVisible).ToDictionary(x => x, x => x.TranslatePoint(new Point(), rows).Y) : null;
            var focus = Keyboard.FocusedElement as DependencyObject;
            var held = order.FirstOrDefault(x => focus != null && x.IsAncestorOf(focus));
            rows.Children.Clear();
            foreach (var x in order) rows.Children.Add(x);
            held?.TakeFocus();
            if (places?.Count > 0)
            {
                rows.UpdateLayout();
                foreach (var x in order) if (places.TryGetValue(x, out var y) && y - x.TranslatePoint(new Point(), rows).Y is var d && Math.Abs(d) is > 1 and < 90) Ui.Slide(x, 0, d);
            }
        }
        // O anel compara cada linha com o total da lista.
        var sum = Math.Max(memoryFirst ? 1 : 2, source.Sum(u => memoryFirst ? (double)u.Memory : u.Cpu));
        foreach (var x in order) x.Show(memoryFirst, openRow == x.Id, sum);
    }
    bool sortedBy;
}

/// <summary>Uma linha da lista. Clicar abre os detalhes embaixo dela.</summary>
sealed class Row : StackPanel
{
    public readonly string Id;
    public Usage Data;
    public double Rank;
    readonly MonitorView owner;
    readonly Dial dial = new(Ui.Globe, Hue.Cpu, 26);
    readonly TextBlock name = new() { FontSize = 13, Foreground = Hue.Text, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 8, 0) };
    readonly TextBlock value = new() { FontSize = 13, Foreground = Hue.Text, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    readonly Button button;
    readonly Border details = new() { Background = Raised, CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 9, 12, 10), Margin = new Thickness(5, 2, 5, 6), Visibility = Visibility.Collapsed };
    readonly TextBlock about = new() { FontSize = 12, Foreground = Soft, TextWrapping = TextWrapping.Wrap }, numbers = new() { FontSize = 12, Foreground = Hue.Text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
    readonly WrapPanel actions = new() { Margin = new Thickness(-3, 7, 0, 0) };
    Button sleep;
    string glyph;

    public Row(MonitorView owner, string id, Action toggle)
    {
        this.owner = owner;
        Id = id;
        System.Windows.Documents.Typography.SetNumeralAlignment(value, FontNumeralAlignment.Tabular);
        DockPanel.SetDock(dial, Dock.Left); DockPanel.SetDock(value, Dock.Right);
        button = Flat(new DockPanel { Children = { dial, value, name } }, "", toggle);
        details.Child = new StackPanel { Children = { about, numbers, actions } };
        Children.Add(button); Children.Add(details);
    }

    public void TakeFocus() => button.Focus();

    public void Show(bool memory, bool open, double sum)
    {
        var u = Data;
        dial.Color = memory ? Hue.Memory : Hue.Cpu;
        if (dial.Image != u.Icon) { dial.Image = u.Icon; dial.InvalidateVisual(); }
        if (glyph != u.Glyph) dial.Glyph = glyph = u.Glyph;
        dial.Value = Math.Min(1, (memory ? u.Memory : u.Cpu) / sum);
        dial.ToolTip = "Parte do total desta lista";
        name.Text = u.Name;
        value.Text = memory ? SizeText(u.Memory) : N(u.Cpu, 1) + "%";
        AutomationProperties.SetName(button, $"{Marevo.Core.Loc.T(u.Name)}, {value.Text}");
        button.Tag = open ? "on" : null;
        details.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        if (!open) return;
        about.Text = u.Detail;
        about.Visibility = string.IsNullOrEmpty(u.Detail) ? Visibility.Collapsed : Visibility.Visible;
        numbers.Text = $"CPU {N(u.Cpu, 1)}%   ·   Memória {SizeText(u.Memory)}   ·   Vídeo {N(u.Gpu, 1)}%   ·   {N(u.Threads)} threads";
        if (u.Tab == null) { actions.Children.Clear(); return; }
        if (actions.Children.Count == 0)
        {
            Button Add(string text, Action act) { var b = Ui.Push(text, act); b.Margin = new Thickness(3, 0, 5, 0); b.FontSize = 12; actions.Children.Add(b); return b; }
            Add("Ir para a Aba", () => owner.GoTo(Data.Tab));
            sleep = Add("Repousar", () => { if (Data.Tab.Sleeping) Data.Tab.Wake(); else Data.Tab.Sleep(); });
            Add("Fechar Aba", () => owner.Close(Data.Tab));
        }
        sleep.Content = u.Tab.Sleeping ? "Acordar" : "Repousar";
        var can = u.Tab.Sleeping || u.Tab.CanSleep;
        sleep.IsEnabled = can;
        ToolTipService.SetShowOnDisabled(sleep, true);
        sleep.ToolTip = can ? null : "Uma aba à vista, carregando ou tocando som não repousa.";
    }
}
