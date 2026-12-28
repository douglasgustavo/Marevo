using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Marevo.Core;
using Monitor = Marevo.Core.Monitor;
using static Marevo.UI.Hue;

namespace Marevo.UI;

/// <summary>Textura de pontos ou blocos: cada coluna ou medidor é um só retângulo, por isso custa pouco.</summary>
static class Texture
{
    static readonly Dictionary<(Brush, double, double, double), Brush> made = new();
    public static Brush Of(Brush color, double w, double h, double radius)
    {
        if (made.TryGetValue((color, w, h, radius), out var b)) return b;
        var mark = new RectangleGeometry(new Rect(1, 1, w - 2, h - 2), radius, radius);
        b = new DrawingBrush(new DrawingGroup { Children = { new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, w, h))), new GeometryDrawing(color, null, mark) } })
        { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, w, h), ViewportUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, w, h), ViewboxUnits = BrushMappingMode.Absolute };
        if (color.IsFrozen) b.Freeze(); // um neutro do tema continua podendo mudar de cor
        return made[(color, w, h, radius)] = b;
    }
}

/// <summary>Histórico em pontos luminosos. Com duas medidas, uma sobe e a outra desce a partir do meio.</summary>
sealed class Dots : Flow
{
    const double Cell = 6;
    readonly string first, second;
    readonly Brush up, down;
    public double? Max;
    double[] a = Array.Empty<double>(), b = Array.Empty<double>();

    /// <param name="up">Nulo: a cor esquenta conforme sobe.</param>
    public Dots(string first, Brush up, double? max = null, string second = null, Brush down = null)
    {
        (this.first, this.up, Max, this.second, this.down) = (first, up, max, second, down);
        MinHeight = 60;
    }

    public void Update()
    {
        var n = Math.Max(1, (int)(ActualWidth / Cell)) + 1; // uma a mais: a que está saindo pela esquerda
        double[] Get(string key) => key == null ? Array.Empty<double>() : Monitor.History.GetValueOrDefault(key)?.TakeLast(n).ToArray() ?? Array.Empty<double>();
        (a, b) = (Get(first), Get(second));
        Advance(Cell, double.NaN);
    }

    static readonly Dictionary<(Color, int), Brush> faded = new();
    static readonly double[] Depth = { 1, .66, .4 };

    /// <summary>A mesma cor, mais fraca conforme se afasta da ponta.</summary>
    static Brush Tone(Brush color, int step)
    {
        if (step == 0) return color;
        if (faded.TryGetValue((((SolidColorBrush)color).Color, step), out var made)) return made;
        made = color.CloneCurrentValue();
        made.Opacity = Depth[step];
        made.Freeze();
        return faded[(((SolidColorBrush)color).Color, step)] = made;
    }

    protected override bool Still
    {
        get
        {
            var top = Max ?? Math.Max(64 * 1024, a.Concat(b).Where(v => !double.IsNaN(v)).DefaultIfEmpty().Max());
            return Flat(a, top) && (second == null || Flat(b, top));
        }
    }

    protected override void Plot(DrawingContext d)
    {
        int cols = (int)(ActualWidth / Cell), rows = (int)(ActualHeight / Cell);
        if (cols < 1 || rows < 2) return;
        var style = Paint.Style;
        if (style == "dots") d.DrawRectangle(Texture.Of(Faint, Cell, Cell, 2), null, new Rect(-Cell, 0, (cols + 1) * Cell, rows * Cell));
        else
        {
            var grid = new Pen(Hue.Edge, 1);
            foreach (var y in new[] { .5, rows * Cell / 2.0, rows * Cell - .5 }) d.DrawLine(grid, new Point(-Cell, y), new Point((cols + 1) * Cell, y));
        }
        var top = Max ?? Math.Max(64 * 1024, a.Concat(b).Where(v => !double.IsNaN(v)).DefaultIfEmpty().Max());
        var half = second == null ? rows : rows / 2;
        void Series(double[] data, int from, int size, bool falling, Brush color)
        {
            if (style != "dots")
            {
                var values = data.Select(v => v / top).ToArray();
                Paint.Series(d, values, (cols - data.Length + .5) * Cell, Cell, (falling ? from : from + size) * Cell, (falling ? -size : size) * Cell, color ?? Hue.Cpu, style);
                return;
            }
            for (int i = 0; i < data.Length; i++)
            {
                if (double.IsNaN(data[i])) continue;
                var x = (cols - data.Length + i) * Cell;
                if (x < -Cell) continue;
                var level = Math.Max(1, (int)Math.Round(Math.Clamp(data[i] / top, 0, 1) * size));
                // Faixas de calor: tranquila, alta e no limite.
                (int, int, Brush)[] bands = color != null ? new (int, int, Brush)[] { (0, size, color) } : new (int, int, Brush)[] { (0, size / 2, Teal), (size / 2, size * 4 / 5, Hue.Power), (size * 4 / 5, size, Red) };
                foreach (var (low, high, brush) in bands)
                {
                    if (level <= low) break;
                    // Três tons por altura fazem o degradê: forte na ponta, fraco junto à base.
                    for (var step = 0; step < 3; step++)
                    {
                        int bottom = Math.Max(low, size * (2 - step) / 3), end = Math.Min(Math.Min(level, high), size * (3 - step) / 3);
                        if (end <= bottom) continue;
                        d.DrawRectangle(Texture.Of(Tone(brush, step), Cell, Cell, 2), null, new Rect(x, (falling ? from + bottom : from + size - end) * Cell, Cell, (end - bottom) * Cell));
                    }
                }
            }
        }
        Series(a, 0, half, false, up);
        if (second != null) Series(b, half, rows - half, true, down);
    }
}

