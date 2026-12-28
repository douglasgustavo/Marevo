using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Marevo.Core;
using Monitor = Marevo.Core.Monitor;
using static Marevo.UI.Hue;

namespace Marevo.UI;

/// <summary>Uma medida de uma peça: o valor de agora e a chave do histórico dela.</summary>
sealed record Measure(string Name, string Key, Func<Reading, double> Now, Func<double, string> Text, double? Max = null);

/// <summary>Uma peça do computador: os números dela e um gráfico do que estiver escolhido.</summary>
sealed class PartCard : Grid
{
    readonly Box box;
    readonly Trace trace = new() { Height = 96, Margin = new Thickness(0, 4, 0, 0) };
    readonly WrapPanel numbers = new() { Margin = new Thickness(-8, 0, 0, 0) };
    readonly List<(Measure Measure, Button Button, TextBlock Value)> items = new();
    readonly TextBlock foot = new() { FontSize = 12, Foreground = Soft, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
    readonly Brush color;
    Measure chosen;
    public string Note { set { foot.Text = value; foot.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible; } }

    public PartCard(string title, Brush color, params Measure[] measures)
    {
        this.color = color;
        box = new Box(title, color, new StackPanel { Children = { numbers, trace, foot } });
        Children.Add(box);
        Note = null;
        foreach (var m in measures)
        {
            var value = new TextBlock { FontSize = 19, FontWeight = FontWeights.SemiBold, Foreground = Hue.Text };
            var button = Flat(new StackPanel { Margin = new Thickness(4, 1, 6, 1), Children = { value, new TextBlock { Text = m.Name, FontSize = 12, Foreground = Soft } } }, Marevo.Core.Loc.T(title) + ", " + Marevo.Core.Loc.T(m.Name), () => { chosen = m; Draw(); });
            button.ToolTip = Marevo.Core.Loc.T("Mostrar {0} no gráfico").Replace("{0}", Marevo.Core.Loc.T(m.Name).ToLower());
            button.Visibility = Visibility.Collapsed;
            items.Add((m, button, value));
            numbers.Children.Add(button);
        }
        trace.Hovered = _ => Head();
    }

    public void Update(Reading r)
    {
        foreach (var (m, button, value) in items)
        {
            var v = m.Now(r);
            // Só aparece o que este computador informa.
            if (double.IsNaN(v)) { if (button.IsVisible) value.Text = "—"; continue; }
            button.Visibility = Visibility.Visible;
            value.Text = m.Text(v);
            AutomationProperties.SetHelpText(button, value.Text);
            chosen ??= m;
        }
        Visibility = chosen == null ? Visibility.Collapsed : Visibility.Visible;
        Draw();
    }

    /// <summary>Mostra o uso no gráfico, rola até a peça e acende a borda dela por um instante.</summary>
    public void Point()
    {
        if (items.FirstOrDefault(i => i.Measure.Name is "Uso" or "Em uso" && i.Measure.Max == 100).Measure is { } use) { chosen = use; Draw(); }
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () => BringIntoView());
        if (!Theme.Motion) return;
        var glow = new Border { BorderBrush = color, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 8, 0, 10), Opacity = 0, IsHitTestVisible = false };
        Children.Insert(0, glow); // atrás do título, que tem fundo próprio
        var a = new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(700)) { BeginTime = TimeSpan.FromMilliseconds(450), AutoReverse = true, EasingFunction = Motion.Natural };
        a.Completed += (_, _) => Children.Remove(glow);
        glow.BeginAnimation(OpacityProperty, a);
    }

    void Draw()
    {
        if (chosen == null) return;
        foreach (var i in items) i.Button.Tag = i.Measure == chosen ? "on" : null;
        trace.Set(Monitor.History.GetValueOrDefault(chosen.Key)?.TakeLast(Monitor.Span), color, chosen.Max, chosen.Key);
        Head();
    }

    void Head()
    {
        var data = Monitor.History.GetValueOrDefault(chosen.Key)?.TakeLast(Monitor.Span).Where(v => !double.IsNaN(v)).ToArray();
        if (data is not { Length: > 0 }) { box.Value = ""; return; }
        var all = Monitor.History[chosen.Key].ToArray();
        box.Value = trace.Seconds is { } ago and > 0 && ago < all.Length ? $"há {ago} s  {chosen.Text(all[^(ago + 1)])}" : $"{chosen.Name}: mín. {chosen.Text(data.Min())}  máx. {chosen.Text(data.Max())}";
    }
}

