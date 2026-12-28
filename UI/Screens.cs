using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Marevo.Core;
using Monitor = Marevo.Core.Monitor;
using static Marevo.UI.Hue;

namespace Marevo.UI;

/// <summary>Base das telas do monitor: caixas em uma ou duas colunas, com rolagem.</summary>
abstract class Screen : ScrollViewer
{
    protected readonly StackPanel all = new() { MaxWidth = 1240 };
    readonly List<Grid> pairs = new();

    protected Screen()
    {
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        Focusable = false;
        Content = new Border { Padding = new Thickness(24, 6, 24, 20), Child = all };
        SizeChanged += (_, _) => { foreach (var p in pairs) Lay(p); };
    }

    public abstract void Update(Reading r);
    /// <summary>Chamado cada vez que a tela aparece.</summary>
    public virtual void Shown() => Motion.Enter(all.Children.Cast<UIElement>());

    /// <summary>Duas caixas lado a lado; empilhadas quando falta largura.</summary>
    protected Grid Pair(FrameworkElement a, FrameworkElement b)
    {
        var g = new Grid { Children = { a, b } };
        g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition());
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        pairs.Add(g);
        Lay(g);
        return g;
    }

    protected void Relay() { foreach (var p in pairs) Lay(p); }

    void Lay(Grid g)
    {
        var (a, b) = ((FrameworkElement)g.Children[0], (FrameworkElement)g.Children[1]);
        var wide = ActualWidth >= 860 && b.Visibility == Visibility.Visible;
        foreach (var e in new[] { a, b }) Grid.SetColumnSpan(e, wide ? 1 : 2);
        Grid.SetColumn(b, wide ? 1 : 0); Grid.SetRow(b, wide ? 0 : 1);
        a.Margin = new Thickness(0, 0, wide ? 6 : 0, 10); b.Margin = new Thickness(wide ? 6 : 0, 0, 0, 10);
    }

    protected static TextBlock Say(string text, Brush color = null, double size = 13) => new() { Text = text, FontSize = size, Foreground = color ?? Hue.Text, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    protected static TextBlock One(string text, Brush color = null, double size = 13) => new() { Text = text, ToolTip = text, FontSize = size, Foreground = color ?? Hue.Text, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };

    /// <summary>Linha de lista: textos à esquerda, valor ou botão à direita.</summary>
    protected static Border Row(string title, string detail, UIElement end = null)
    {
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 6, 10, 6), Children = { One(title) } };
        if (!string.IsNullOrEmpty(detail)) words.Children.Add(One(detail, Soft, 12));
        var g = new DockPanel { MinHeight = 38 };
        if (end != null) { DockPanel.SetDock(end, Dock.Right); g.Children.Add(end); }
        g.Children.Add(words);
        return new Border { Child = g, BorderBrush = Track, BorderThickness = new Thickness(0, 1, 0, 0) };
    }

    protected static ScrollViewer Scroll(UIElement content, double max) => new() { Content = content, MaxHeight = max, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Padding = new Thickness(0, 0, 10, 0) };

    protected static Button Push(string text, Action click) { var b = Ui.Push(text, click); b.VerticalAlignment = VerticalAlignment.Center; return b; }

    protected static async Task Busy(Button b, Func<Task> job)
    {
        b.IsEnabled = false;
        try { await job(); }
        catch (Exception ex) { Data.Log(ex); Tell("Não deu certo desta vez. Tente de novo."); }
        finally { b.IsEnabled = true; }
    }

    protected static void Tell(string text) => (Application.Current.Windows.OfType<BrowserWindow>().FirstOrDefault(w => w.IsActive) ?? Application.Current.Windows.OfType<BrowserWindow>().FirstOrDefault())?.Notify(text);

    public static TextBox Field(string text, double width, string name, Action<string> done)
    {
        var t = new TextBox { Text = text, Width = width, FontSize = 13, Foreground = Hue.Text, CaretBrush = Hue.Text, Background = Raised, BorderBrush = Edge, BorderThickness = new Thickness(1), Padding = new Thickness(6, 4, 6, 4), VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(t, name);
        t.LostKeyboardFocus += (_, _) => done(t.Text);
        t.KeyDown += (_, e) => { if (e.Key == Key.Enter) { done(t.Text); Keyboard.ClearFocus(); e.Handled = true; } };
        return t;
    }

    protected static string Hours(double seconds) => seconds >= 3600 ? $"{(int)(seconds / 3600)} h {(int)(seconds % 3600 / 60):00} min" : $"{(int)(seconds / 60)} min";
}

// ---------- Temperaturas ----------

sealed class Heat : Screen
{
    sealed class Piece { public Ring Ring; public TextBlock Word, Range; public FrameworkElement Button; public double Low = double.NaN, High = double.NaN; }
    sealed class Blade { public Propeller Propeller; public TextBlock Rpm; public FrameworkElement Root; }
    readonly WrapPanel rings = new() { HorizontalAlignment = HorizontalAlignment.Center }, fans = new() { HorizontalAlignment = HorizontalAlignment.Center };
    readonly Dictionary<string, Piece> pieces = new();
    readonly Dictionary<string, Blade> blades = new();
    readonly Trace trace = new() { Height = 130 };
    readonly Box traceBox, fanBox;
    readonly WrapPanel picks = new() { Margin = new Thickness(0, 0, 0, 8) };
    readonly StackPanel disks = new(), places = new();
    readonly TextBlock note = Say("", Soft, 12);
    string chosen;
    DateTime diskAt;