/// <summary>Medidor em blocos.</summary>
sealed class Blocks : FrameworkElement
{
    readonly Brush color;
    static readonly DependencyProperty ShownProperty = DependencyProperty.Register("Shown", typeof(double), typeof(Blocks), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public Blocks(Brush color = null) { this.color = color; Height = 11; VerticalAlignment = VerticalAlignment.Center; }
    public double Value { set => Motion.Go(this, ShownProperty, double.IsNaN(value) ? 0 : Math.Clamp(value, 0, 1), 950); }
    protected override void OnRender(DrawingContext d)
    {
        var n = (int)(ActualWidth / 7);
        if (n < 1) return;
        if (Paint.Style != "dots") // barra inteira em degradê, como as colunas do painel
        {
            var part = (double)GetValue(ShownProperty);
            d.DrawRoundedRectangle(Track, null, new Rect(0, 1.5, n * 7, 8), 4, 4);
            var fill = color ?? (part > .8 ? Red : part > .5 ? Hue.Power : Teal);
            if (part > .004) d.DrawRoundedRectangle(Hue.Shade(fill, true), null, new Rect(0, 1.5, Math.Max(8, part * n * 7), 8), 4, 4);
            return;
        }
        d.DrawRectangle(Texture.Of(Track, 7, 11, 1.5), null, new Rect(0, 0, n * 7, 11));
        var value = (double)GetValue(ShownProperty);
        var on = value < .004 ? 0 : Math.Max(1, (int)Math.Round(value * n));
        foreach (var (low, high, brush) in color != null ? new (int, int, Brush)[] { (0, n, color) } : new (int, int, Brush)[] { (0, n / 2, Teal), (n / 2, n * 4 / 5, Hue.Power), (n * 4 / 5, n, Red) })
            if (on > low) d.DrawRectangle(Texture.Of(Hue.Shade(brush), 7, 11, 1.5), null, new Rect(low * 7, 0, (Math.Min(on, high) - low) * 7, 11));
    }
}

/// <summary>Caixa com o nome e o valor escritos sobre a própria borda.</summary>
sealed class Box : Grid
{
    readonly TextBlock reading = new() { FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Hue.Text };
    public string Value { set => reading.Text = value; }

    public Box(string title, Brush color, UIElement content)
    {
        Border Label(UIElement e, HorizontalAlignment side) => new() { Child = e, Padding = new Thickness(7, 0, 7, 0), Margin = new Thickness(16, 0, 16, 0), HorizontalAlignment = side, VerticalAlignment = VerticalAlignment.Top };
        Margin = new Thickness(0, 0, 0, 10);
        var frame = new Border { BorderBrush = Edge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 8, 0, 0) };
        Children.Add(frame);
        Children.Add(new Border { Margin = new Thickness(0, 8, 0, 0), Padding = new Thickness(15, 17, 15, 13), Child = content });
        var left = Label(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children = { new System.Windows.Shapes.Ellipse { Width = 7, Height = 7, Fill = color, Margin = new Thickness(0, 1, 6, 0) }, new TextBlock { Text = Marevo.Core.Loc.T(title).ToUpper(), FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Hue.Text } },
        }, HorizontalAlignment.Left);
        var right = Label(reading, HorizontalAlignment.Right);
        Children.Add(left);
        Children.Add(right);
        void Open()
        {
            Geometry shape = new RectangleGeometry(new Rect(0, 0, frame.ActualWidth, frame.ActualHeight));
            foreach (var label in new[] { left, right })
                if (label.ActualWidth > 14)
                {
                    var at = label.TranslatePoint(new Point(), frame);
                    shape = new CombinedGeometry(GeometryCombineMode.Exclude, shape, new RectangleGeometry(new Rect(at.X, -1, label.ActualWidth, 4)));
                }
            frame.Clip = shape;
        }
        frame.SizeChanged += (_, _) => Open();
        left.SizeChanged += (_, _) => Open();
        right.SizeChanged += (_, _) => Open();
    }
}