/// <summary>Frequência, consumo, tensão e uso de cada peça, com gráfico.</summary>
sealed class Parts : Screen
{
    readonly PartCard cpu, gpu, memory, board, battery;
    readonly Dictionary<int, PartCard> disks = new();
    readonly StackPanel diskPlace = new(), files = new(), wireless = new();
    readonly Box wirelessBox;
    int tick;
    Visibility seen = Visibility.Visible;
    double speed = double.NaN;

    static double Heat(Reading r, string id) => r.Heats.FirstOrDefault(h => h.Id == id)?.Value ?? double.NaN;
    static double Volt(Reading r, string name) => r.Volts.Where(v => v.Name == name).Select(v => v.Value).DefaultIfEmpty(double.NaN).First();
    static string Degrees(double v) => N(v) + " °C";
    static string Percent(double v) => N(v) + "%";
    static string Volts(double v) => N(v, 2) + " V";
    static string Watts(double v) => N(v, v < 10 ? 1 : 0) + " W";
    static string Mega(double v) => v >= 1000 ? N(v / 1000, 2) + " GHz" : N(v) + " MHz";
    static string Speed(double v) => SizeText(v) + "/s";

    public Parts()
    {
        cpu = new("Processador", Hue.Cpu, new("Frequência", "ghz", r => r.Clock, v => N(v, 2) + " GHz"), new("Uso", "cpu", r => r.Cpu, Percent, 100), new("Consumo", "watts", r => r.Watts, Watts),
            new("Tensão", "volts:Processador", r => Volt(r, "Processador"), Volts), new("Temperatura", "heat:cpu", r => Heat(r, "cpu"), Degrees, 100));
        gpu = new("Placa de vídeo", Hue.Gpu, new("Frequência", "gpu-clock", r => r.GpuClock, Mega), new("Memória dela", "gpu-memory", r => r.GpuMemoryClock, Mega), new("Uso", "gpu", r => r.Gpu, Percent, 100),
            new("Consumo", "gpu-watts", r => r.Power.FirstOrDefault(d => d.Key == "gpu")?.Watts ?? double.NaN, v => "~" + Watts(v)), new("Tensão", "gpu-volts", r => r.GpuVolts, Volts),
            new("Temperatura", "heat:gpu0", r => Heat(r, "gpu0"), Degrees, 100), new("Em uso", "vram", r => r.GpuMemory > 0 ? r.GpuMemory / 1048576.0 : double.NaN, v => SizeText(v * 1048576)));
        memory = new("Memória", Hue.Memory, new("Em uso", "memory", r => r.MemoryTotal > 0 ? 100.0 * r.Memory / r.MemoryTotal : double.NaN, Percent, 100), new("Frequência", "ram-clock", _ => speed, v => N(v) + " MT/s"),
            new("Marevo", "own", r => r.OwnMemory / 1048576.0, v => SizeText(v * 1048576)));
        board = new("Placa-mãe", Teal, new("Temperatura", "heat:board", r => Heat(r, "board"), Degrees, 100), new("Linha de 3,3 V", "volts:Linha de 3,3 V", r => Volt(r, "Linha de 3,3 V"), Volts, 5),
            new("3,3 V em espera", "volts:3,3 V em espera", r => Volt(r, "3,3 V em espera"), Volts, 5), new("Bateria da placa", "volts:Bateria da placa", r => Volt(r, "Bateria da placa"), Volts, 5));
        battery = new("Bateria", Hue.Memory, new("Carga", "battery", r => r.Battery?.Percent ?? double.NaN, Percent, 100), new("Energia", "battery-watts", r => r.Battery?.Watts ?? double.NaN, Watts));
        wirelessBox = new("Aparelhos sem fio", Teal, wireless) { Visibility = Visibility.Collapsed };
        foreach (var e in new UIElement[] { battery, Pair(cpu, gpu), Pair(memory, board), diskPlace, new Box("Programas que mais leram e gravaram", Hue.Power, files), wirelessBox }) all.Children.Add(e);
        _ = MemoryAsync();
    }