    public Heat()
    {
        note.Margin = new Thickness(4, 0, 4, 10); note.TextAlignment = TextAlignment.Center;
        fanBox = new("Ventoinhas", Teal, fans);
        traceBox = new("Últimos 2 minutos", Hue.Power, new StackPanel { Children = { picks, trace } });
        trace.Hovered = _ => Value();
        rings.Margin = new Thickness(0, 4, 0, 10);
        foreach (var e in new UIElement[] { rings, note, fanBox, traceBox, Pair(new Box("Discos", Hue.Cpu, disks), new Box("Espaço", Hue.Memory, places)) }) all.Children.Add(e);
    }

    public override void Shown()
    {
        base.Shown();
        Motion.Enter(rings.Children.Cast<UIElement>(), 30, 90);
        Motion.Enter(fans.Children.Cast<UIElement>(), 20, 70);
    }

    public override void Update(Reading r)
    {
        var fresh = new List<UIElement>();
        foreach (var s in r.Heats)
        {
            if (!pieces.TryGetValue(s.Id, out var p))
            {
                pieces[s.Id] = p = new Piece { Ring = new Ring(148), Word = Say("", Hue.Text, 13), Range = Say("", Soft, 12) };
                var name = One(Marevo.Core.Loc.T(s.Name).ToUpper(), Hue.Text, 12); name.FontWeight = FontWeights.SemiBold; name.MaxWidth = 160;
                foreach (var t in new[] { name, p.Word, p.Range }) { t.TextAlignment = TextAlignment.Center; t.HorizontalAlignment = HorizontalAlignment.Center; }
                p.Button = new StackPanel { Width = 172, Margin = new Thickness(0, 6, 0, 6), Children = { p.Ring, name, p.Word, p.Range } };
                // O medidor não é clicável; o gráfico de baixo tem o próprio seletor.
                var pick = Flat(new TextBlock { Text = s.Name, FontSize = 12, Foreground = Hue.Text, Margin = new Thickness(6, 0, 6, 0) }, s.Name, () => { chosen = s.Id; Mark(); });
                pick.Uid = s.Id;
                picks.Children.Add(pick);
                rings.Children.Add(p.Button);
                fresh.Add(p.Button);
            }
            p.Low = double.IsNaN(p.Low) ? s.Value : Math.Min(p.Low, s.Value);
            p.High = double.IsNaN(p.High) ? s.Value : Math.Max(p.High, s.Value);
            p.Ring.Set(s);
            p.Word.Text = s.Word;
            p.Range.Text = $"mín. {N(p.Low)}°  máx. {N(p.High)}°";
            AutomationProperties.SetHelpText(p.Button, $"{N(s.Value)} graus, {s.Word}");
        }
        foreach (var gone in pieces.Keys.Where(k => r.Heats.All(s => s.Id != k)).ToList()) { rings.Children.Remove(pieces[gone].Button); pieces.Remove(gone); foreach (var old in picks.Children.OfType<Button>().Where(b => b.Uid == gone).ToList()) picks.Children.Remove(old); }
        if (chosen == null || !pieces.ContainsKey(chosen)) { chosen = r.Heats.FirstOrDefault()?.Id; Mark(); }

        var spinning = r.Fans.ToList();
        if (!double.IsNaN(r.GpuFan)) spinning.Add(new("gpufan", "Placa de vídeo", (int)r.GpuFan));
        foreach (var f in spinning)
        {
            if (!blades.TryGetValue(f.Id, out var b))
            {
                b = blades[f.Id] = new Blade { Propeller = Paint(f.Id), Rpm = Say("", Hue.Text, 17) };
                b.Rpm.FontWeight = FontWeights.SemiBold;
                var name = Field(Data.Settings.FanNames.GetValueOrDefault(f.Id, Marevo.Core.Loc.T(f.Name)), 132, "Nome da ventoinha", _ => { });
                name.Background = Brushes.Transparent; name.BorderThickness = new Thickness(0); name.Padding = new Thickness(0); name.FontSize = 12; name.Foreground = Soft; name.MaxLength = 24;
                name.ToolTip = "Clique para dar um nome";
                name.LostKeyboardFocus += (_, _) =>
                {
                    var text = name.Text.Trim();
                    if (text.Length == 0 || text == f.Name || text == Marevo.Core.Loc.T(f.Name)) { Data.Settings.FanNames.Remove(f.Id); name.Text = Marevo.Core.Loc.T(f.Name); } else Data.Settings.FanNames[f.Id] = text;
                    Data.Save(false);
                };
                b.Root = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 6, 10, 6), Children = { Colored(f.Id, b), new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Children = { b.Rpm, name } } } };
                fans.Children.Add(b.Root);
                fresh.Add(b.Root);
            }
            b.Propeller.Set(f.Rpm);
            b.Rpm.Text = f.Rpm == 0 ? "Parada" : N(f.Rpm) + " rpm";
        }
        foreach (var gone in blades.Keys.Where(k => spinning.All(f => f.Id != k)).ToList()) { fans.Children.Remove(blades[gone].Root); blades.Remove(gone); }
        fanBox.Visibility = spinning.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        fanBox.Value = double.IsNaN(r.GpuPower) ? "" : $"placa de vídeo a {N(r.GpuPower)}% da potência";
        if (fresh.Count > 0) Motion.Enter(fresh);

        note.Text = Reader.Now switch
        {
            Reader.State.Basic => "Leitura básica. Processador, placa-mãe e ventoinhas aparecem quando o Marevo é instalado com a opção “Para todos, com leitura completa”, que pede administrador.",
            Reader.State.Waiting => "Ligando o leitor de sensores…",
            Reader.State.Unsupported => "O fabricante deste computador não entrega estes sensores sem um driver próprio. Aparecem só as peças que o Windows mede.",
            _ => "",
        };
        note.Visibility = note.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        trace.Set(chosen == null ? null : Monitor.History.GetValueOrDefault("heat:" + chosen)?.TakeLast(Monitor.Span), Hue.Power, 100, chosen);
        Value();
        if (DateTime.Now - diskAt > TimeSpan.FromSeconds(30)) { diskAt = DateTime.Now; Disks(); }
    }

    static readonly (string Name, string Hex)[] lights = { ("Arco-íris", "rainbow"), ("Vermelho", "#FF5A4E"), ("Laranja", "#FF9A3D"), ("Amarelo", "#F2CC3D"), ("Verde", "#5CC453"), ("Turquesa", "#3FC1B4"), ("Azul", "#4B95F0"), ("Roxo", "#9384E0"), ("Rosa", "#EE74A6"), ("Branco", "#DCE6E8") };

    static Propeller Paint(string id)
    {
        var hex = Data.Settings.FanColors.GetValueOrDefault(id);
        if (hex == "rainbow") return new Propeller(null);
        if (lights.Any(l => l.Hex == hex)) return new Propeller(new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)));
        return new Propeller(id == "gpufan" ? Hue.Gpu : id == "fan1" ? Hue.Cpu : Teal);
    }

    /// <summary>O Windows não informa a cor da luz de cada ventoinha: a pessoa escolhe a dela com um clique.</summary>
    static Button Colored(string id, Blade b)
    {
        Button button = null;
        void Choose(string hex)
        {
            if (hex == null) Data.Settings.FanColors.Remove(id); else Data.Settings.FanColors[id] = hex;
            Data.Save(false);
            var rpm = b.Propeller.Rpm;
            button.Content = b.Propeller = Paint(id);
            b.Propeller.Set(rpm);
        }
        button = Flat(b.Propeller, "Cor da ventoinha", () =>
        {
            var now = Data.Settings.FanColors.GetValueOrDefault(id);
            Ui.Menu(button, lights.Select(l => (object)Ui.Item(l.Name, () => Choose(l.Hex), check: now == l.Hex)).Append(new Separator()).Append(Ui.Item("Cor do Marevo", () => Choose(null), check: now == null)).ToArray());
        });
        button.ToolTip = "Clique para escolher a cor da luz desta ventoinha";
        return button;
    }

    void Mark() { foreach (var b in picks.Children.OfType<Button>()) b.Tag = b.Uid == chosen ? "on" : null; }

    void Value()
    {
        var s = Monitor.Now.Heats.FirstOrDefault(x => x.Id == chosen);
        var data = Monitor.History.GetValueOrDefault("heat:" + chosen)?.ToArray();
        var ago = trace.Seconds ?? 0;
        traceBox.Value = s == null || data == null || ago >= data.Length ? "" : $"{Marevo.Core.Loc.T(s.Name)}  {N(data[^(ago + 1)], 1)} °C" + (ago > 0 ? Marevo.Core.Loc.F(" há {0} s", ago) : "");
    }

    void Disks()
    {
        disks.Children.Clear(); places.Children.Clear();
        foreach (var d in Sensors.Disks())
        {
            var grade = d.Grade;
            disks.Children.Add(Row(d.Name, $"{(d.Ssd ? "SSD" : "Disco rígido")}, {SizeText(d.Size)}" + (double.IsNaN(d.Temperature) ? "" : $", {N(d.Temperature)} °C") + (double.IsNaN(d.Life) ? "" : $", {N(d.Life)}% de vida"), Say(grade, grade == "Pode falhar" ? Red : grade == "Atenção" ? Hue.Power : Hue.Text)));
        }
        foreach (var d in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
        {
            var part = 1 - (double)d.TotalFreeSpace / Math.Max(1, d.TotalSize);
            var bar = new Grow(part > .95 ? Red : part > .85 ? Hue.Power : Hue.Memory) { Value = part, Margin = new Thickness(0, 6, 0, 12) };
            places.Children.Add(new DockPanel { LastChildFill = true, Children = { Say(string.IsNullOrEmpty(d.VolumeLabel) ? d.Name[..2] : $"{d.VolumeLabel} ({d.Name[..2]})"), new TextBlock { Text = $"{SizeText(d.TotalFreeSpace)} livres de {SizeText(d.TotalSize)}", FontSize = 12, Foreground = Soft, HorizontalAlignment = HorizontalAlignment.Right } } });
            places.Children.Add(bar);
        }
    }
}

