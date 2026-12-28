using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Marevo.Core;
using static Marevo.UI.Hue;

namespace Marevo.UI;

/// <summary>Downloads em uma aba, no desenho do medidor: caixas de borda fina e listas em tabela.</summary>
public sealed class DownloadsView : Grid, IHeaded
{
    static readonly string[] Kinds = { "Tudo", "Documentos", "Imagens", "Vídeo e áudio", "Compactados", "Programas" };
    readonly StackPanel now = new(), recent = new();
    readonly TextBlock nowNote, recentNote;
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(600) };
    readonly Action<int> mark;
    (string Path, long Length, DateTime When)[] files = Array.Empty<(string, long, DateTime)>();
    string shown;
    int kind;

    public FrameworkElement Head { get; }

    static string Folder => Data.Settings.DownloadFolder is { Length: > 0 } chosen && Directory.Exists(chosen) ? chosen
        : System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

    public DownloadsView()
    {
        var folder = Flat(new TextBlock { Text = "Abrir a pasta", FontSize = 12, Foreground = Hue.Text, Margin = new Thickness(6, 0, 6, 0) }, "Abrir a pasta", () => Start("explorer.exe", $"\"{Folder}\""));
        (Head, mark) = Headed.Bar(Kinds, i => { kind = i; mark(i); Fill(); }, folder);
        mark(0);
        var (nowTitle, a) = Headed.Title("Nesta sessão");
        var (recentTitle, b) = Headed.Title("Últimos arquivos da pasta");
        (nowNote, recentNote) = (a, b);
        var page = new StackPanel { Margin = new Thickness(24, 0, 24, 28), MaxWidth = 860, Children = { nowTitle, now, recentTitle, recent } };
        Children.Add(new Glow());
        Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = page, Focusable = false });
        timer.Tick += (_, _) => Render();
        // Só trabalha enquanto a aba está à vista.
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible) { timer.Stop(); return; }
            shown = null;
            Render();
            _ = ListAsync();
            timer.Start();
        };
    }

    static void Start(string file, string arguments = "")
    {
        try { Process.Start(new ProcessStartInfo(file, arguments) { UseShellExecute = true }); }
        catch (Exception ex) { Data.Log(ex); }
    }

    static string Size(long bytes) => bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):0.0} GB" : bytes >= 1 << 20 ? $"{bytes / 1048576.0:0.0} MB" : $"{Math.Max(1, bytes / 1024)} KB";

    static (int Kind, Brush Color) KindOf(string path) => System.IO.Path.GetExtension(path).TrimStart('.').ToLowerInvariant() switch
    {
        "pdf" or "doc" or "docx" or "txt" or "xls" or "xlsx" or "csv" or "ppt" or "pptx" => (1, Cpu),
        "png" or "jpg" or "jpeg" or "webp" or "gif" or "svg" => (2, Gpu),
        "mp4" or "mkv" or "mov" or "mp3" or "wav" or "webm" => (3, Fps),
        "zip" or "rar" or "7z" or "gz" => (4, Power),
        "exe" or "msi" => (5, Orange),
        _ => (0, Calm),
    };

    /// <summary>Linha da tabela: nome, tamanho, quando e o que dá para fazer.</summary>
    static FrameworkElement Line(UIElement name, string size, string when, double progress, params Button[] actions)
    {
        var grid = new Grid { MinHeight = 36 };
        foreach (var width in new[] { new GridLength(1, GridUnitType.Star), new GridLength(150), new GridLength(110), new GridLength(190) })
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        void Cell(UIElement e, int column) { SetColumn(e, column); grid.Children.Add(e); }
        TextBlock Text(string t) => new() { Text = t, FontSize = 12, Foreground = Soft, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Right };
        Cell(name, 0);
        Cell(Text(size), 1);
        Cell(Text(when), 2);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        foreach (var b in actions) { b.Margin = new Thickness(12, 0, 0, 0); buttons.Children.Add(b); }
        Cell(buttons, 3);
        var row = new StackPanel { Children = { grid } };
        if (progress is > 0 and < 1)
        {
            var track = new Grid { Height = 3, Margin = new Thickness(0, 0, 0, 4) };
            track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(progress, GridUnitType.Star) });
            track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - progress, GridUnitType.Star) });
            track.Children.Add(new Border { Background = Shade(Teal, true) });
            row.Children.Add(track);
        }
        return new Border { BorderBrush = Edge, BorderThickness = new Thickness(0, 0, 0, 1), Child = row };
    }

    static FrameworkElement Name(string path)
    {
        var text = new TextBlock { Text = System.IO.Path.GetFileName(path), FontSize = 12, Foreground = Hue.Text, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        var dot = new System.Windows.Shapes.Ellipse { Width = 7, Height = 7, Fill = KindOf(path).Color, Margin = new Thickness(0, 1, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        var row = new DockPanel();
        DockPanel.SetDock(dot, Dock.Left);
        row.Children.Add(dot);
        row.Children.Add(text);
        return row;
    }

    static Button Action(string text, string about, Action run)
    {
        var b = Flat(new TextBlock { Text = text, FontSize = 12, Foreground = Hue.Text, Margin = new Thickness(6, 0, 6, 0) }, $"{text}: {about}", run);
        return b;
    }

    static Button[] Actions(string path)
    {
        var name = System.IO.Path.GetFileName(path);
        return new[] { Action("Abrir", name, () => Start(path)), Action("Mostrar na pasta", name, () => Start("explorer.exe", $"/select,\"{path}\"")) };
    }

    static FrameworkElement Titles() => Line(new TextBlock { Text = "Nome", FontSize = 12, Foreground = Soft, VerticalAlignment = VerticalAlignment.Center }, "Tamanho", "Quando", 0);

    static TextBlock Empty(string text) => new() { Text = text, FontSize = 12, Foreground = Soft, Margin = new Thickness(0, 8, 0, 4) };

    void Render()
    {
        var list = BrowserWindow.Downloading;
        var key = string.Join("|", list.Select(d => $"{d.ResultFilePath}:{d.State}:{d.BytesReceived}"));
        if (key == shown) return;
        var finished = shown != null && list.Any(d => d.State == CoreWebView2DownloadState.Completed);
        shown = key;
        Fill();
        if (finished) _ = ListAsync();
    }

    void Fill()
    {
        bool Wanted(string path) => kind == 0 || KindOf(path).Kind == kind;
        now.Children.Clear();
        var list = BrowserWindow.Downloading.Where(d => Wanted(d.ResultFilePath)).ToList();
        var running = list.Count(d => d.State == CoreWebView2DownloadState.InProgress);
        nowNote.Text = running > 0 ? Ui.Count(running, "arquivo baixando", "arquivos baixando") : "";
        if (list.Count == 0) now.Children.Add(Empty("Nada baixado desde que o Marevo foi aberto."));
        else now.Children.Add(Titles());
        foreach (var d in list)
        {
            var path = d.ResultFilePath;
            var total = (long)(d.TotalBytesToReceive ?? 0);
            var progress = total > 0 ? d.BytesReceived / (double)total : 0;
            if (BrowserWindow.Held(d))
                now.Children.Add(Line(Name(path), Size(d.BytesReceived), "aguardando você", 0, Action("Manter ou excluir…", System.IO.Path.GetFileName(path), () => BrowserWindow.ReviewDownload(d))));
            else if (d.State == CoreWebView2DownloadState.InProgress)
                now.Children.Add(Line(Name(path), total > 0 ? $"{Size(d.BytesReceived)} de {Size(total)}" : Size(d.BytesReceived), total > 0 ? $"{progress * 100:0}%" : "baixando", progress, Action("Cancelar", System.IO.Path.GetFileName(path), d.Cancel)));
            else if (d.State == CoreWebView2DownloadState.Completed)
                now.Children.Add(Line(Name(path), Size(d.BytesReceived), "concluído", 0, Actions(path)));
            else now.Children.Add(Line(Name(path), Size(d.BytesReceived), "interrompido", 0));
        }

        recent.Children.Clear();
        var chosen = files.Where(f => Wanted(f.Path)).Take(20).ToList();
        recentNote.Text = chosen.Count > 0 ? Ui.Count(chosen.Count, "arquivo", "arquivos") : "";
        if (chosen.Count == 0) recent.Children.Add(Empty("Nenhum arquivo deste tipo na pasta."));
        else recent.Children.Add(Titles());
        foreach (var (path, length, when) in chosen) recent.Children.Add(Line(Name(path), Size(length), $"{when:dd/MM HH:mm}", 0, Actions(path)));
    }

    /// <summary>A pasta é lida fora da janela, para uma pasta grande não travar nada.</summary>
    async Task ListAsync()
    {
        var folder = Folder;
        files = await Task.Run(() =>
        {
            try
            {
                return new DirectoryInfo(folder).EnumerateFiles()
                    .Where(f => (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0)
                    .OrderByDescending(f => f.LastWriteTimeUtc).Take(200).Select(f => (f.FullName, f.Length, f.LastWriteTime)).ToArray();
            }
            catch (Exception ex) { Data.Log(ex); return Array.Empty<(string, long, DateTime)>(); }
        });
        Fill();
    }
}