    public override void Shown() { base.Shown(); tick = 0; _ = WirelessAsync(); }

    string wanted;

    /// <summary>Destaca uma peça; se ainda não há leitura, espera a primeira.</summary>
    public void Point(string part) { wanted = part; if (Monitor.Now.Cores.Length > 0) Point(); }
    void Point() { var card = wanted switch { "cpu" => cpu, "gpu" => gpu, _ => memory }; wanted = null; card.Point(); }

    async Task MemoryAsync()
    {
        try
        {
            var ram = await WindowsInfo.MemoryAsync();
            if (ram.Count == 0) return;
            if (ram.Max(m => m.Speed) is > 0 and var v) speed = v;
            memory.Note = string.Join(", ", ram.GroupBy(m => (m.Size, m.Kind, m.Maker)).Select(g => $"{g.Count()}× {SizeText(g.Key.Size)} {g.Key.Kind} {g.Key.Maker}".Trim())) + Marevo.Core.Loc.T(". A frequência é a que está configurada; ela não muda com o uso.");
        }
        catch (Exception ex) { Data.Log(ex); }
    }

    async Task WirelessAsync()
    {
        var list = await Wireless.ReadAsync();
        wireless.Children.Clear();
        foreach (var (name, level) in list) wireless.Children.Add(Row(name, null, Say(level + "%", level < 20 ? Red : Hue.Text)));
        wirelessBox.Visibility = list.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    public override void Update(Reading r)
    {
        if (!double.IsNaN(speed)) { if (!Monitor.History.TryGetValue("ram-clock", out var q)) Monitor.History["ram-clock"] = q = new(); q.Enqueue(speed); while (q.Count > Monitor.Span) q.Dequeue(); }
        foreach (var c in new[] { cpu, gpu, memory, board, battery }) c.Update(r);
        if (r.Battery is { } b)
            battery.Note = $"{(b.Charging ? "Carregando" : b.Discharging ? "Usando a bateria" : "Na tomada")}." + (double.IsNaN(b.Health) ? "" : $" Saúde: {N(b.Health)}% da capacidade de fábrica ({N(b.Full, 1)} de {N(b.Design, 1)} Wh).");
        if (board.Visibility != seen) { seen = board.Visibility; Relay(); }
        cpu.Note = double.IsNaN(Volt(r, "Processador")) && Reader.Now == Reader.State.Basic ? "Tensão e temperatura aparecem com a instalação “Para todos, com leitura completa”." : null;
        Disks(r);
        if (tick++ % 5 == 0) Files(r);
        if (wanted != null) Point();
    }

    void Disks(Reading r)
    {
        var known = Sensors.Disks();
        if (known.Any(d => !disks.ContainsKey(d.Number)))
        {
            disks.Clear(); diskPlace.Children.Clear();
            var cards = new List<PartCard>();
            foreach (var d in known)
            {
                var n = d.Number;
                var card = new PartCard(d.Name, Hue.Power, new("Em uso", "busy" + n, x => x.Disks.TryGetValue(n, out var v) ? v.Busy : double.NaN, Percent, 100), new("Lendo", "read" + n, x => x.Disks.TryGetValue(n, out var v) ? v.Read : double.NaN, Speed),
                    new("Gravando", "write" + n, x => x.Disks.TryGetValue(n, out var v) ? v.Write : double.NaN, Speed), new("Temperatura", "heat:disk" + n, x => Heat(x, "disk" + n), Degrees, 100));
                disks[n] = card; cards.Add(card);
            }
            for (var i = 0; i < cards.Count; i += 2) diskPlace.Children.Add(i + 1 < cards.Count ? Pair(cards[i], cards[i + 1]) : cards[i]);
            Motion.Enter(diskPlace.Children.Cast<UIElement>());
        }
        foreach (var d in known)
        {
            if (!disks.TryGetValue(d.Number, out var card)) continue;
            card.Update(r);
            var facts = new List<string> { Marevo.Core.Loc.F("Saúde: {0}", Marevo.Core.Loc.T(d.Grade)), Marevo.Core.Loc.F(d.Ssd ? "SSD de {0}" : "disco rígido de {0}", SizeText(d.Size)) };
            if (!double.IsNaN(d.Life)) facts.Add(Marevo.Core.Loc.F("{0}% de vida restante", N(d.Life)));
            if (!double.IsNaN(d.Hours)) facts.Add(Marevo.Core.Loc.F("{0} horas ligado", N(d.Hours)));
            if (!double.IsNaN(d.Written)) facts.Add(Marevo.Core.Loc.F("{0} TB já gravados", N(d.Written / 1e12, 1)));
            if (!double.IsNaN(d.Bad)) facts.Add(d.Bad == 0 ? Marevo.Core.Loc.T("nenhum setor com defeito") : Marevo.Core.Loc.F("{0} setores trocados por defeito", N(d.Bad)));
            card.Note = string.Join(", ", facts) + ".";
        }
    }

    void Files(Reading r)
    {
        files.Children.Clear();
        var list = r.Computer.Where(u => u.Read + u.Write > 1 << 20 && u.Name != "Sistema").OrderByDescending(u => u.Read + u.Write).Take(6).ToList();
        foreach (var u in list)
            files.Children.Add(Row(u.Name, null, Say(Marevo.Core.Loc.F("{0} lidos   {1} gravados", SizeText(u.Read), SizeText(u.Write)), Soft, 12)));
        files.Children.Add(new TextBlock { Text = "Desde que cada programa foi aberto.", FontSize = 12, Foreground = Soft, Margin = new Thickness(0, 6, 0, 0) });
    }
}

/// <summary>Quanto cada peça gasta, quanto isso custa e o total.</summary>
sealed class EnergyScreen : Screen
{
    sealed class Line { public Grow Bar; public TextBlock Now, Kwh, Money, How; public Border Root; }
    static readonly Dictionary<string, Brush> colors = new() { ["cpu"] = Hue.Cpu, ["gpu"] = Hue.Gpu, ["board"] = Teal, ["memory"] = Hue.Memory, ["disks"] = Hue.Power, ["loss"] = Calm, ["screens"] = Hue.Fps, ["other"] = Soft, ["rest"] = Teal };
    readonly TextBlock watts = Say("—", Hue.Text, 44), hour = Say("", Soft, 13), total = Say("", Hue.Text, 30), totalKwh = Say("", Soft), forecast = Say("", Soft, 12), since = Say("", Soft, 12);
    readonly Trace trace = new() { Height = 110 };
    readonly StackPanel rows = new();
    readonly Dictionary<string, Line> lines = new();
    readonly List<Button> ranges = new();
    readonly Box traceBox;
    readonly Border ask;
    readonly TextBox card;
    readonly StackPanel supply = new(), screens = new();