// ---------- Histórico ----------

sealed class Past : Screen
{
    static readonly (string Name, string Key, Brush Color, double? Max, Func<double, string> Text, Func<Minute, double> Pick)[] measures =
    {
        ("Processador", "cpu", Hue.Cpu, 100, v => N(v) + "%", m => m.Cpu), ("Temperatura", "heat", Hue.Power, 100, v => N(v) + " °C", m => m.Heat.TryGetValue("cpu", out var t) || m.Heat.TryGetValue("gpu0", out t) ? t : double.NaN),
        ("Placa de vídeo", "gpu", Hue.Gpu, 100, v => N(v) + "%", m => m.Gpu), ("Memória", "memory", Hue.Memory, 100, v => N(v) + "%", m => m.Memory),
        ("Energia", "watts", Hue.Power, null, v => N(v) + " W", Recorder.Watts), ("Baixado", "down", Teal, null, v => SizeText(v) + "/min", m => m.Down),
    };
    readonly Period period = new();
    readonly Activity activity = new();
    readonly StackPanel programs = new(), numbers = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
    readonly Box chartBox;
    readonly List<Button> ranges = new(), kinds = new();
    readonly StackPanel ask, full = new();
    int days = 1, kind;
    List<Minute> data = new();
    DateTime from, loaded;

