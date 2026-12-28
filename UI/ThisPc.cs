using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Marevo.Core;
using Monitor = Marevo.Core.Monitor;
using static Marevo.UI.Hue;

namespace Marevo.UI;

/// <summary>O veleiro do ícone em pontos luminosos.</summary>
sealed class Sail : FrameworkElement
{
    const int Count = 33;
    // Os mesmos três desenhos do ícone (tools\make_icon.ps1), num quadro de 256.
    static readonly Geometry main = Geometry.Parse("M120,16 C206,70 232,150 210,196 L118,196 C150,140 150,76 120,16 Z"),
        jib = Geometry.Parse("M106,52 C62,96 34,150 30,196 L104,196 C122,152 124,100 106,52 Z"),
        wave = Geometry.Parse("M18,210 C60,196 90,226 128,214 C166,202 200,196 238,208 C214,244 164,244 128,238 C84,248 36,240 18,210 Z");

    public Sail() { Width = Height = 330; VerticalAlignment = VerticalAlignment.Top; }

    protected override void OnRender(DrawingContext d)
    {
        double cell = Width / Count;
        for (int r = 0; r < Count; r++)
            for (int c = 0; c < Count; c++)
            {
                var at = new Point((c + .5) * 256 / Count, (r + .5) * 256 / Count);
                var (color, size) = main.FillContains(at) ? (Orange, .4) : jib.FillContains(at) ? (Calm, .4) : wave.FillContains(at) ? (Hue.Cpu, .4) : (Track, .14);
                d.DrawEllipse(color, null, new Point((c + .5) * cell, (r + .5) * cell), cell * size, cell * size);
            }
    }
}

/// <summary>O computador resumido no espírito do neofetch, com atalhos para os Ajustes do Windows.</summary>
sealed class ThisPc : ScrollViewer
{
    readonly Sail logo = new() { Margin = new Thickness(0, 0, 48, 0) };
    readonly StackPanel facts = new(), settings = new() { Margin = new Thickness(0, 34, 0, 0) };
    TextBlock uptime, memory;
    Machine m;

    public ThisPc()
    {
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        Focusable = false;
        var top = new DockPanel { Children = { logo, facts } };
        Content = new StackPanel { Margin = new Thickness(28, 22, 28, 24), MaxWidth = 1080, Children = { top, settings } };
        SizeChanged += (_, _) => logo.Visibility = ActualWidth > 800 ? Visibility.Visible : Visibility.Collapsed;
        _ = LoadAsync();
        IsVisibleChanged += (_, _) => { if (IsVisible && m != null) _ = LoadAsync(true); }; // algo pode ter mudado nos Ajustes
    }

    static TextBlock Text(string text, double size, Brush color, FontWeight? weight = null) =>
        new() { Text = text, FontSize = size, Foreground = color, FontWeight = weight ?? FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };

    async Task LoadAsync(bool again = false)
    {
        m = await Machine.ReadAsync(again);
        facts.Children.Clear();
        facts.Children.Add(Text(m.Name, 26, Hue.Text, FontWeights.SemiBold));
        var user = Text(m.User, 14, Hue.Cpu); user.Margin = new Thickness(0, 0, 0, 12);
        facts.Children.Add(user);
        TextBlock Fact(string key, string value)
        {
            var text = Text(value, 13, Hue.Text);
            if (string.IsNullOrWhiteSpace(value)) return text;
            text.ToolTip = value;
            Grid.SetColumn(text, 1);
            var row = new Grid { Height = 24, Children = { Text(key, 13, Orange), text } };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            facts.Children.Add(row);
            return text;
        }
        Fact("Sistema", $"{m.System} ({m.Build})");
        Fact("Placa-mãe", m.Board);
        var bios = Fact("BIOS", "…");
        Fact("Processador", m.Cpu);
        Fact("Núcleos", $"{m.Cores} núcleos, {m.Threads} threads");
        Fact("Vídeo", m.Gpu + (m.GpuMemory > 0 ? $", {SizeText(m.GpuMemory)}" : ""));
        Fact("Driver", m.GpuDriver);
        memory = Fact("Memória", "…");
        var sticks = Fact("Pentes", "…");
        Fact("Tela", m.Screen);
        Fact("Discos", m.Disk);
        uptime = Fact("Ligado há", "…");
        Fact("Navegador", $"Marevo {m.App}, bloqueador {(Data.Settings.BlockAds ? "ativado" : "desativado")}");
        Fact("Motor", $"Chromium {m.Engine}");
        var colors = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
        foreach (var c in new[] { Red, Orange, Hue.Power, Hue.Memory, Teal, Hue.Cpu, Hue.Gpu, Hue.Fps, Hue.Text, Calm })
            colors.Children.Add(new Border { Background = c, Width = 26, Height = 14, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 5, 0) });
        facts.Children.Add(colors);
        Update();
        _ = MoreAsync(bios, sticks);