    /// <summary>Uma linha por monitor: o tamanho já vem preenchido, a pessoa confirma o tipo.</summary>
    void Screens()
    {
        screens.Children.Clear();
        foreach (var d in Displays.Now.Where(d => !d.Internal))
        {
            void Save(Action<DisplayChoice> change)
            {
                var c = Displays.Choice(d);
                change(c);
                Data.Settings.Displays[d.Id] = c;
                Data.Save(false);
            }
            var end = new StackPanel { Orientation = Orientation.Horizontal };
            var kinds = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            foreach (var (key, name) in Displays.Kinds.Select(k => (k.Key, k.Name)))
            {
                var b = Flat(Say(name, null, 12), $"{d.Name}: {Marevo.Core.Loc.T(name)}", () =>
                {
                    Save(c => c.Kind = key);
                    foreach (Button o in kinds.Children) o.Tag = (string)o.CommandParameter == key ? "on" : null;
                });
                b.CommandParameter = key;
                b.Tag = Displays.Choice(d).Kind == key ? "on" : null;
                if (key is "led" or "lcdled") b.ToolTip = "Monitor atual (IPS, VA ou TN). LED e LCD atual são a mesma coisa: LCD iluminado por LED";
                if (key == "lcd") b.ToolTip = "Só os antigos, mais grossos, iluminados por lâmpada fluorescente";
                kinds.Children.Add(b);
            }
            end.Children.Add(kinds);
            end.Children.Add(Field(Num(Math.Round(Displays.Size(d), 1)), 90, $"Tamanho de {d.Name} em polegadas", t => Save(c => c.Inches = Parse(t) is >= 5 and <= 120 and var v ? v : 0)));
            screens.Children.Add(Row($"Monitor {(d.Name == "Monitor" ? "" : d.Name)}".Trim() + ", em polegadas", "Tamanho informado pelo próprio monitor. Confirme o tipo da tela", end));
            screens.Children.Add(Row("Consumo do monitor, em watts", "Opcional: se você sabe o número, ele vale no lugar da estimativa. Vazio para calcular",
                Field(Displays.Choice(d).Watts is > 0 and var w ? Num(w) : "", 90, $"Consumo de {d.Name} em watts", t => Save(c => c.Watts = Parse(t) is >= 1 and <= 1000 and var v ? v : 0))));
        }
    }
    int range;
    DateTime loaded;
    List<Minute> data = new();
    Dictionary<string, double> kwh = new();