    public Past()
    {
        var start = Ui.Prominent("Começar a Gravar", () => { Recorder.Enable(true); Which(); _ = LoadAsync(); });
        start.HorizontalAlignment = HorizontalAlignment.Center;
        var words = Say("O histórico guarda, minuto a minuto, uso, temperatura, energia, rede e quais programas ficaram na frente. Fica só neste computador, por 90 dias, e só grava com o Marevo aberto.", Soft);
        words.MaxWidth = 520; words.TextAlignment = TextAlignment.Center; words.Margin = new Thickness(0, 10, 0, 18);
        var title = Say("Quer guardar o histórico?", Hue.Text, 22); title.FontWeight = FontWeights.SemiBold; title.HorizontalAlignment = HorizontalAlignment.Center;
        ask = new StackPanel { Margin = new Thickness(0, 70, 0, 0), Children = { title, words, start } };

        var top = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 8) };
        foreach (var (name, n) in new[] { ("24 horas", 1), ("7 dias", 7), ("30 dias", 30) })
        { var b = Flat(Say(name, null, 12), name, () => { days = n; _ = LoadAsync(); }); b.Tag = n == days ? "on" : null; b.DataContext = n; ranges.Add(b); top.Children.Add(b); }
        var chips = new WrapPanel { Margin = new Thickness(-5, 0, 0, 8) };
        for (var i = 0; i < measures.Length; i++)
        {
            var k = i;
            var b = Flat(new StackPanel { Orientation = Orientation.Horizontal, Children = { new System.Windows.Shapes.Ellipse { Width = 7, Height = 7, Fill = measures[i].Color, Margin = new Thickness(2, 1, 6, 0) }, Say(measures[i].Name, null, 12) } }, measures[i].Name, () => { kind = k; Draw(); });
            kinds.Add(b); chips.Children.Add(b);
        }
        chartBox = new("Ao longo do tempo", Hue.Cpu, new StackPanel { Children = { chips, period } });

        var energy = new StackPanel { Children = {
            Row("Exportar", "Planilha com o período escolhido", Push("Salvar CSV…", Export)), Row("Gravação", "Parar mantém o que já foi guardado", Push("Parar", () => { Recorder.Enable(false); Which(); })),
            Row("Apagar histórico", "Não pode ser desfeito", Push("Apagar…", () => { if (Alert.Show(Window.GetWindow(this), "Apagar todo o histórico do monitor?", "Os registros de uso, temperatura e energia deste computador serão apagados. Isso não pode ser desfeito.", "Apagar", "Cancelar", true)) { Recorder.Clear(); _ = LoadAsync(); } })) } };
        foreach (var e in new UIElement[] { top, numbers, chartBox, Pair(new Box("Programas mais usados", Hue.Cpu, programs), new Box("Quando você usou o computador", Hue.Cpu, activity)), new Box("Dados gravados", Hue.Power, energy) }) full.Children.Add(e);
        all.Children.Add(ask); all.Children.Add(full);
        Which();
    }

    void Which() { var on = Data.Settings.RecordMonitor; ask.Visibility = on ? Visibility.Collapsed : Visibility.Visible; full.Visibility = on ? Visibility.Visible : Visibility.Collapsed; }

    public override void Shown() { Which(); Motion.Enter((Data.Settings.RecordMonitor ? full : ask).Children.Cast<UIElement>()); _ = LoadAsync(); }
    public override void Update(Reading r) { if (Data.Settings.RecordMonitor && DateTime.Now - loaded > TimeSpan.FromMinutes(1)) _ = LoadAsync(true); }

    async Task LoadAsync(bool quiet = false)
    {
        loaded = DateTime.Now;
        from = DateTime.Now.AddDays(-days);
        foreach (var b in ranges) b.Tag = (int)b.DataContext == days ? "on" : null;
        var got = await Recorder.LoadAsync(DateTime.Now.AddDays(-Math.Max(7, days)));
        activity.Set(got);
        data = got.Where(m => m.Time >= from).ToList();
        if (!quiet || period.IsMouseOver == false) Draw();
        Numbers();
        programs.Children.Clear();
        var list = data.SelectMany(m => m.Apps).Where(a => a.Value.Front > 0).GroupBy(a => a.Key).Select(g => (Name: g.Key, Time: g.Sum(a => a.Value.Front))).OrderByDescending(a => a.Time).Take(8).ToList();
        foreach (var (name, time) in list)
        {
            var line = new Grid { Height = 34 };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) }); line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) }); line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(84) });
            var bar = new Grow(Hue.Cpu) { Value = time / list[0].Time, Margin = new Thickness(10, 0, 0, 0) };
            var text = Say(Hours(time), Soft, 12); text.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(bar, 1); Grid.SetColumn(text, 2);
            foreach (var e in new UIElement[] { One(name), bar, text }) line.Children.Add(e);
            programs.Children.Add(line);
        }
        if (list.Count == 0) programs.Children.Add(Say("O primeiro registro aparece depois de um minuto de uso.", Soft));
    }

    void Draw()
    {
        for (var i = 0; i < kinds.Count; i++) kinds[i].Tag = i == kind ? "on" : null;
        var m = measures[kind];
        period.Set(Recorder.Series(data, from, days == 1 ? 144 : days == 7 ? 168 : 180, m.Pick), from, DateTime.Now, m.Color, m.Max, m.Text);
        var values = data.Select(m.Pick).Where(v => !double.IsNaN(v)).ToList();
        chartBox.Value = values.Count == 0 ? "sem leitura" : $"média {m.Text(values.Average())}   máx. {m.Text(values.Max())}";
    }

    void Numbers()
    {
        numbers.Children.Clear();
        var kwh = Recorder.Kwh(data).Values.Sum();
        var measured = kwh > 0;
        foreach (var (name, value) in new[]
        {
            ("Tempo de uso", Hours(data.Sum(m => m.Used))), ("Energia estimada", measured ? N(kwh, 2) + " kWh" : "—"),
            ("Custo", !measured ? "—" : Data.Settings.KwhPrice > 0 ? "R$ " + N(kwh * Data.Settings.KwhPrice, 2) : "informe em Energia"), ("Baixado", SizeText(data.Sum(m => m.Down))),
        })
        {
            var v = Say(value, Hue.Text, 20); v.FontWeight = FontWeights.SemiBold; v.HorizontalAlignment = HorizontalAlignment.Center;
            var n = Say(name, Soft, 12); n.HorizontalAlignment = HorizontalAlignment.Center;
            numbers.Children.Add(new StackPanel { Margin = new Thickness(18, 2, 18, 12), Children = { v, n } });
        }
    }

    void Export()
    {
        var save = new Microsoft.Win32.SaveFileDialog { FileName = Marevo.Core.Loc.T($"Histórico do computador {DateTime.Now:yyyy-MM-dd}.csv"), Filter = Marevo.Core.Loc.T("Planilha CSV|*.csv") };
        if (save.ShowDialog(Window.GetWindow(this)) != true) return;
        try { File.WriteAllText(save.FileName, Recorder.Csv(data), new System.Text.UTF8Encoding(true)); Tell("Planilha salva."); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Tell("Não foi possível salvar nessa pasta."); }
    }
}