        settings.Children.Clear();
        var title = Text("AJUSTES DO WINDOWS", 15, Hue.Text, FontWeights.SemiBold); title.Margin = new Thickness(0, 0, 0, 8);
        settings.Children.Add(title);
        foreach (var (name, value, page) in new[]
        {
            ("Energia", m.Plan, "powersleep"), ("Tela", m.Screen, "display"), ("Placa de vídeo", m.GpuScheduling ? "Agendamento pela placa ativado" : "Agendamento pela placa desativado", "display-advancedgraphics"),
            ("Modo de Jogo", m.GameMode ? "Ativado" : "Desativado", "gaming-gamemode"), ("Efeitos visuais", m.Transparency ? "Transparência ativada" : "Transparência desativada", "easeofaccess-visualeffects"),
            ("Cores", m.Dark ? "Tema escuro" : "Tema claro", "colors"), ("Armazenamento", m.Disk, "storagesense"), ("Inicialização", "Programas que abrem com o Windows", "startupapps"), ("Atualizações", Marevo.Core.Loc.F("Versão {0}", m.Build), "windowsupdate"),
        })
        {
            var row = new Grid { MinHeight = 40 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var text = Text(value, 13, Hue.Text); Grid.SetColumn(text, 1);
            var open = Ui.Push("Abrir", () => Machine.OpenSettings(page)); Grid.SetColumn(open, 2);
            AutomationProperties.SetName(open, Marevo.Core.Loc.T("Abrir ajustes de ") + Marevo.Core.Loc.T(name));
            open.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(Text(name, 13, Soft)); row.Children.Add(text); row.Children.Add(open);
            settings.Children.Add(new Border { Child = row, BorderBrush = Track, BorderThickness = new Thickness(0, 1, 0, 0) });
        }
    }

    /// <summary>Consultas mais lentas ao Windows entram depois, sem segurar a tela.</summary>
    static async Task MoreAsync(TextBlock bios, TextBlock sticks)
    {
        async Task Fill(TextBlock text, Func<Task<string>> ask)
        {
            try { text.Text = await ask(); } catch (Exception ex) { Data.Log(ex); text.Text = "—"; }
            text.ToolTip = text.Text;
        }
        await Fill(bios, async () => { var b = await WindowsInfo.BiosAsync(); return b.Version + (b.Date is { } d ? $", {d:MM/yyyy}" : ""); });
        await Fill(sticks, async () => string.Join(", ", (await WindowsInfo.MemoryAsync()).GroupBy(m => (m.Size, m.Speed, m.Kind, m.Maker)).Select(g => $"{g.Count()}× {SizeText(g.Key.Size)} {g.Key.Kind} a {g.Key.Speed} MT/s {g.Key.Maker}")));
    }

    public void Update()
    {
        if (uptime == null) return;
        var r = Monitor.Now;
        var up = Machine.Uptime;
        uptime.Text = (up.Days > 0 ? Ui.Count(up.Days, "dia", "dias") + ", " : "") + $"{up.Hours} h {up.Minutes:00} min";
        if (r.MemoryTotal > 0) memory.Text = $"{SizeText(r.Memory)} de {SizeText(r.MemoryTotal)}";
    }
}