/// <summary>Todos os gráficos juntos, com a lista completa de processos.</summary>
sealed class Charts : ScrollViewer
{
    readonly Dots cpu = new("cpu", null, 100), gpu = new("gpu", Hue.Gpu, 100), fps = new("fps", Hue.Fps, 60), net = new("down", Teal, null, "up", Hue.Fps), disk = new("read", Hue.Power, null, "write", Orange);
    readonly Box cpuBox, memoryBox, gpuBox, fpsBox, netBox, diskBox, tableBox;
    readonly System.Windows.Controls.Primitives.UniformGrid cores = new();
    readonly List<(Blocks Meter, TextBlock Percent, TextBlock Clock)> coreRows = new();
    readonly List<(Blocks Meter, TextBlock Text)> memory = new();
    readonly Table table = new();
    readonly Grid layout = new() { Margin = new Thickness(24, 4, 24, 8) };
    readonly Grid cpuContent = new();

    static TextBlock Small(Brush color = null) => new() { FontSize = 12, Foreground = color ?? Hue.Text, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Right };

    public Charts()
    {
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        Focusable = false;
        cpuContent.ColumnDefinitions.Add(new ColumnDefinition()); cpuContent.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        cpuContent.RowDefinitions.Add(new RowDefinition()); cpuContent.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        cpuContent.Children.Add(cpu); cpuContent.Children.Add(cores);

        var lines = new StackPanel();
        foreach (var (name, color) in new (string, Brush)[] { ("Em uso", Hue.Memory), ("Livre", Teal), ("Marevo", Hue.Cpu) })
        {
            var line = new DockPanel { Height = 24 };
            var label = new TextBlock { Text = name, FontSize = 12, Foreground = Soft, Width = 70, VerticalAlignment = VerticalAlignment.Center };
            var text = Small(); text.Width = 64;
            DockPanel.SetDock(text, Dock.Right);
            var meter = new Blocks(color);
            line.Children.Add(label); line.Children.Add(text); line.Children.Add(meter);
            lines.Children.Add(line);
            memory.Add((meter, text));
        }
        cpuBox = new("Processador", Hue.Cpu, cpuContent); memoryBox = new("Memória", Hue.Memory, lines); gpuBox = new("Placa de vídeo", Hue.Gpu, gpu);
        fpsBox = new("Quadros por segundo", Hue.Fps, fps); netBox = new("Rede", Teal, net); diskBox = new("Disco", Hue.Power, disk); tableBox = new("Abas e processos", Hue.Cpu, table);
        foreach (var b in Boxes) layout.Children.Add(b);
        for (int i = 0; i < 4; i++) layout.ColumnDefinitions.Add(new ColumnDefinition());
        Content = layout;
        SizeChanged += (_, _) => Arrange();
    }

    Box[] Boxes => new[] { cpuBox, memoryBox, gpuBox, fpsBox, netBox, diskBox, tableBox };
    int shape = -1;