    static bool Recording => Data.Settings.RecordMonitor;
    static string Num(double v) => v == 0 ? "" : v.ToString("0.##");
    static double Parse(string t) => double.TryParse(t.Replace("R$", "").Replace('.', ',').Trim(), System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.GetCultureInfo("pt-BR"), out var v) && v is >= 0 and < 100000 ? v : 0;
    static string Money(double kwh) => Data.Settings.KwhPrice > 0 ? "R$ " + N(kwh * Data.Settings.KwhPrice, 2) : "—";

    public EnergyScreen()
    {
        watts.FontWeight = total.FontWeight = FontWeights.SemiBold;
        foreach (var t in new[] { watts, hour }) { t.HorizontalAlignment = HorizontalAlignment.Center; t.TextAlignment = TextAlignment.Center; }
        traceBox = new("Consumo agora", Hue.Power, new StackPanel { Children = { watts, hour, trace } });
        trace.Hovered = _ => Head();

        var price = Field(Num(Data.Settings.KwhPrice), 90, "Preço do quilowatt-hora em reais", t => { Data.Settings.KwhPrice = Parse(t); Data.Save(false); Show(); });
        var other = Field(Num(Data.Settings.OtherWatts), 90, "Watts de outros aparelhos", t => { Data.Settings.OtherWatts = Parse(t); Data.Save(false); });
        card = Field(Num(Data.Settings.GpuWatts), 90, "Limite da placa de vídeo em watts", t => { Data.Settings.GpuWatts = Parse(t); Data.Save(false); });
        var size = Field(Num(Data.Settings.SupplyWatts), 90, "Potência da fonte em watts", t => { Data.Settings.SupplyWatts = Parse(t); Data.Save(false); });
        var seals = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        foreach (var (key, name) in Energy.Seals.Select(s => (s.Key, s.Name)).Prepend(("", "Não sei")))
        {
            var b = Flat(Say(name, null, 12), "Selo da fonte: " + name, () =>
            {
                Data.Settings.SupplySeal = key; Data.Save(false);
                foreach (Button o in seals.Children) o.Tag = (string)o.CommandParameter == key ? "on" : null;
            });
            b.CommandParameter = key;
            b.Tag = Data.Settings.SupplySeal == key ? "on" : null;
            seals.Children.Add(b);
        }
        supply.Children.Add(Row("Selo 80 Plus da fonte", "Está na etiqueta da fonte. Sem ele, a perda é só aproximada", seals));
        supply.Children.Add(Row("Potência da fonte, em watts", "Vazio supõe 500 W. Quanto maior a sobra, menor a eficiência", size));
        var settings = new StackPanel { Children = {
            Row("Preço do kWh, em reais", "Está na conta de luz. Exemplo: 0,95", price),
            screens,
            Row("Outros aparelhos, em watts", "Opcional: caixa de som, roteador, luminária. Não inclua o monitor", other),
            Row("Limite da placa de vídeo, em watts", "Vazio usa o valor de fábrica do modelo", card), supply } };

        var start = Ui.Prominent("Começar a Gravar", () => { Recorder.Enable(true); _ = LoadAsync(); });
        start.VerticalAlignment = VerticalAlignment.Center;
        ask = Row("Somar por dia e por mês", "Grava o consumo enquanto o Marevo está aberto. Fica só neste computador, por 90 dias", start);
        ask.BorderThickness = new Thickness(0); ask.Margin = new Thickness(0, 0, 0, 6);

        var top = new WrapPanel { Margin = new Thickness(-5, 0, 0, 6) };
        foreach (var (name, i) in new[] { "Hoje", "7 dias", "Este mês", "30 dias" }.Select((n, i) => (n, i)))
        { var b = Flat(Say(name, null, 12), name, () => { range = i; _ = LoadAsync(); }); ranges.Add(b); top.Children.Add(b); }

        var sum = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
        var words = new StackPanel { Children = { Say("Total", Hue.Text, 16), totalKwh } };
        total.HorizontalAlignment = HorizontalAlignment.Right;
        DockPanel.SetDock(total, Dock.Right); sum.Children.Add(total); sum.Children.Add(words);
        forecast.Margin = new Thickness(0, 6, 0, 0); since.Margin = new Thickness(0, 6, 0, 0);
        var note = Say("“Medido” vem de um medidor do computador. “Calculado” é uma estimativa e pode variar; só um medidor de tomada dá o valor exato.", Soft, 12);
        note.Margin = new Thickness(0, 8, 0, 0);
        var table = new Box("Gasto de cada parte", Hue.Power, new StackPanel { Children = { ask, top, rows, new Border { BorderBrush = Edge, BorderThickness = new Thickness(0, 1, 0, 0), Margin = new Thickness(0, 4, 0, 0), Child = sum }, forecast, since, note } });
        Screens();
        void Again() => Dispatcher.BeginInvoke(Screens);
        Loaded += (_, _) => { Displays.Changed -= Again; Displays.Changed += Again; Screens(); };
        Unloaded += (_, _) => Displays.Changed -= Again;
        // Cada campo já grava ao sair dele; o botão grava na hora e diz que gravou.
        var state = Say("", Soft, 12);
        state.VerticalAlignment = VerticalAlignment.Center;
        var keep = Ui.Prominent("Salvar", () =>
        {
            System.Windows.Input.Keyboard.ClearFocus(); // o campo em edição entrega o valor
            var ok = Data.SaveNow();
            state.Foreground = ok ? Teal : Red;
            state.Text = ok ? $"✓ Salvo às {DateTime.Now:HH:mm:ss}" : "Não foi possível salvar";
            Show();
        });
        settings.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent, new TextChangedEventHandler((source, e) =>
        {
            if (e.OriginalSource is not TextBox { IsKeyboardFocused: true }) return;
            state.Foreground = Hue.Power;
            state.Text = "Alterações ainda não salvas";
        }));
        var foot = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        state.Margin = new Thickness(0, 0, 12, 0);
        foot.Children.Add(state);
        foot.Children.Add(keep);
        var form = new StackPanel { Children = { settings, foot } };
        foreach (var e in new UIElement[] { traceBox, table, new Box("Ajustes da conta", Hue.Cpu, form) }) all.Children.Add(e);
    }