// ---------- Rede ----------

sealed class Net : Screen
{
    readonly Dots dots = new("down", Teal, null, "up", Hue.Fps) { Height = 190 };
    readonly Box live, list, stopped, used;
    readonly StackPanel apps = new();
    readonly DayBars bars = new();
    readonly TextBlock usedNote = Say("", Soft, 12), sumText = Say("", Hue.Text, 30), barText = Say("", Soft, 12);
    readonly List<Button> ranges = new();
    int days = 30;
    bool all_;
    readonly StackPanel rows = new(), blocked = new();
    HashSet<string> rules = new(StringComparer.OrdinalIgnoreCase);
    bool busy;
    string shown;
    int tick;

    public Net()
    {
        live = new("Agora", Teal, dots); list = new("Programas conectados", Hue.Cpu, rows); stopped = new("Sem internet por sua escolha", Red, blocked);
        var top = new WrapPanel { Margin = new Thickness(-5, 0, 0, 4) };
        foreach (var (name, n) in new[] { ("Hoje", 1), ("7 dias", 7), ("30 dias", 30) }) { var b = Flat(Say(name, null, 12), name, () => { days = n; _ = UsedAsync(); }); b.DataContext = n; ranges.Add(b); top.Children.Add(b); }
        sumText.FontWeight = FontWeights.SemiBold;
        barText.Margin = new Thickness(0, 0, 0, 6);
        bars.Told = t => barText.Text = t ?? Legend;
        usedNote.Margin = new Thickness(0, 8, 0, 0);
        used = new("Internet usada por programa", Teal, new StackPanel { Children = { top, sumText, barText, bars, apps, usedNote } });
        foreach (var e in new[] { live, used, list, stopped }) all.Children.Add(e);
        stopped.Visibility = Visibility.Collapsed;
    }