    /// <summary>Larga: gráficos à esquerda, memória e processos à direita. Média e estreita: empilhadas, com rolagem.</summary>
    void Arrange()
    {
        var next = ActualWidth >= 1050 ? 2 : ActualWidth >= 620 ? 1 : 0;
        layout.Height = next == 2 ? Math.Max(560, ActualHeight - 12) : double.NaN;
        if (next == shape) return;
        shape = next;
        layout.RowDefinitions.Clear();
        // Linha, coluna, largura em colunas e linhas ocupadas de cada caixa.
        var places = next switch
        {
            2 => new[] { (0, 0, 2, 2), (0, 2, 2, 1), (2, 0, 1, 1), (2, 1, 1, 1), (3, 0, 1, 1), (3, 1, 1, 1), (1, 2, 2, 3) },
            1 => new[] { (0, 0, 4, 1), (1, 0, 4, 1), (2, 0, 2, 1), (2, 2, 2, 1), (3, 0, 2, 1), (3, 2, 2, 1), (4, 0, 4, 1) },
            _ => new[] { (0, 0, 4, 1), (1, 0, 4, 1), (2, 0, 4, 1), (3, 0, 4, 1), (4, 0, 4, 1), (5, 0, 4, 1), (6, 0, 4, 1) },
        };
        var heights = next switch { 2 => new double[] { 0, -1.1, -1, -1 }, 1 => new double[] { 300, 0, 170, 170, 420 }, _ => new double[] { 380, 0, 160, 160, 160, 160, 420 } };
        foreach (var h in heights) layout.RowDefinitions.Add(new RowDefinition { Height = h == 0 ? GridLength.Auto : h < 0 ? new GridLength(-h, GridUnitType.Star) : new GridLength(h) });
        layout.ColumnDefinitions[0].Width = layout.ColumnDefinitions[1].Width = new GridLength(next == 2 ? 1.25 : 1, GridUnitType.Star);
        for (int i = 0; i < places.Length; i++)
        {
            var (row, col, wide, tall) = places[i];
            var b = Boxes[i];
            Grid.SetRow(b, row); Grid.SetColumn(b, col); Grid.SetColumnSpan(b, wide); Grid.SetRowSpan(b, tall);
            b.Margin = new Thickness(col == 0 ? 0 : 6, 0, col + wide == 4 ? 0 : 6, 10);
        }
        var below = next == 0;
        Grid.SetColumnSpan(cpu, below ? 2 : 1); Grid.SetColumnSpan(cores, below ? 2 : 1);
        Grid.SetRow(cores, below ? 1 : 0); Grid.SetColumn(cores, below ? 0 : 1);
        cores.Margin = below ? new Thickness(0, 10, 0, 0) : new Thickness(18, 0, 0, 0);
        cores.VerticalAlignment = VerticalAlignment.Center;
        Lanes();
    }

    void Lanes()
    {
        // Até 12 linhas lado a lado com o gráfico; com mais núcleos, mais colunas.
        cores.Columns = shape == 0 ? 2 : Math.Max(1, (int)Math.Ceiling(coreRows.Count / 12.0));
    }

    public void Update(Reading r)
    {
        if (r.Cores.Length == 0) return;
        if (coreRows.Count != r.Cores.Length)
        {
            cores.Children.Clear(); coreRows.Clear();
            for (int i = 0; i < r.Cores.Length; i++)
            {
                var row = new DockPanel { Height = 20, Margin = new Thickness(0, 0, 12, 0) };
                var id = Small(Soft); id.Text = (i + 1).ToString(); id.Width = 18; id.Margin = new Thickness(0, 0, 8, 0);
                var clock = Small(Soft); clock.Width = 54; DockPanel.SetDock(clock, Dock.Right);
                var percent = Small(); percent.Width = 38; DockPanel.SetDock(percent, Dock.Right);
                var meter = new Blocks { Width = r.Cores.Length > 24 ? 42 : 70 };
                foreach (var e in new UIElement[] { id, clock, percent, meter }) row.Children.Add(e);
                cores.Children.Add(row);
                coreRows.Add((meter, percent, clock));
            }
            Lanes();
            _ = HertzAsync();
        }
        for (int i = 0; i < coreRows.Count; i++)
        {
            coreRows[i].Meter.Value = r.Cores[i] / 100;
            coreRows[i].Percent.Text = N(r.Cores[i]) + "%";
            coreRows[i].Clock.Text = i < r.Clocks.Length ? N(r.Clocks[i], 1) + " GHz" : "";
        }
        double all = Math.Max(1, r.MemoryTotal);
        foreach (var ((meter, text), v) in memory.Zip(new[] { r.Memory, r.MemoryTotal - r.Memory, r.OwnMemory })) { meter.Value = v / all; text.Text = SizeText(v); }
        cpuBox.Value = N(r.Cpu) + "%" + (double.IsNaN(r.Watts) ? "" : $"   {N(r.Watts)} W");
        memoryBox.Value = SizeText(r.MemoryTotal);
        gpuBox.Value = $"{N(r.Gpu)}%   {SizeText(r.GpuMemory)}";
        fpsBox.Value = double.IsNaN(r.Fps) ? "sem página à vista" : N(r.Fps) + " fps";
        netBox.Value = $"↓ {SizeText(r.Down)}/s   ↑ {SizeText(r.Up)}/s";
        diskBox.Value = $"lê {SizeText(r.DiskRead)}/s   grava {SizeText(r.DiskWrite)}/s";
        tableBox.Value = table.Computer ? Marevo.Core.Loc.F("{0} no computador", N(r.ProcessCount)) : Ui.Count(r.Browser.Sum(b => b.Processes), "processo", "processos");
        foreach (var d in new[] { cpu, gpu, fps, net, disk }) d.Update();
        table.Update();
    }

