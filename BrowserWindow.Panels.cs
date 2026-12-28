using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Shapes;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Marevo.Core;
using Marevo.UI;

namespace Marevo;

public partial class BrowserWindow
{
    readonly Border sidebar = new() { Width = 0, Visibility = Visibility.Collapsed, ClipToBounds = true };
    readonly StackPanel sidebarList = new();
    readonly UniformGrid sidebarModes = new() { Rows = 1 };
    readonly TextBox sidebarFilter = new();
    string sidebarMode = "bookmarks";
    bool sidebarOpen;

    readonly Grid content = new();
    readonly Grid overview = new() { Visibility = Visibility.Collapsed };
    readonly Border findBar = new() { Visibility = Visibility.Collapsed };
    readonly TextBox findBox = new() { Width = 240 };
    readonly TextBlock findCount = new();
    CoreWebView2Find find;
    Popup toast;
    readonly Border storeBar = new() { Visibility = Visibility.Collapsed, Padding = new Thickness(14, 6, 14, 6) };

    static readonly List<CoreWebView2DownloadOperation> downloads = new();
    internal static IReadOnlyList<CoreWebView2DownloadOperation> Downloading => downloads;

    FrameworkElement BuildContent()
    {
        var dock = new DockPanel();
        findBox.Style = (Style)FindResource("Field");
        AutomationProperties.SetName(findBox, "Buscar na página");
        findCount.SetResourceReference(TextBlock.ForegroundProperty, "Label2");
        findCount.VerticalAlignment = VerticalAlignment.Center;
        findCount.Margin = new Thickness(10, 0, 10, 0);
        var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        bar.Children.Add(findCount);
        bar.Children.Add(findBox);
        bar.Children.Add(Ui.Tool(Ui.Back, "Anterior (Shift+Enter)", () => find?.FindPrevious(), 14));
        bar.Children.Add(Ui.Tool(Ui.Forward, "Próximo (Enter)", () => find?.FindNext(), 14));
        bar.Children.Add(Ui.Tool(Ui.Close, "Concluir (Esc)", HideFind, 12));
        findBar.Child = bar;
        findBar.Padding = new Thickness(10, 4, 10, 4);
        findBar.SetResourceReference(Border.BackgroundProperty, "Panel");
        findBox.TextChanged += (_, _) => StartFind();
        findBox.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) find?.FindPrevious(); else find?.FindNext();
        };
        DockPanel.SetDock(findBar, Dock.Top);
        dock.Children.Add(findBar);

        var install = Ui.Prominent("Adicionar ao Marevo", async () => await InstallExtensionAsync(current.Url));
        var storeRow = new DockPanel();
        DockPanel.SetDock(install, Dock.Right);
        storeRow.Children.Add(install);
        storeRow.Children.Add(Ui.Text("Extensão da Chrome Web Store"));
        storeBar.Child = storeRow;
        storeBar.SetResourceReference(Border.BackgroundProperty, "Panel");
        DockPanel.SetDock(storeBar, Dock.Top);
        dock.Children.Add(storeBar);

        content.SetResourceReference(Panel.BackgroundProperty, "Surface");
        content.Children.Add(Views);
        content.Children.Add(overview);
        dock.Children.Add(content);
        return dock;
    }

    // ---------- Barra lateral ----------

    void BuildSidebar()
    {
        // Barra lateral: mesmo vidro, um pouco mais denso, com a borda da página espelhada.
        sidebar.SetResourceReference(Border.BorderBrushProperty, "Stroke");
        sidebar.BorderThickness = new Thickness(0, 0, 1, 0);
        var dock = new DockPanel { Width = 259, Margin = new Thickness(0, 54, 0, 0) };

        var modes = Ui.Box(sidebarModes, "Track", 15, new Thickness(2));
        modes.Margin = new Thickness(10, 0, 10, 8);
        DockPanel.SetDock(modes, Dock.Top);
        dock.Children.Add(modes);

        sidebarFilter.Style = (Style)Application.Current.FindResource("Field");
        sidebarFilter.Margin = new Thickness(10, 0, 10, 8);
        AutomationProperties.SetName(sidebarFilter, "Filtrar a barra lateral");
        sidebarFilter.Tag = "Buscar";
        sidebarFilter.TextChanged += (_, _) => RenderSidebar();
        DockPanel.SetDock(sidebarFilter, Dock.Top);
        dock.Children.Add(sidebarFilter);

        dock.Children.Add(new ScrollViewer { Content = sidebarList, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var panel = new Rectangle { IsHitTestVisible = false };
        panel.SetResourceReference(Shape.FillProperty, "Panel");
        sidebar.Child = new Grid { ClipToBounds = true, Children = { panel, dock } };
    }

    public void ShowSidebar(string mode)
    {
        var open = sidebarOpen;
        var close = open && (mode == null || mode == sidebarMode);
        if (mode != null) sidebarMode = mode;
        var time = TimeSpan.FromMilliseconds(Theme.Motion ? 260 : 0);
        if (close)
        {
            sidebarOpen = false;
            sidebarButton.ToolTip = "Mostrar barra lateral (Ctrl+Shift+L)";
            var a = new DoubleAnimation(0, time) { EasingFunction = Ui.Ease };
            a.Completed += (_, _) => { if (!sidebarOpen) sidebar.Visibility = Visibility.Collapsed; }; // pode ter sido reaberta no caminho
            sidebar.BeginAnimation(WidthProperty, a);
            return;
        }
        RenderSidebar(true);
        if (open) return;
        sidebarOpen = true;
        sidebarButton.ToolTip = "Ocultar barra lateral (Ctrl+Shift+L)";
        sidebar.Visibility = Visibility.Visible;
        sidebar.BeginAnimation(WidthProperty, new DoubleAnimation(260, time) { EasingFunction = Ui.Ease });
    }

    void RenderSidebar() => RenderSidebar(false);

    void RenderSidebar(bool force)
    {
        if (!force && sidebar.Visibility != Visibility.Visible) return;
        sidebarModes.Children.Clear();
        foreach (var (mode, icon, name) in new[]
        {
            ("bookmarks", Ui.Star, "Favoritos"), ("reading", Ui.Reader, "Lista de Leitura"),
            ("history", Ui.Clock, "Histórico"), ("groups", Ui.Tabs, "Grupos de Abas"),
        })
        {
            var b = Ui.Tool(icon, name, () => { sidebarMode = mode; RenderSidebar(true); }, 14);
            b.Width = double.NaN;
            b.Height = 26;
            var segment = Ui.Box(b, mode == sidebarMode ? "Selected" : "Track", 13);
            if (mode != sidebarMode) segment.Background = Brushes.Transparent;
            sidebarModes.Children.Add(segment);
        }

        sidebarList.Children.Clear();
        var title = Ui.Text(sidebarMode switch { "bookmarks" => "Favoritos", "reading" => "Lista de Leitura", "history" => "Histórico", _ => "Grupos de Abas" }, 17, "Label", FontWeights.Bold);
        title.Margin = new Thickness(16, 2, 16, 8);
        sidebarList.Children.Add(title);
        var filter = sidebarFilter.Text.Trim();
        bool Match(Page p) => filter.Length == 0 || p.Title.Contains(filter, StringComparison.OrdinalIgnoreCase) || p.Url.Contains(filter, StringComparison.OrdinalIgnoreCase);

        if (sidebarMode == "groups")
        {
            if (IsPrivate) { Empty("Grupos não estão disponíveis na navegação privada."); return; }
            Row("Abas desta janela", null, () => OpenGroup(null), group == null);
            foreach (var g in Profile.Groups.ToList())
                Row(g.Name, Ui.Count(g.Urls.Count, "aba", "abas"), () => OpenGroup(g), g == group,
                    Ui.Item("Renomear", () => Rename(g), icon: Ui.Pen),
                    Ui.Item("Apagar Grupo", () =>
                    {
                        if (!Alert.Show(this, $"Apagar “{g.Name}”?", "As abas deste grupo serão fechadas.", "Apagar", "Cancelar", true)) return;
                        if (group == g) OpenGroup(null);
                        Profile.Groups.Remove(g);
                        Data.Save();
                    }, icon: Ui.Trash));
            var add = Ui.Push("Novo Grupo de Abas", NewGroup);
            add.Margin = new Thickness(12);
            sidebarList.Children.Add(add);
            return;
        }

        var list = sidebarMode switch { "bookmarks" => Profile.Favorites, "reading" => Profile.ReadingList, _ => Profile.History };
        var day = "";
        foreach (var p in list.Where(Match).Take(250).ToList())
        {
            if (sidebarMode == "history")
            {
                var d = p.When.Date == DateTime.Today ? "Hoje" : p.When.Date == DateTime.Today.AddDays(-1) ? "Ontem" : p.When.ToString(Marevo.Core.Loc.Current == "pt" ? "d 'de' MMMM" : "M", Marevo.Core.Loc.Culture);
                if (d != day)
                {
                    var h = Ui.Text(day = d, 11, "Label2", FontWeights.SemiBold);
                    h.Margin = new Thickness(16, 8, 16, 2);
                    sidebarList.Children.Add(h);
                }
            }
            Row(p.Title, Engine.Host(p.Url), () => Go(p.Url), p.Url == current?.Url && sidebarMode != "history",
                Ui.Item("Abrir em Nova Aba", () => NewTab(p.Url), icon: Ui.Plus),
                Ui.Item("Remover", () => { list.Remove(p); Data.Save(); }, icon: Ui.Trash));
        }
        if (list.Count == 0) Empty(sidebarMode switch
        {
            "bookmarks" => "Use Ctrl+D para adicionar a página atual.",
            "reading" => "Use Ctrl+Shift+D para guardar uma página para depois.",
            _ => "As páginas visitadas aparecem aqui.",
        });
        else if (sidebarMode == "history")
        {
            var clear = Ui.Push("Limpar Histórico…", ClearHistory);
            clear.Margin = new Thickness(12);
            sidebarList.Children.Add(clear);
        }
    }

    void Empty(string text)
    {
        var t = Ui.Text(text, 12, "Label2");
        t.TextWrapping = TextWrapping.Wrap;
        t.Margin = new Thickness(16, 6, 16, 6);
        sidebarList.Children.Add(t);
    }

    void Row(string title, string detail, Action click, bool selected, params MenuItem[] menu)
    {
        var stack = new StackPanel();
        stack.Children.Add(Ui.Text(title));
        if (!string.IsNullOrEmpty(detail)) stack.Children.Add(Ui.Text(detail, 11, "Label2"));
        var b = new Button { Content = stack, Style = (Style)FindResource("Push"), Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(8, 1, 8, 1), BorderThickness = new Thickness(0), HorizontalContentAlignment = HorizontalAlignment.Left };
        Ui.SetRadius(b, new CornerRadius(10));
        stack.Width = 222;
        if (!selected) b.Background = Brushes.Transparent;
        else b.SetResourceReference(BackgroundProperty, "Segment");
        if (!selected)
        {
            b.MouseEnter += (_, _) => b.SetResourceReference(BackgroundProperty, "Hover");
            b.MouseLeave += (_, _) => b.Background = Brushes.Transparent;
        }
        b.Click += (_, _) => click();
        if (menu.Length > 0) b.ContextMenuOpening += (_, e) => { e.Handled = true; Ui.ContextMenu(b, e, menu); };
        sidebarList.Children.Add(b);
    }

    void Rename(TabGroup g)
    {
        var box = new TextBox { Text = g.Name, Style = (Style)FindResource("Field") };
        var popup = Ui.Popover(sidebarModes, box, 240);
        box.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || box.Text.Trim().Length == 0) return;
            g.Name = box.Text.Trim();
            popup.IsOpen = false;
            Data.Save();
        };
        Dispatcher.BeginInvoke(() => { box.Focus(); box.SelectAll(); }, DispatcherPriority.Input);
    }

    void ClearHistory()
    {
        if (!Alert.Show(this, "Limpar o histórico?", "O histórico, os cookies e o cache deste perfil serão apagados, e você sairá dos sites em que está conectado. Não é possível desfazer.",
                "Limpar", "Cancelar", true)) return;
        Profile.History.Clear();
        closed.Clear();
        Icons.Clear();
        _ = current?.Core?.Profile.ClearBrowsingDataAsync(
            CoreWebView2BrowsingDataKinds.AllSite | CoreWebView2BrowsingDataKinds.BrowsingHistory |
            CoreWebView2BrowsingDataKinds.DiskCache | CoreWebView2BrowsingDataKinds.DownloadHistory);
        Data.Db.Trackers.Clear();
        Data.Save();
    }

    // ---------- Buscar na página ----------

    void ShowFind()
    {
        if (current?.IsNative == true) return;
        if (current?.Core == null) return;
        findBar.Visibility = Visibility.Visible;
        Ui.Appear(findBar);
        findBox.Focus();
        findBox.SelectAll();
        StartFind();
    }

    async void StartFind()
    {
        if (current?.Core == null || findBar.Visibility != Visibility.Visible) return;
        try
        {
            find?.Stop();
            find = current.Core.Find;
            if (findBox.Text.Length == 0) { findCount.Text = ""; return; }
            var options = Engine.Environment.CreateFindOptions();
            options.FindTerm = findBox.Text;
            options.SuppressDefaultFindDialog = true;
            options.ShouldHighlightAllMatches = true;
            var target = find;
            await target.StartAsync(options);
            findCount.Text = target.MatchCount == 0 ? "Não encontrado" : Ui.Count(target.MatchCount, "resultado", "resultados");
        }
        catch (Exception ex) { Data.Log(ex); }
    }

    void HideFind()
    {
        findBar.Visibility = Visibility.Collapsed;
        find?.Stop();
        find = null;
        current?.View?.Focus();
    }

    // ---------- Popovers e menus ----------

    public void Toast(string message)
    {
        if (toast != null) toast.IsOpen = false;
        var text = Ui.Text(message);
        text.HorizontalAlignment = HorizontalAlignment.Center;
        toast = Ui.Popover(addressPill, text, 280);
        toast.StaysOpen = true;
        var popup = toast;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.2) };
        timer.Tick += (_, _) => { timer.Stop(); popup.IsOpen = false; };
        timer.Start();
    }

    void ShowShield()
    {
        var tab = current;
        if (tab == null) return;
        var panel = new StackPanel();
        panel.Children.Add(Ui.Text(tab.IsInternal ? "Proteções" : tab.Host, 15, "Label", FontWeights.Bold));
        var count = Ui.Text(Ui.Count(tab.Blocked, "item bloqueado", "itens bloqueados") + " nesta página", 12, "Label2");
        count.Margin = new Thickness(0, 2, 0, 10);
        panel.Children.Add(count);

        if (!tab.IsInternal && tab.Host.Length > 0)
        {
            var site = Data.Site(tab.Host);
            void Toggle(string label, bool value, Action<bool> set)
            {
                var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
                var sw = new CheckBox { Style = (Style)FindResource("Switch"), IsChecked = value };
                AutomationProperties.SetName(sw, label);
                DockPanel.SetDock(sw, Dock.Right);
                row.Children.Add(sw);
                row.Children.Add(Ui.Text(label));
                sw.Click += (_, _) => set(sw.IsChecked == true);
                panel.Children.Add(row);
            }
            async void Commit(bool reload)
            {
                Data.Save(false);
                UpdateChrome(false);
                if (!reload) return;
                await tab.ReapplyBlockersAsync();
                tab.Core?.Reload();
            }
            Toggle("Bloquear anúncios neste site", !site.DisableBlockers, v => { Data.Site(tab.Host, true).DisableBlockers = !v; Commit(true); });
            Toggle("Permitir janelas pop-up", site.AllowPopups, v => { Data.Site(tab.Host, true).AllowPopups = v; Commit(false); });
            Toggle("Usar o Leitor automaticamente", site.AutoReader, v => { Data.Site(tab.Host, true).AutoReader = v; Commit(false); });
        }
        var more = Ui.Push("Ajustes de Privacidade…", () => OpenSettings(6));
        more.Margin = new Thickness(0, 10, 0, 0);
        panel.Children.Add(more);
        Ui.Popover(shieldButton, panel, 290);
    }

    void ShowShare()
    {
        Ui.Menu(Anchor(shareButton),
            Ui.Item("Copiar Link", CopyLink, icon: Ui.Copy),
            Ui.Item("Enviar por E-mail", () =>
            {
                var mail = $"mailto:?subject={Uri.EscapeDataString(current.Title)}&body={Uri.EscapeDataString(current.Url)}";
                Process.Start(new ProcessStartInfo(mail) { UseShellExecute = true });
            }, enabled: current?.IsInternal == false, icon: Ui.Mail),
            new Separator(),
            Ui.Item("Adicionar aos Favoritos", AddFavorite, "Ctrl+D", icon: Ui.Star),
            Ui.Item("Adicionar à Lista de Leitura", AddReading, "Ctrl+Shift+D", icon: Ui.Reader));
    }

    void ShowMore()
    {
        var profiles = new MenuItem[Data.Settings.Profiles.Count];
        for (int i = 0; i < profiles.Length; i++)
        {
            var p = Data.Settings.Profiles[i];
            profiles[i] = Ui.Item("Perfil: " + p, () => SwitchProfile(p), check: p == ProfileName, icon: Ui.Person);
        }
        var page = current?.IsNative != true;
        var items = new List<object>
        {
            Ui.Item("Nova Aba", () => NewTab(), "Ctrl+T", icon: Ui.Plus),
            Ui.Item("Nova Janela", () => OpenWindow(false), "Ctrl+N", icon: Ui.Frame),
            Ui.Item("Nova Janela Privada", () => OpenWindow(true), "Ctrl+Shift+N", icon: Ui.Hand),
            Ui.Item("Reabrir Aba Fechada", Reopen, "Ctrl+Shift+T", enabled: closed.Count > 0, icon: Ui.Undo),
            new Separator(),
            Ui.Item("Histórico", () => ShowSidebar("history"), "Ctrl+H", icon: Ui.Clock),
            Ui.Item("Downloads", () => OpenPage(Engine.DownloadsUrl), "Ctrl+J", icon: Ui.Download),
            Ui.Item("Buscar na Página", ShowFind, "Ctrl+F", enabled: page, icon: Ui.Search),
            Ui.Item("Ampliar", () => Zoom(.1), "Ctrl++", enabled: page, icon: Ui.ZoomIn),
            Ui.Item("Reduzir", () => Zoom(-.1), "Ctrl+-", enabled: page, icon: Ui.ZoomOut),
            Ui.Item("Imprimir…", () => current?.Core?.ShowPrintUI(), "Ctrl+P", enabled: page, icon: Ui.Print),
            Ui.Item(windowFull ? "Sair da Tela Cheia" : "Tela Cheia", ToggleFullScreen, "F11", icon: Ui.Expand),
            Ui.Item("Barra de Favoritos", () => { Data.Settings.ShowFavoritesBar = !Data.Settings.ShowFavoritesBar; Data.Save(); }, "Ctrl+Shift+B", Data.Settings.ShowFavoritesBar, icon: Ui.Star),
            Ui.Item("Modo Privacidade", () => Shield.Set(!Shield.On), check: Shield.On, icon: Ui.Shield),
            Ui.Item("Monitor de Atividade", OpenMonitor, "Shift+Esc", icon: Ui.Activity),
            Ui.Item("Faixa de Desempenho", ToggleStrip, check: strip_ != null, icon: Ui.Gauge),
            Ui.Item("Inspecionar Elemento", () => current?.Core?.OpenDevToolsWindow(), "F12", enabled: page && Data.Settings.DevTools, icon: Ui.Code),
            new Separator(),
        };
        if (profiles.Length > 1) { items.AddRange(profiles); items.Add(new Separator()); }
        items.Add(ShieldTabItem());
        items.Add(Ui.Item("Personalizar Barra de Ferramentas…", CustomizeToolbar, icon: Ui.Sliders));
        items.Add(Ui.Item("Ajustes…", () => OpenSettings(), "Ctrl+,", icon: Ui.Gear));
        items.Add(Ui.Item("Sobre o Marevo", () => OpenSettings(14), icon: Ui.Globe));
        if (NewVersion.Ready) items.Add(Ui.Item($"Reiniciar para Atualizar para a {NewVersion.Newer}", () => RestartToUpdate(), icon: Ui.Globe));
        else if (NewVersion.Newer is { } newer) items.Add(Ui.Item($"Atualizar para a Versão {newer}…", () => OpenSettings(14), icon: Ui.Globe));
        Ui.Menu(moreButton, items.ToArray());
    }

    // ---------- Downloads ----------

    static readonly HashSet<string> Programs = new(".exe .msi .msp .mst .msix .msixbundle .appx .appxbundle .appref-ms .application .bat .cmd .com .scr .cpl .pif .ps1 .psm1 .vbs .vbe .js .jse .wsf .wsh .hta .jar .reg .dll .lnk .inf .iso .img .vhd .apk .sh .py .gadget".Split(' '));
    static readonly Dictionary<CoreWebView2DownloadOperation, CoreWebView2> askers = new();

    /// <summary>O programa já chegou inteiro e o motor espera a resposta ao aviso de segurança.</summary>
    internal static bool Held(CoreWebView2DownloadOperation d) =>
        d.State == CoreWebView2DownloadState.InProgress && askers.ContainsKey(d) && d.TotalBytesToReceive is > 0 && (ulong)d.BytesReceived >= (ulong)d.TotalBytesToReceive.Value;

    /// <summary>Volta à aba que baixou e abre o aviso do motor, onde estão Manter e Excluir.</summary>
    internal static async void ReviewDownload(CoreWebView2DownloadOperation d)
    {
        if (!askers.TryGetValue(d, out var core)) return;
        var windows = Application.Current.Windows.OfType<BrowserWindow>().ToList();
        var (window, tab) = windows.SelectMany(w => w.AllTabs.Where(t => t.Core == core).Select(t => (w, t))).FirstOrDefault();
        if (tab == null) return;
        window.Select(tab);
        window.Activate();
        await Task.Delay(250);
        tab.Core?.OpenDefaultDownloadDialog();
    }

    public void OnDownload(object sender, CoreWebView2DownloadStartingEventArgs e)
    {
        // Programa sem assinatura o motor segura até a pessoa escolher Manter ou Excluir, e só o painel dele pergunta.
        var program = Programs.Contains(System.IO.Path.GetExtension(e.ResultFilePath).ToLowerInvariant());
        e.Handled = !program; // nos outros, o painel próprio no lugar do painel do motor
        var operation = e.DownloadOperation; // o motor devolve um objeto novo a cada consulta
        if (program && sender is CoreWebView2 core) askers[operation] = core;
        downloads.Insert(0, operation);
        downloadButton.Visibility = Visibility.Visible;
        var asked = false;
        operation.BytesReceivedChanged += (_, _) =>
        {
            if (asked || !Held(operation)) return;
            asked = true;
            Toast("Programa aguardando: no aviso, clique com o botão direito no arquivo e escolha Manter.");
        };
        operation.StateChanged += (_, _) =>
        {
            if (operation.State == CoreWebView2DownloadState.Completed) Toast("Download concluído.");
        };
        if (!program) Dispatcher.BeginInvoke(() => ShowDownloads(), DispatcherPriority.Background);
    }

    void ShowDownloads()
    {
        downloadButton.Visibility = Visibility.Visible;
        var panel = new StackPanel();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        void Render()
        {
            panel.Children.Clear();
            panel.Children.Add(Ui.Text("Downloads", 15, "Label", FontWeights.Bold));
            if (downloads.Count == 0) panel.Children.Add(Ui.Text("Nenhum download nesta sessão.", 12, "Label2"));
            foreach (var d in downloads)
            {
                var path = d.ResultFilePath;
                var info = new StackPanel();
                info.Children.Add(Ui.Text(System.IO.Path.GetFileName(path)));
                var total = d.TotalBytesToReceive;
                var state = d.State switch
                {
                    CoreWebView2DownloadState.Completed => d.BytesReceived < 1048576 ? $"{Math.Max(1, d.BytesReceived / 1024)} KB" : $"{d.BytesReceived / 1048576.0:0.0} MB",
                    CoreWebView2DownloadState.Interrupted => "Interrompido",
                    _ when Held(d) => "Aguardando sua confirmação",
                    _ => total is > 0 ? $"Baixando… {100.0 * d.BytesReceived / total.Value:0}%" : "Baixando…",
                };
                info.Children.Add(Ui.Text(state, 11, "Label2"));
                if (Held(d)) info.Children.Add(Ui.Push("Manter ou excluir…", () => ReviewDownload(d)));
                var row = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
                if (d.State == CoreWebView2DownloadState.InProgress)
                {
                    var cancel = Ui.Tool(Ui.Close, "Cancelar", d.Cancel, 11);
                    DockPanel.SetDock(cancel, Dock.Right);
                    row.Children.Add(cancel);
                }
                else
                {
                    var folder = Ui.Tool(Ui.Search, "Mostrar na pasta", () => Process.Start("explorer.exe", $"/select,\"{path}\""), 13);
                    DockPanel.SetDock(folder, Dock.Right);
                    row.Children.Add(folder);
                }
                row.Children.Add(info);
                panel.Children.Add(row);
            }
        }
        Render();
        System.Windows.Controls.Primitives.Popup popup = null;
        var all = Ui.Push("Ver todos os downloads", () => { popup.IsOpen = false; OpenPage(Engine.DownloadsUrl); });
        all.Margin = new Thickness(0, 10, 0, 0);
        popup = Ui.Popover(Anchor(downloadButton), new ScrollViewer { Content = new StackPanel { Children = { panel, all } }, MaxHeight = 360, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, 340);
        // desenha mais uma vez depois que o último termina, para mostrar o estado final
        var busy = true;
        timer.Tick += (_, _) =>
        {
            var running = downloads.Any(d => d.State == CoreWebView2DownloadState.InProgress);
            if (running || busy) Render();
            busy = running;
        };
        timer.Start();
        popup.Closed += (_, _) => timer.Stop();
    }

    /// <summary>Abre o instalador e fecha as janelas como de costume, para a sessão ser guardada; ele reabre o navegador.</summary>
    public bool RestartToUpdate()
    {
        if (!NewVersion.Install(true)) return false;
        foreach (var w in Application.Current.Windows.OfType<BrowserWindow>().ToList()) w.Close();
        return true;
    }
}