    const string Legend = "Embaixo, em turquesa, o que foi baixado; em cima, em rosa, o que foi enviado.";
    public override void Shown() { base.Shown(); tick = 0; _ = RulesAsync(); _ = UsedAsync(); }

    int asked;
    /// <summary>O Windows guarda esta conta por cerca de 30 a 60 dias, mesmo com o navegador fechado.</summary>
    async Task UsedAsync()
    {
        var turn = ++asked;
        foreach (var b in ranges) b.Tag = (int)b.DataContext == days ? "on" : null;
        if (apps.Children.Count == 0) { sumText.Text = "Somando…"; barText.Text = Legend; }
        try
        {
            var (perApp, perDay) = (Traffic.AppsAsync(DateTime.Today.AddDays(1 - days)), Traffic.DaysAsync(days));
            var (got, daily) = (await perApp, await perDay);
            if (turn != asked) return; // a pessoa já escolheu outro período
            bars.Visibility = barText.Visibility = days > 1 ? Visibility.Visible : Visibility.Collapsed;
            if (days > 1) bars.Set(daily);
            var total = got.Sum(a => a.Total);
            sumText.Text = SizeText(total);
            used.Value = $"↓ {SizeText(got.Sum(a => a.Down))}   ↑ {SizeText(got.Sum(a => a.Up))}";
            Draw(got, total);
        }
        catch (Exception ex) { Data.Log(ex); sumText.Text = "—"; usedNote.Text = "O Windows não respondeu. Tente de novo."; }
    }

    void Draw(List<AppTraffic> got, double total)
    {
        apps.Children.Clear();
        foreach (var a in got.Take(all_ ? 200 : 12))
        {
            var g = new Grid { MinHeight = 44 };
            foreach (var w in new[] { new GridLength(34), new GridLength(1.2, GridUnitType.Star), new GridLength(1.3, GridUnitType.Star), new GridLength(84), new GridLength(46) }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
            FrameworkElement icon = a.Icon != null ? new Image { Source = a.Icon, Width = 20, Height = 20 } : Ui.Icon(a.Id.Length == 0 ? Ui.Gear : Ui.Globe, 18);
            icon.HorizontalAlignment = HorizontalAlignment.Left; icon.VerticalAlignment = VerticalAlignment.Center;
            var size = Say(SizeText(a.Total)); size.FontWeight = FontWeights.SemiBold;
            var share = Say(total > 0 ? a.Total / total < .01 ? "<1%" : N(100 * a.Total / total) + "%" : "", Soft, 12);
            size.HorizontalAlignment = share.HorizontalAlignment = HorizontalAlignment.Right;
            var i = 0;
            foreach (var e in new FrameworkElement[] { icon, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { One(a.Name), One($"↓ {SizeText(a.Down)}   ↑ {SizeText(a.Up)}", Soft, 12) } }, new Grow(Teal) { Value = a.Total / Math.Max(1, got[0].Total), Margin = new Thickness(12, 0, 0, 0) }, size, share }) { Grid.SetColumn(e, i++); g.Children.Add(e); }
            apps.Children.Add(new Border { Child = g, BorderBrush = Track, BorderThickness = new Thickness(0, 1, 0, 0), ToolTip = a.Path ?? a.Name });
        }
        if (got.Count > 12) { var more = Push(all_ ? "Mostrar Menos" : $"Mostrar Todos ({got.Count})", () => { all_ = !all_; Draw(got, total); }); more.HorizontalAlignment = HorizontalAlignment.Center; more.Margin = new Thickness(0, 10, 0, 0); apps.Children.Add(more); }
        usedNote.Text = got.Count == 0 ? "O Windows ainda não tem registros deste período." : "Quem conta é o Windows, inclusive com o Marevo fechado. O Marevo entra na linha Microsoft Edge WebView2, junto de outros programas que usam o mesmo motor.";
        if (!all_) Motion.Enter(apps.Children.Cast<UIElement>().Take(12), 10, 30);
    }
    async Task RulesAsync() { rules = await Task.Run(WindowsInfo.Blocked); shown = null; tick = 0; }

    public override void Update(Reading r)
    {
        live.Value = $"↓ {SizeText(r.Down)}/s   ↑ {SizeText(r.Up)}/s";
        dots.Update();
        if (tick++ % 3 == 0 && !busy) _ = ListAsync();
    }