    public override void Shown() { base.Shown(); _ = LoadAsync(); }

    public override void Update(Reading r)
    {
        supply.Visibility = Battery.Notebook ? Visibility.Collapsed : Visibility.Visible;
        var sum = r.Power.Sum(d => d.Watts);
        watts.Text = N(sum) + " W";
        hour.Text = Data.Settings.KwhPrice > 0 ? $"R$ {N(sum / 1000 * Data.Settings.KwhPrice, 2)} por hora neste ritmo" : "Informe o preço do kWh, abaixo, para ver em reais";
        trace.Set(Monitor.History.GetValueOrDefault("power")?.TakeLast(Monitor.Span), Hue.Power, null, "power");
        Head();
        foreach (var d in r.Power)
        {
            var l = LineOf(d.Key);
            l.Now.Text = N(d.Watts, d.Watts < 10 ? 1 : 0) + " W";
            l.How.Text = (d.Measured ? "Medido: " : "Calculado: ") + d.How;
            l.How.ToolTip = l.How.Text;
            l.Bar.Value = sum > 0 ? d.Watts / sum : 0;
        }
        // Saiu da conta (monitor em “Não contar”, por exemplo): fica só o que já somou.
        foreach (var (key, l) in lines)
            if (r.Power.Count > 0 && r.Power.All(d => d.Key != key)) { l.Now.Text = "—"; l.How.Text = "Fora da conta agora"; l.How.ToolTip = null; l.Bar.Value = 0; }
        card.ToolTip = Energy.GpuLimit > 0 ? $"Em uso: {N(Energy.GpuLimit)} W" : "Vídeo integrado: já conta no processador";
        if (!Recording) Show(); else if (DateTime.Now - loaded > TimeSpan.FromMinutes(1)) _ = LoadAsync();
    }