    async Task HertzAsync() => fps.Max = Math.Max(30, (await Machine.ReadAsync()).Hertz);
}

/// <summary>Processos em colunas. Os títulos ordenam; o botão troca entre o navegador e o computador.</summary>
sealed class Table : DockPanel
{
    static readonly (string Name, double Width, Func<Usage, double> Sort, Func<Usage, string> Text)[] columns =
    {
        ("PID", 52, u => u.Pid, u => u.Pid.ToString()), ("Threads", 60, u => u.Threads, u => N(u.Threads)),
        ("CPU", 58, u => u.Cpu, u => N(u.Cpu, 1) + "%"), ("Memória", 72, u => u.Memory, u => SizeText(u.Memory)), ("Vídeo", 54, u => u.Gpu, u => u.Gpu < .05 ? "—" : N(u.Gpu, 1) + "%"),
    };
    public bool Computer { get; private set; }
    int sort = 2;
    readonly StackPanel rows = new();
    readonly TextBlock[] titles = new TextBlock[columns.Length];
    readonly TextBlock scope = new() { FontSize = 12, Foreground = Hue.Text };

    static Grid Line(UIElement first, IEnumerable<UIElement> cells)
    {
        var g = new Grid { Height = 27 };
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.Children.Add(first);
        var i = 0;
        foreach (var c in cells)
        {
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(columns[i].Width) });
            Grid.SetColumn(c, ++i);
            g.Children.Add(c);
        }
        return g;
    }

    static TextBlock Cell() => new() { FontSize = 12, Foreground = Hue.Text, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };

    public Table()
    {
        var toggle = Flat(scope, "Alternar entre as partes do navegador e o computador todo", () => { Computer = !Computer; Update(); });
        toggle.HorizontalAlignment = HorizontalAlignment.Left;
        toggle.Margin = new Thickness(-6, 0, 0, 0);
        var head = Line(toggle, columns.Select((c, i) =>
        {
            titles[i] = Cell(); titles[i].Text = c.Name;
            var b = Flat(titles[i], "Ordenar por " + c.Name, () => { sort = i; Update(); });
            b.Padding = new Thickness(0); b.Margin = new Thickness(0, 0, -6.5, 0);
            return (UIElement)b;
        }));
        head.Margin = new Thickness(0, 0, 12, 4);
        SetDock(head, Dock.Top);
        Children.Add(head);
        Children.Add(new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Padding = new Thickness(0, 0, 12, 0) });
    }

    public void Update()
    {
        scope.Text = Computer ? "Computador todo  ⇄" : "Navegador  ⇄";
        for (int i = 0; i < titles.Length; i++) { titles[i].Foreground = i == sort ? Hue.Power : Soft; titles[i].FontWeight = i == sort ? FontWeights.SemiBold : FontWeights.Normal; }
        var r = Monitor.Now;
        var list = (Computer ? r.Computer : r.Browser).OrderByDescending(u => Math.Round(columns[sort].Sort(u), 1)).ThenByDescending(u => u.Memory).Take(80).ToList();
        while (rows.Children.Count > list.Count) rows.Children.RemoveAt(rows.Children.Count - 1);
        while (rows.Children.Count < list.Count)
        {
            var name = new TextBlock { FontSize = 12, Foreground = Hue.Text, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            var line = Line(name, columns.Select(_ => (UIElement)Cell()));
            rows.Children.Add(new Border { Child = line, BorderBrush = Track, BorderThickness = new Thickness(0, 1, 0, 0) });
        }
        for (int i = 0; i < list.Count; i++)
        {
            var cells = ((Grid)((Border)rows.Children[i]).Child).Children;
            ((TextBlock)cells[0]).Text = list[i].Name;
            for (int k = 0; k < columns.Length; k++) ((TextBlock)cells[k + 1]).Text = columns[k].Text(list[i]);
        }
    }
}