    async Task ListAsync()
    {
        busy = true;
        try
        {
            var talkers = await Task.Run(WindowsInfo.Talkers);
            list.Value = Ui.Count(talkers.Sum(t => t.Connections), "conexão", "conexões");
            var key = string.Join("|", talkers.Select(t => t.Name + t.Connections)) + string.Join("|", rules);
            if (key == shown || rows.IsKeyboardFocusWithin) return; // não tira o botão de baixo do dedo
            var first = shown == null;
            shown = key;
            rows.Children.Clear();
            foreach (var t in talkers.Take(40))
            {
                Button b = null;
                if (WindowsInfo.CanBlock(t.Path) && !rules.Contains(t.Path)) { b = Push("Bloquear…", () => _ = Busy(b, () => ChangeAsync(t.Name, t.Path, true))); AutomationProperties.SetName(b, Marevo.Core.Loc.T("Bloquear a internet de ") + t.Name); }
                var row = Row(t.Name, Ui.Count(t.Connections, "conexão", "conexões") + ": " + string.Join(", ", t.Addresses.Take(3)) + (t.Addresses.Count > 3 ? Marevo.Core.Loc.F(" e mais {0}", t.Addresses.Count - 3) : ""), b);
                row.ToolTip = string.Join("\n", t.Addresses.Take(30));
                rows.Children.Add(row);
            }
            if (first) Motion.Enter(rows.Children.Cast<UIElement>().Take(14), 10, 30);
            blocked.Children.Clear();
            foreach (var path in rules)
            {
                Button b = null;
                b = Push("Liberar", () => _ = Busy(b, () => ChangeAsync(Path.GetFileNameWithoutExtension(path), path, false)));
                blocked.Children.Add(Row(Path.GetFileNameWithoutExtension(path), path, b));
            }
            stopped.Visibility = rules.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        catch (Exception ex) { Data.Log(ex); }
        finally { busy = false; }
    }

    async Task ChangeAsync(string name, string path, bool block)
    {
        if (block && !Alert.Show(Window.GetWindow(this), $"Bloquear a internet de “{name}”?", "O Firewall do Windows vai impedir este programa de usar a rede, mesmo com o Marevo fechado. O Windows pedirá sua permissão, e você pode liberar por aqui quando quiser.", "Bloquear", "Cancelar", true)) return;
        var ok = await WindowsInfo.BlockAsync(path, block);
        Tell(ok ? block ? $"{name} está sem internet." : $"{name} pode usar a internet." : "Nada mudou.");
        await RulesAsync();
    }
}

// ---------- Manutenção ----------

sealed class Care : Screen
{
    readonly StackPanel updates = new(), drivers = new(), problems = new(), sessions = new(), programs = new();
    readonly Box updateBox, driverBox, problemBox, sessionBox, programBox;
    readonly Button search, searchDrivers;
    List<Program> installed = new();
    bool loaded;

    public Care()
    {
        search = Push("Procurar", () => _ = Busy(search, UpdatesAsync));
        searchDrivers = Push("Procurar Novos", () => _ = Busy(searchDrivers, NewDriversAsync));
        var filter = Field("", 220, "Filtrar programas", _ => { });
        filter.HorizontalAlignment = HorizontalAlignment.Left; filter.Margin = new Thickness(0, 0, 0, 8);
        filter.TextChanged += (_, _) => Programs(filter.Text);
        updateBox = new("Programas com versão nova", Hue.Memory, new StackPanel { Children = { Row("Catálogo da Microsoft (winget)", "Consulta a internet só quando você pede", search), Scroll(updates, 300) } });
        driverBox = new("Drivers", Hue.Gpu, new StackPanel { Children = { Row("Windows Update", "Procura drivers mais novos para as suas peças", searchDrivers), Scroll(drivers, 300) } });
        problemBox = new("Problemas nos últimos 30 dias", Red, Scroll(problems, 340));
        sessionBox = new("Quando o computador ficou ligado", Hue.Power, Scroll(sessions, 340));
        programBox = new("Programas instalados", Hue.Cpu, new StackPanel { Children = { filter, Scroll(programs, 340) } });
        foreach (var e in new UIElement[] { Pair(problemBox, sessionBox), Pair(updateBox, driverBox), programBox }) all.Children.Add(e);
    }

    public override void Update(Reading r) { }
    public override void Shown() { base.Shown(); if (!loaded) { loaded = true; _ = LoadAsync(); } }