    void Head()
    {
        var all = Monitor.History.GetValueOrDefault("power")?.Where(v => !double.IsNaN(v)).ToArray();
        if (all is not { Length: > 0 }) return;
        traceBox.Value = trace.Seconds is { } ago and > 0 && ago < all.Length ? $"há {ago} s  {N(all[^(ago + 1)])} W" : $"mín. {N(all.TakeLast(Monitor.Span).Min())} W  máx. {N(all.TakeLast(Monitor.Span).Max())} W";
    }

    Line LineOf(string key)
    {
        if (lines.TryGetValue(key, out var l)) return l;
        l = lines[key] = new Line { Bar = new Grow(colors.GetValueOrDefault(key, Calm)) { Margin = new Thickness(12, 0, 12, 0) }, Now = Say("", Hue.Text), Kwh = Say("", Soft, 12), Money = Say("", Hue.Text), How = One("", Soft, 12) };
        var name = Say(Energy.Parts.First(p => p.Key == key).Name); name.FontWeight = FontWeights.SemiBold;
        var g = new Grid { MinHeight = 48 };
        foreach (var w in new[] { new GridLength(1.5, GridUnitType.Star), new GridLength(1, GridUnitType.Star), new GridLength(62), new GridLength(82), new GridLength(86) }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
        var i = 0;
        foreach (var e in new FrameworkElement[] { new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, l.How } }, l.Bar, l.Now, l.Kwh, l.Money })
        {
            if (i >= 2) e.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(e, i++); g.Children.Add(e);
        }
        l.Root = new Border { Child = g, BorderBrush = Track, BorderThickness = new Thickness(0, 1, 0, 0) };
        // Sempre na mesma ordem, para a cor e o lugar de cada parte não mudarem.
        var order = Energy.Parts.Select(p => p.Key).ToList();
        var at = lines.Where(x => x.Value.Root.Parent != null && order.IndexOf(x.Key) < order.IndexOf(key)).Count();
        rows.Children.Insert(at, l.Root);
        return l;
    }

    async Task LoadAsync()
    {
        loaded = DateTime.Now;
        for (var i = 0; i < ranges.Count; i++) { ranges[i].Tag = i == range ? "on" : null; ranges[i].Visibility = Recording ? Visibility.Visible : Visibility.Collapsed; }
        ask.Visibility = Recording ? Visibility.Collapsed : Visibility.Visible;
        if (Recording)
        {
            var from = range switch { 0 => DateTime.Today, 1 => DateTime.Today.AddDays(-6), 2 => new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1), _ => DateTime.Today.AddDays(-29) };
            data = await Recorder.LoadAsync(from);
        }
        Show();
    }

    void Show()
    {
        if (Recording) kwh = Recorder.Kwh(data); else lock (Energy.Session) kwh = Energy.Session.ToDictionary(p => p.Key, p => p.Value / 3.6e6);
        foreach (var k in kwh.Keys) if (Energy.Parts.Any(p => p.Key == k)) LineOf(k);
        foreach (var (k, l) in lines) { var v = kwh.GetValueOrDefault(k); l.Kwh.Text = N(v, v < 10 ? 3 : 1) + " kWh"; l.Money.Text = Money(v); }
        var all = kwh.Values.Sum();
        total.Text = Data.Settings.KwhPrice > 0 ? Money(all) : N(all, 2) + " kWh";
        var seconds = Recording ? data.Sum(m => m.Seconds) : Energy.SessionSeconds;
        totalKwh.Text = $"{N(all, 2)} kWh em {Hours(seconds)}";
        // Previsão só com pelo menos um dia inteiro de registros.
        var days = Recording ? data.Select(m => m.Time.Date).Distinct().Count(d => d < DateTime.Today) : 0;
        var past = days == 0 ? 0 : Recorder.Kwh(data.Where(m => m.Time.Date < DateTime.Today)).Values.Sum();
        forecast.Text = days == 0 ? "" : $"Neste ritmo, 30 dias de uso dariam {N(past / days * 30, 1)} kWh" + (Data.Settings.KwhPrice > 0 ? $", ou {Money(past / days * 30)}." : ".");
        forecast.Visibility = days == 0 ? Visibility.Collapsed : Visibility.Visible;
        since.Text = Recording ? "Conta só o tempo com o Marevo aberto." : "Somando desde que o monitor foi aberto.";
    }
}

/// <summary>Barras por dia: recebido e enviado, um sobre o outro.</summary>
sealed class DayBars : FrameworkElement
{
    static readonly DependencyProperty DrawnProperty = DependencyProperty.Register("Drawn", typeof(double), typeof(DayBars), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));
    (double Down, double Up)[] data = Array.Empty<(double, double)>();
    int hover = -1;
    public Action<string> Told;
    public DayBars() => Height = 150;

    public void Set((double, double)[] days)
    {
        data = days;
        if (Theme.Motion) BeginAnimation(DrawnProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(1100)) { EasingFunction = Motion.Natural });
        InvalidateVisual();
    }

    string Day(int i) => DateTime.Today.AddDays(i + 1 - data.Length).ToString("dd/MM");
    protected override void OnMouseMove(System.Windows.Input.MouseEventArgs e)
    {
        if (data.Length == 0) return;
        var i = Math.Clamp((int)(e.GetPosition(this).X / ActualWidth * data.Length), 0, data.Length - 1);
        if (i == hover) return;
        hover = i; InvalidateVisual();
        Told?.Invoke($"{Day(i)}:  ↓ {SizeText(data[i].Down)}   ↑ {SizeText(data[i].Up)}");
    }
    protected override void OnMouseLeave(System.Windows.Input.MouseEventArgs e) { hover = -1; InvalidateVisual(); Told?.Invoke(null); }

    protected override void OnRender(DrawingContext d)
    {
        double w = ActualWidth, h = ActualHeight - 20, drawn = (double)GetValue(DrawnProperty);
        d.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, ActualHeight));
        if (data.Length == 0 || w < 40) return;
        var top = Math.Max(1, data.Max(x => x.Down + x.Up));
        double step = w / data.Length, wide = Math.Min(38, Math.Max(3, step * .62));
        d.DrawLine(new Pen(Edge, 1), new Point(0, h + .5), new Point(w, h + .5));
        for (var i = 0; i < data.Length; i++)
        {
            var part = Math.Clamp(drawn * 1.6 - .6 * i / data.Length, 0, 1);
            double x = step * i + (step - wide) / 2, down = data[i].Down / top * (h - 6) * part, up = data[i].Up / top * (h - 6) * part;
            d.PushOpacity(hover < 0 || hover == i ? 1 : .45);
            if (down > .5) d.DrawRoundedRectangle(Hue.Shade(Teal), null, new Rect(x, h - down, wide, down), Math.Min(4, down / 2), Math.Min(4, down / 2));
            if (up > .5) d.DrawRoundedRectangle(Hue.Shade(Hue.Fps), null, new Rect(x, h - down - up - 2, wide, up), Math.Min(4, up / 2), Math.Min(4, up / 2));
            d.Pop();
            if (i % Math.Max(1, (int)Math.Ceiling(46 / step)) != 0) continue;
            var t = Motion.Write(this, i == data.Length - 1 ? "hoje" : Day(i), 11, Soft);
            d.DrawText(t, new Point(Math.Clamp(step * (i + .5) - t.Width / 2, 0, w - t.Width), h + 4));
        }
    }
}