    async Task LoadAsync()
    {
        async Task Part(StackPanel to, Func<Task> job)
        {
            to.Children.Add(Say("Lendo…", Soft));
            try { await job(); } catch (Exception ex) { Data.Log(ex); to.Children.Clear(); to.Children.Add(Say("O Windows não respondeu.", Soft)); }
        }
        await Task.WhenAll(
            Part(problems, async () =>
            {
                var list = await WindowsInfo.ProblemsAsync(30);
                // O mesmo programa que fechou várias vezes vira uma linha só.
                var groups = list.GroupBy(p => p.Title).OrderByDescending(g => g.Max(p => p.When)).ToList();
                Fill(problems, groups.Take(40).Select(g => Row(g.Key, Day(g.Max(p => p.When)) + (g.First().Detail.Length > 0 ? ". " + Detail(g.First().Detail) : ""), g.Count() > 1 ? Say(Marevo.Core.Loc.F("{0} vezes", g.Count()), Soft, 12) : null)), "Nenhum problema registrado.");
                problemBox.Value = list.Count == 0 ? "" : Ui.Count(list.Count, "registro", "registros");
            }),
            Part(sessions, async () =>
            {
                var list = await WindowsInfo.SessionsAsync(30);
                Fill(sessions, list.Take(60).Select(s => Row(s.Start.ToString("dd/MM, HH:mm") + (s.End is { } e ? Marevo.Core.Loc.T(" até ") + e.ToString(e.Date == s.Start.Date ? "HH:mm" : "dd/MM, HH:mm") : s.Now ? Marevo.Core.Loc.T(" até agora") : ""), s.Clean || s.Now ? null : "Terminou sem encerrar o Windows",
                    Say(s.End is { } end ? Hours((end - s.Start).TotalSeconds) : s.Now ? Hours((DateTime.Now - s.Start).TotalSeconds) : "", Soft, 12))), "O Windows não guardou registros.");
            }),
            Part(drivers, async () =>
            {
                var list = await WindowsInfo.DriversAsync();
                Fill(drivers, list.Select(d => Row(d.Name, $"{d.Maker}, versão {d.Version}", d.Date is { } t ? Say(t.ToString("MM/yyyy"), Soft, 12) : null)), "Todos os drivers são do próprio Windows.");
                driverBox.Value = Ui.Count(list.Count, "driver", "drivers");
            }),
            Part(programs, async () => { installed = await WindowsInfo.ProgramsAsync(); programBox.Value = Ui.Count(installed.Count, "programa", "programas"); Programs(""); }));
    }

    static void Fill(StackPanel to, IEnumerable<UIElement> rows, string empty)
    {
        to.Children.Clear();
        foreach (var r in rows) to.Children.Add(r);
        if (to.Children.Count == 0) to.Children.Add(Say(empty, Soft));
        Motion.Enter(to.Children.Cast<UIElement>().Take(12), 10, 35);
    }

    static string Detail(string text) => text.StartsWith("Registro WHEA ") ? Marevo.Core.Loc.F("Registro WHEA {0}", text[14..]) : text.StartsWith("Módulo ") ? Marevo.Core.Loc.T("Módulo ") + text[7..] : Marevo.Core.Loc.T(text);

    static string Day(DateTime t) => t.Date == DateTime.Today ? Marevo.Core.Loc.F("Hoje, {0}", t.ToString("HH:mm")) : t.Date == DateTime.Today.AddDays(-1) ? Marevo.Core.Loc.F("Ontem, {0}", t.ToString("HH:mm")) : t.ToString("dd/MM, HH:mm");

    void Programs(string text)
    {
        programs.Children.Clear();
        foreach (var p in installed.Where(p => text.Length == 0 || (p.Name + " " + p.Maker).Contains(text, StringComparison.CurrentCultureIgnoreCase))) programs.Children.Add(Row(p.Name, p.Maker, Say(p.Version, Soft, 12)));
    }

    async Task UpdatesAsync()
    {
        updates.Children.Clear();
        updates.Children.Add(Say("Procurando… costuma levar alguns segundos.", Soft));
        List<Update> list;
        try { list = await WindowsInfo.UpdatesAsync(); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or TimeoutException)
        { updates.Children.Clear(); updates.Children.Add(Say(ex is TimeoutException ? "O winget demorou demais. Tente de novo." : "O winget não está neste computador. Ele vem no “Instalador de Aplicativo”, da Microsoft Store.", Soft)); return; }
        updateBox.Value = list.Count == 0 ? "" : Ui.Count(list.Count, "atualização", "atualizações");
        Fill(updates, list.Select(u =>
        {
            Button b = null;
            b = Push("Atualizar…", () => _ = Busy(b, async () =>
            {
                if (!Alert.Show(Window.GetWindow(this), $"Atualizar “{u.Name}”?", $"O winget vai baixar a versão {u.Available} do fabricante e instalar. O Windows pode pedir sua permissão. Feche o programa antes.", "Atualizar", "Cancelar")) return;
                b.Content = "Atualizando…";
                var ok = await WindowsInfo.UpgradeAsync(u);
                b.Content = ok ? "Atualizado" : "Tentar de Novo";
                Tell(ok ? $"{u.Name} foi atualizado." : $"{u.Name} não foi atualizado.");
            }));
            return (UIElement)Row(u.Name, $"{(u.Version == "Unknown" ? "versão atual desconhecida" : u.Version)} → {u.Available}", b);
        }), "Nenhuma versão nova encontrada.");
    }

    async Task NewDriversAsync()
    {
        var list = await WindowsInfo.NewDriversAsync();
        if (list.Count == 0) { Tell("O Windows Update não tem drivers mais novos."); return; }
        if (Alert.Show(Window.GetWindow(this), Ui.Count(list.Count, "driver novo", "drivers novos"), string.Join("\n", list.Take(8)) + "\n\nA instalação é feita pelo Windows Update, em Atualizações opcionais.", "Abrir o Windows Update", "Agora Não")) Machine.OpenSettings("windowsupdate-optionalupdates");
    }
}
