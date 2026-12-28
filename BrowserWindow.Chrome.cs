using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Marevo.Core;
using Marevo.UI;

namespace Marevo;

public partial class BrowserWindow
{
    readonly Grid root = new();
    readonly StackPanel chrome = new();
    readonly Grid toolbar = new() { Height = 52, Margin = new Thickness(10, 0, 10, 0) };
    // Semáforos e botão da barra lateral: ficam parados no canto, sobre a barra lateral aberta.
    readonly StackPanel corner = new() { Orientation = Orientation.Horizontal, Height = 52, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(10, 0, 0, 0) };
    readonly StackPanel leading = new() { Orientation = Orientation.Horizontal };
    readonly StackPanel trailing = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
    readonly Grid center = new() { Margin = new Thickness(12, 0, 12, 0) };
    readonly Grid tabStrip = new() { Height = 32, Margin = new Thickness(10, 0, 10, 6) };
    readonly WrapPanel favoritesBar = new() { Margin = new Thickness(12, 0, 12, 6), Height = 26, ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Center };
    readonly StackPanel trafficLeft = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    readonly StackPanel trafficRight = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBox address = new() { BorderThickness = new Thickness(0), Background = Brushes.Transparent, FontSize = 13, VerticalContentAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center };
    readonly Rectangle progress = new() { Height = 2, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Opacity = 0, RadiusX = 1, RadiusY = 1 };
    // Ícone do site e endereço andam juntos: centrados em repouso, o campo inteiro ao digitar.
    readonly Image siteIcon = new() { Width = 16, Height = 16, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
    readonly Border shieldedMark = new() { Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed, ToolTip = "Modo Privacidade nesta aba: fora de prints e gravações" };
    readonly DockPanel addressLine = new() { HorizontalAlignment = HorizontalAlignment.Center };
    readonly Border addressPill = new() { Height = 32, CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1) };
    Button backButton, forwardButton, reloadButton, readerButton, shieldButton, downloadButton, sidebarButton, moreButton, shareButton, extensionButton;
    Popup suggestions;
    Border privateBadge;
    Button shieldBadge;
    Button activeClose;
    ListBox suggestionList;
    int suggestionRequest;
    static readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(3) };

    void BuildLayout()
    {
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        root.ColumnDefinitions.Add(new ColumnDefinition());

        BuildSidebar();
        root.Children.Add(sidebar);

        var main = new DockPanel();
        Grid.SetColumn(main, 1);
        root.Children.Add(main);
        BuildBar();
        DockPanel.SetDock(chromeHost, Dock.Top);
        main.Children.Add(chromeHost);
        main.Children.Add(BuildContent());
        Grid.SetColumnSpan(corner, 2);
        root.Children.Add(corner);
        corner.SizeChanged += (_, _) => FitToolbar();
        sidebar.SizeChanged += (_, _) => FitToolbar();
        Content = root;

        Ui.WindowButtons(trafficLeft, this, ("Fechar", Close), ("Minimizar", Minimize), ("Maximizar ou restaurar", MaximizeButton));
        // À direita vale o costume do Windows: minimizar, maximizar ou restaurar, e fechar na ponta.
        Ui.WindowButtons(trafficRight, this, ("Fechar", Close), ("Minimizar", Minimize), ("Maximizar ou restaurar", MaximizeButton));
        var closeRight = trafficRight.Children[0];
        trafficRight.Children.RemoveAt(0);
        trafficRight.Children.Add(closeRight);
        trafficLeft.Margin = new Thickness(4, 0, 8, 0);
        trafficRight.Margin = new Thickness(10, 0, 0, 0);

        sidebarButton = Ui.Tool(Ui.Sidebar, "Mostrar barra lateral (Ctrl+Shift+L)", () => ShowSidebar(null));
        backButton = Ui.Tool(Ui.Back, "Voltar (Alt+←)", Back);
        forwardButton = Ui.Tool(Ui.Forward, "Avançar (Alt+→)", Forward);
        // Como no Safari, o botão direito mostra as páginas visitadas na aba.
        backButton.ContextMenuOpening += (_, e) => { e.Handled = true; ShowPageHistory(backButton, true); };
        forwardButton.ContextMenuOpening += (_, e) => { e.Handled = true; ShowPageHistory(forwardButton, false); };
        downloadButton = Ui.Tool(Ui.Download, "Downloads (Ctrl+J)", () => ShowDownloads());
        downloadButton.Visibility = Visibility.Collapsed;
        extensionButton = Ui.Tool(Ui.Puzzle, "Extensões", ShowExtensions);
        extensionButton.Visibility = Visibility.Collapsed;
        shareButton = Ui.Tool(Ui.Share, "Compartilhar", ShowShare);
        moreButton = Ui.Tool(Ui.More, "Mais", ShowMore);
        if (IsPrivate)
        {
            privateBadge = Ui.Box(Ui.Text("Privado", 12, "Label", FontWeights.SemiBold), "Control", 11, new Thickness(10, 3, 10, 3));
            privateBadge.VerticalAlignment = VerticalAlignment.Center;
            privateBadge.Margin = new Thickness(8, 0, 0, 0);
        }
        toolbar.Background = Brushes.Transparent;
        toolbar.ContextMenuOpening += (_, e) =>
        {
            if (address.IsMouseOver) return;
            e.Handled = true;
            Ui.ContextMenu(toolbar, e, ShieldTabItem(), Ui.Item("Personalizar Barra de Ferramentas…", CustomizeToolbar, icon: Ui.Sliders));
        };

        BuildAddress();

        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        toolbar.ColumnDefinitions.Add(new ColumnDefinition());
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(center, 1);
        Grid.SetColumn(trailing, 2);
        toolbar.Children.Add(leading);
        toolbar.Children.Add(center);
        toolbar.Children.Add(trailing);
        center.SizeChanged += (_, _) => FitCompactTabs();
        leading.VerticalAlignment = trailing.VerticalAlignment = VerticalAlignment.Center;

        chrome.Children.Add(toolbar);
        chrome.Children.Add(favoritesBar);
        chrome.Children.Add(monitorBar);
        chrome.Children.Add(tabStrip);
        BuildMove();
        ApplyChromeSettings();
    }

    Border Group(params UIElement[] children)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var c in children) p.Children.Add(c);
        var b = Ui.Box(p, "Control", 16, new Thickness(1));
        b.BorderThickness = new Thickness(1);
        b.SetResourceReference(Border.BorderBrushProperty, "Stroke");
        b.Padding = new Thickness(0);
        b.VerticalAlignment = VerticalAlignment.Center;
        b.Margin = new Thickness(6, 0, 0, 0);
        return b;
    }

    void BuildAddress()
    {
        address.SetResourceReference(Control.ForegroundProperty, "Label");
        address.SetResourceReference(TextBoxBase.CaretBrushProperty, "Label");
        AutomationProperties.SetName(address, "Campo de busca e endereço");

        shieldButton = Ui.Tool(Ui.Shield, "Proteções deste site", ShowShield, 15);
        readerButton = Ui.Tool(Ui.Reader, "Mostrar Leitor (Ctrl+Shift+R)", () => current?.ToggleReader(), 15);
        reloadButton = Ui.Tool(Ui.Reload, "Recarregar (Ctrl+R)", () => Reload(), 15);
        foreach (var b in new[] { shieldButton, readerButton, reloadButton }) { b.Width = 28; b.Height = 28; }

        var hint = Ui.Text("Busque ou digite o nome do site", 13, "Label2");
        hint.HorizontalAlignment = HorizontalAlignment.Center;
        hint.IsHitTestVisible = false;
        hint.Margin = new Thickness(2, 0, 2, 0);
        address.TextChanged += (_, _) => hint.Visibility = address.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var left = new StackPanel { Orientation = Orientation.Horizontal, MinWidth = 56 };
        // No layout compacto o campo de endereço é a aba ativa: o X surge ao passar o mouse, como no Safari.
        activeClose = Ui.Tool(Ui.Close, "Fechar aba (Ctrl+W)", () => CloseTab(current), 10);
        activeClose.Width = activeClose.Height = 28;
        activeClose.Visibility = Visibility.Collapsed;
        addressPill.MouseEnter += (_, _) => UpdateActiveClose();
        addressPill.MouseLeave += (_, _) => UpdateActiveClose();
        left.Children.Add(activeClose);
        left.Children.Add(shieldButton);
        var right = new StackPanel { Orientation = Orientation.Horizontal, MinWidth = 56, HorizontalAlignment = HorizontalAlignment.Right };
        right.Children.Add(readerButton);
        right.Children.Add(reloadButton);
        var addressSpot = new Grid { Background = Brushes.Transparent, Children = { addressLine } };
        DockPanel.SetDock(shieldedMark, Dock.Left);
        shieldedMark.Child = Ui.Icon(Ui.Shield, 15, "Accent");
        addressLine.Children.Add(shieldedMark);
        DockPanel.SetDock(siteIcon, Dock.Left);
        addressLine.Children.Add(siteIcon);
        addressLine.Children.Add(address);
        addressSpot.MouseLeftButtonDown += (_, e) => { address.Focus(); e.Handled = true; };
        Grid.SetColumn(addressSpot, 1);
        Grid.SetColumn(hint, 1);
        Grid.SetColumn(right, 2);
        grid.Children.Add(left);
        grid.Children.Add(hint);
        grid.Children.Add(addressSpot);
        grid.Children.Add(right);
        progress.SetResourceReference(Shape.FillProperty, "Accent");
        progress.Margin = new Thickness(14, 0, 14, 0);
        Grid.SetColumnSpan(progress, 3);
        grid.Children.Add(progress);
        // Anel de foco do Mac, em volta do campo.
        var ring = new Border { CornerRadius = new CornerRadius(19), BorderThickness = new Thickness(3), Margin = new Thickness(-5, -4, -5, -4), Opacity = 0, IsHitTestVisible = false };
        ring.SetResourceReference(Border.BorderBrushProperty, "Accent");
        Grid.SetColumnSpan(ring, 3);
        grid.Children.Add(ring);
        addressPill.Child = grid;
        addressPill.Padding = new Thickness(1, 0, 1, 0);
        addressPill.SetResourceReference(Border.BackgroundProperty, "Control");
        addressPill.SetResourceReference(Border.BorderBrushProperty, "Stroke");
        Ui.Hit(addressPill);
        // Botão direito no endereço: o menu da aba. Digitando, continua o menu de texto.
        addressPill.PreviewMouseRightButtonDown += (_, e) => { if (!address.IsKeyboardFocused) e.Handled = true; };
        addressPill.PreviewMouseRightButtonUp += (_, e) =>
        {
            if (address.IsKeyboardFocused || current == null) return;
            e.Handled = true;
            Ui.MenuAt(addressPill, e.GetPosition(addressPill), TabMenu(current));
        };

        address.GotKeyboardFocus += (_, _) =>
        {
            ring.BeginAnimation(OpacityProperty, new DoubleAnimation(.55, TimeSpan.FromMilliseconds(Theme.Motion ? 160 : 0)));
            hint.HorizontalAlignment = HorizontalAlignment.Left;
            left.MinWidth = 10; // só centralizado o texto precisa de folga igual dos dois lados
            address.TextAlignment = TextAlignment.Left;
            siteIcon.Visibility = shieldedMark.Visibility = Visibility.Collapsed;
            addressLine.HorizontalAlignment = HorizontalAlignment.Stretch;
            address.Text = current == null || current.IsInternal ? "" : current.Url;
            Dispatcher.BeginInvoke(address.SelectAll);
        };
        address.LostKeyboardFocus += (_, _) =>
        {
            ring.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(Theme.Motion ? 160 : 0)));
            hint.HorizontalAlignment = HorizontalAlignment.Center;
            left.MinWidth = 56;
            address.TextAlignment = TextAlignment.Center;
            addressLine.HorizontalAlignment = HorizontalAlignment.Center;
            if (suggestions?.IsKeyboardFocusWithin != true) CloseSuggestions();
            UpdateChrome(true);
        };
        address.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (address.IsKeyboardFocusWithin) return;
            address.Focus();
            e.Handled = true;
        };
        address.ContextMenu = new ContextMenu(); // sem ele o WPF abre o menu padrão do campo
        address.ContextMenuOpening += (_, e) =>
        {
            e.Handled = true;
            address.Focus();
            var paste = Clipboard.ContainsText();
            Ui.ContextMenu(addressPill, e,
                Ui.Item("Recortar", address.Cut, "Ctrl+X", enabled: address.SelectionLength > 0, icon: Ui.Scissors),
                Ui.Item("Copiar", address.Copy, "Ctrl+C", enabled: address.SelectionLength > 0, icon: Ui.Copy),
                Ui.Item("Colar", address.Paste, "Ctrl+V", enabled: paste),
                Ui.Item("Colar e Buscar", () => Go(Clipboard.GetText()), enabled: paste),
                new Separator(),
                Ui.Item("Selecionar Tudo", address.SelectAll, "Ctrl+A"));
        };
        address.PreviewKeyDown += (_, e) =>
        {
            var n = suggestionList?.Items.Count ?? 0;
            if (e.Key is Key.Down or Key.Up && n > 0)
            {
                var i = suggestionList.SelectedIndex + (e.Key == Key.Down ? 1 : -1);
                suggestionList.SelectedIndex = Math.Clamp(i, 0, n - 1);
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                e.Handled = true;
                Go((suggestionList?.SelectedItem as ListBoxItem)?.Tag as string ?? address.Text);
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                CloseSuggestions();
                current?.View?.Focus();
            }
        };
        address.TextChanged += async (_, _) => await SuggestAsync();
    }

    void UpdateActiveClose() =>
        activeClose.Visibility = addressPill.IsMouseOver && Data.Settings.TabLayout == "compact" && tabs.Count > 1 && current?.Pinned == false
            ? Visibility.Visible : Visibility.Collapsed;

    public void FocusAddress()
    {
        if (chrome.Visibility != Visibility.Visible) return;
        Activate();
        address.Focus();
        address.SelectAll();
    }

    void CloseSuggestions()
    {
        suggestionRequest++;
        if (suggestions != null) suggestions.IsOpen = false;
        suggestions = null;
        suggestionList = null;
    }

    async Task SuggestAsync()
    {
        if (!address.IsKeyboardFocused) return;
        var text = address.Text.Trim();
        var request = ++suggestionRequest;
        if (text.Length == 0 || current != null && text == current.Url) { if (suggestions != null) suggestions.IsOpen = false; return; }

        var rows = new List<(string Icon, string Title, string Detail, string Target)>();
        rows.AddRange(Profile.Favorites.Concat(Profile.History)
            .Where(p => p.Url.Contains(text, StringComparison.OrdinalIgnoreCase) || p.Title.Contains(text, StringComparison.OrdinalIgnoreCase))
            .DistinctBy(p => p.Url).Take(5)
            .Select(p => (Ui.Globe, p.Title, p.Url, p.Url)));
        rows.Add((Ui.Search, text, "Pesquisar no " + Engine.SearchName, text));
        Show(rows);

        if (!Data.Settings.SearchSuggestions || IsPrivate || current?.Shielded == true || Engine.SuggestAddress == null || text.Contains("://")) return;
        await Task.Delay(160);
        if (request != suggestionRequest) return;
        try
        {
            using var doc = JsonDocument.Parse(await http.GetStringAsync(Engine.SuggestAddress + Uri.EscapeDataString(text)));
            if (request != suggestionRequest) return;
            rows.AddRange(doc.RootElement[1].EnumerateArray().Select(v => v.GetString()).Where(v => v != text).Take(5)
                .Select(v => (Ui.Search, v, "", v)));
            Show(rows);
        }
        catch { /* sem rede ou serviço indisponível: ficam as sugestões locais */ }
    }

    void Show(List<(string Icon, string Title, string Detail, string Target)> rows)
    {
        if (suggestions == null)
        {
            suggestionList = new ListBox { BorderThickness = new Thickness(0), Background = Brushes.Transparent, Focusable = false };
            suggestions = Ui.Popover(addressPill, suggestionList, Math.Max(420, addressPill.ActualWidth));
            suggestions.StaysOpen = true;
        }
        var selected = suggestionList.SelectedIndex;
        suggestionList.Items.Clear();
        foreach (var r in rows)
        {
            var line = new DockPanel { Height = 24 };
            var icon = Ui.Icon(r.Icon, 14, "Label2");
            icon.Margin = new Thickness(0, 0, 10, 0);
            line.Children.Add(icon);
            var title = Ui.Text(r.Title);
            title.MaxWidth = 300;
            line.Children.Add(title);
            var detail = Ui.Text(r.Detail, 12, "Label2");
            detail.Margin = new Thickness(10, 0, 0, 0);
            line.Children.Add(detail);
            var item = new ListBoxItem { Content = line, Tag = r.Target, Padding = new Thickness(6, 3, 6, 3) };
            item.SetResourceReference(ForegroundProperty, "Label");
            item.PreviewMouseLeftButtonDown += (_, e) => { e.Handled = true; Go(r.Target); };
            suggestionList.Items.Add(item);
        }
        suggestionList.SelectedIndex = selected < rows.Count ? selected : -1;
        suggestions.IsOpen = true;
    }

    // ---------- Atualização ----------

    readonly HashSet<BrowserTab> stale = new();

    public void Refresh(BrowserTab tab)
    {
        // Páginas que trocam o título sem parar pedem isto dezenas de vezes: uma vez por quadro basta.
        if (!tabs.Contains(tab) || !stale.Add(tab) || stale.Count > 1) return;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
        {
            var mine = stale.Contains(current);
            stale.Clear();
            RenderTabs();
            if (mine) UpdateChrome(true);
        });
    }

    public void RefreshShield(BrowserTab tab)
    {
        if (tab == current) shieldButton.ToolTip = ShieldTip(tab);
    }

    static string ShieldTip(BrowserTab t) => t.Blocked == 0 ? "Proteções deste site" : $"Proteções deste site: {Ui.Count(t.Blocked, "item bloqueado", "itens bloqueados")}";

    /// <summary>A barra de ferramentas começa depois do que estiver mais à direita: o canto fixo ou a barra lateral.</summary>
    void FitToolbar() => toolbar.Margin = new Thickness(Math.Max(10, 16 + corner.ActualWidth - sidebar.ActualWidth), 0, 10, 0);

    /// <summary>O endereço continua legível com muitas abas, sem expulsar as outras de uma janela estreita.</summary>
    void FitCompactTabs()
    {
        if (addressPill.Parent is not Grid host || host == center || host.ColumnDefinitions.Count == 0) return;
        host.ColumnDefinitions[Grid.GetColumn(addressPill)].MinWidth = Math.Min(280, center.ActualWidth * .55);
    }

    async void ShowPageHistory(Button anchor, bool back)
    {
        var core = current?.Core;
        if (core == null) return;
        try
        {
            using var doc = JsonDocument.Parse(await core.CallDevToolsProtocolMethodAsync("Page.getNavigationHistory", "{}"));
            var at = doc.RootElement.GetProperty("currentIndex").GetInt32();
            var entries = doc.RootElement.GetProperty("entries").EnumerateArray()
                .Select(x => (Id: x.GetProperty("id").GetInt32(), Title: x.GetProperty("title").GetString(), Url: x.GetProperty("url").GetString())).ToList();
            var list = back ? entries.Take(at).Reverse() : entries.Skip(at + 1);
            var items = list.Take(15).Select(x => (object)Ui.Item(Short(string.IsNullOrEmpty(x.Title) ? x.Url : x.Title),
                () => _ = core.CallDevToolsProtocolMethodAsync("Page.navigateToHistoryEntry", $"{{\"entryId\":{x.Id}}}"), icon: Ui.Globe)).ToArray();
            if (items.Length > 0) Ui.Menu(anchor, items);
        }
        catch (Exception ex) { Data.Log(ex); }
    }

    static string Short(string text) => text.Length > 60 ? text[..59] + "…" : text;

    void UpdateChrome(bool animate)
    {
        var t = current;
        if (t == null) return;
        Title = t.Shielded ? "Aba privada — Marevo" : $"{t.Title} — Marevo";
        ShowMonitorBar();
        backButton.IsEnabled = t.Core?.CanGoBack == true;
        forwardButton.IsEnabled = t.Core?.CanGoForward == true;
        readerButton.Visibility = t.CanRead && !t.IsInternal ? Visibility.Visible : Visibility.Hidden;
        reloadButton.Content = Ui.Icon(t.Loading ? Ui.Close : Ui.Reload, 15);
        reloadButton.ToolTip = t.Loading ? "Parar" : "Recarregar (Ctrl+R)";
        var off = Data.Site(t.Host).DisableBlockers || !Data.Settings.BlockAds;
        // Barra monocromática, como pede a Apple: riscado indica bloqueador desligado.
        shieldButton.Content = Ui.Icon(off ? Ui.Shield + " M4,4 L20,20" : Ui.Shield, 15, off ? "Label2" : "Label");
        shieldButton.ToolTip = ShieldTip(t);
        shieldButton.Visibility = reloadButton.Visibility = t.IsInternal ? Visibility.Collapsed : Visibility.Visible;
        storeBar.Visibility = !IsPrivate && ChromeStore.IsStorePage(t.Url) ? Visibility.Visible : Visibility.Collapsed;
        if (!address.IsKeyboardFocused)
        {
            var text = t.IsNative ? Marevo.Core.Loc.T(t.Title) : t.IsStart || t.Url == "about:blank" ? "" : t.Url;
            if (text.StartsWith("http") && !Data.Settings.FullAddress)
                text = (text.StartsWith("http://") ? Marevo.Core.Loc.T("Não seguro — ") : "") + Engine.Host(text).Replace("www.", "");
            address.Text = text;
            var icon = !t.IsInternal && !t.IsStart && !t.Loading && text.Length > 0 ? t.Icon : null;
            siteIcon.Source = icon;
            siteIcon.Visibility = icon != null ? Visibility.Visible : Visibility.Collapsed;
            shieldedMark.Visibility = t.Shielded ? Visibility.Visible : Visibility.Collapsed;
        }
        if (!animate) return;
        var width = Math.Max(0, addressPill.ActualWidth - 30) * t.Progress;
        if (t.Loading)
        {
            if (progress.Opacity == 0) { progress.BeginAnimation(WidthProperty, null); progress.Width = 0; }
            progress.BeginAnimation(OpacityProperty, null);
            progress.Opacity = 1;
            progress.BeginAnimation(WidthProperty, new DoubleAnimation(width, TimeSpan.FromMilliseconds(Theme.Motion ? 300 : 0)));
        }
        else
        {
            if (progress.Opacity == 0 || !Theme.Motion) { progress.BeginAnimation(OpacityProperty, null); progress.Opacity = 0; return; }
            // Completa a barra e só então a apaga.
            progress.BeginAnimation(WidthProperty, new DoubleAnimation(width, TimeSpan.FromMilliseconds(180)));
            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(250)) { BeginTime = TimeSpan.FromMilliseconds(180), FillBehavior = FillBehavior.Stop };
            progress.Opacity = 0;
            fade.From = 1;
            progress.BeginAnimation(OpacityProperty, fade);
        }
    }

    void ApplyChromeSettings()
    {
        BuildToolbar();
        var s = Data.Settings;
        trafficLeft.Visibility = s.WindowButtons == "left" ? Visibility.Visible : Visibility.Collapsed;
        trafficRight.Visibility = s.WindowButtons == "right" ? Visibility.Visible : Visibility.Collapsed;

        favoritesBar.Children.Clear();
        ShowMonitorBar();
        foreach (var f in Profile.Favorites)
        {
            var b = Ui.Push(f.Title, () => Go(f.Url));
            b.ToolTip = f.Url;
            b.FontSize = 12;
            b.Padding = new Thickness(9, 3, 9, 3);
            b.Margin = new Thickness(1, 0, 1, 0);
            b.BorderThickness = new Thickness(0);
            b.Background = Brushes.Transparent;
            b.MouseEnter += (_, _) => b.SetResourceReference(BackgroundProperty, "Hover");
            b.MouseLeave += (_, _) => b.Background = Brushes.Transparent;
            b.MaxWidth = 160;
            favoritesBar.Children.Add(Ui.Hit(b));
        }
    }

    // ---------- Faixa de abas ----------

    void RenderTabs()
    {
        var compact = Data.Settings.TabLayout == "compact";
        UpdateActiveClose();
        // No layout compacto, não reorganiza enquanto a pessoa digita no endereço.
        if (compact && address.IsKeyboardFocused && addressPill.Parent != center && addressPill.Parent != null) return;
        if (dragged != null) return; // o arrasto redesenha ao terminar
        var before = TabPositions();
        tabElements.Clear();
        addressPill.RenderTransform = null;
        tabStrip.Children.Clear();
        tabStrip.ColumnDefinitions.Clear();
        foreach (var child in center.Children.OfType<Grid>().ToList()) child.Children.Clear();
        // Só move o campo de endereço quando necessário, para não perder o foco.
        var direct = !compact || !ShowTabs;
        if (direct)
        {
            if (addressPill.Parent != center)
            {
                (addressPill.Parent as Panel)?.Children.Remove(addressPill);
                center.Children.Clear();
                center.Children.Add(addressPill);
            }
            foreach (var c in center.Children.Cast<UIElement>().Where(c => c != addressPill).ToList()) center.Children.Remove(c);
            addressPill.MaxWidth = 640;
        }
        tabStrip.Visibility = !compact && ShowTabs && !overviewOpen ? Visibility.Visible : Visibility.Collapsed;
        if (!ShowTabs || current == null) { SettleTabs(new()); return; }

        var host = tabStrip;
        if (compact)
        {
            (addressPill.Parent as Panel)?.Children.Remove(addressPill);
            center.Children.Clear();
            host = new Grid { Height = 32 };
            center.Children.Add(host);
            addressPill.MaxWidth = double.PositiveInfinity;
        }
        else
        {
            // Trilho único, com a aba ativa em relevo.
            var track = Ui.Box(null, "Track", 16);
            Grid.SetColumnSpan(track, tabs.Count);
            host.Children.Add(track);
        }

        for (int i = 0; i < tabs.Count; i++)
        {
            var tab = tabs[i];
            var active = tab == current;
            host.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = tab.Pinned && !(compact && active) ? new GridLength(40) : new GridLength(compact && active ? 3 : 1, GridUnitType.Star),
            });
            FrameworkElement element = compact && active ? addressPill : TabItem(tab, active);
            element.Margin = new Thickness(2, compact ? 0 : 2, 2, compact ? 0 : 2);
            Grid.SetColumn(element, i);
            if (!compact && i + 1 < tabs.Count && !active && tabs[i + 1] != current)
            {
                var line = new Rectangle { Width = 1, Height = 14, HorizontalAlignment = HorizontalAlignment.Right };
                line.SetResourceReference(Shape.FillProperty, "Stroke");
                Grid.SetColumn(line, i);
                host.Children.Add(line);
            }
            host.Children.Add(element);
            tabElements[tab] = element;
        }
        if (compact) FitCompactTabs();
        SettleTabs(before);
        if (!compact) addressPill.Margin = new Thickness(0);
    }

    FrameworkElement TabItem(BrowserTab tab, bool active)
    {
        var compact = Data.Settings.TabLayout == "compact";
        var content = new DockPanel { LastChildFill = true };
        var close = Ui.Tool(Ui.Close, "Fechar aba (Ctrl+W)", () => CloseTab(tab), 10);
        close.Width = close.Height = 22;
        close.Visibility = Visibility.Hidden;
        DockPanel.SetDock(close, Dock.Left);
        if (!tab.Pinned) content.Children.Add(close);

        if (tab.Core is { } core && (core.IsDocumentPlayingAudio || core.IsMuted))
        {
            var sound = Ui.Tool(core.IsMuted ? Ui.Muted : Ui.Sound, core.IsMuted ? "Ativar som" : "Silenciar aba",
                () => core.IsMuted = !core.IsMuted, 13);
            sound.Width = sound.Height = 22;
            DockPanel.SetDock(sound, Dock.Right);
            content.Children.Add(sound);
        }
        else if (!tab.Pinned) content.Children.Add(Dock_(new Border { Width = 22 }, Dock.Right));

        var label = new DockPanel { HorizontalAlignment = HorizontalAlignment.Center };
        // Aba protegida fora de vista não mostra nem o nome: a barra de abas pode estar sendo capturada.
        var name = tab.Shielded && !active ? "Aba privada" : tab.Title;
        var icon = tab.Icon != null && !tab.Shielded ? (FrameworkElement)new Image { Source = tab.Icon, Width = 14, Height = 14 } : Ui.Icon(tab.Shielded ? Ui.Shield : tab.Glyph, tab.Shielded ? 15 : 13, tab.Shielded ? "Accent" : "Label2");
        label.Children.Add(icon);
        if (!tab.Pinned)
        {
            var title = Ui.Text(name, 12, active ? "Label" : "Label2", active ? FontWeights.SemiBold : FontWeights.Normal);
            title.Margin = new Thickness(6, 0, 0, 0);
            label.Children.Add(title);
        }
        content.Children.Add(label);

        var border = Ui.Box(content, active ? "Selected" : "TabGlass", compact ? 16 : 14, new Thickness(3, 0, 3, 0));
        border.BorderThickness = new Thickness(1);
        if (active || compact) border.SetResourceReference(Border.BorderBrushProperty, "Highlight");
        else border.Background = border.BorderBrush = Brushes.Transparent; // no trilho, só a ativa tem relevo
        border.FocusVisualStyle = (Style)FindResource("Focus");
        border.ToolTip = name;
        border.Focusable = true;
        AutomationProperties.SetName(border, name);
        if (tab.Sleeping) border.Opacity = .6;
        border.MouseEnter += (_, _) => { close.Visibility = Visibility.Visible; if (!active && !compact) border.SetResourceReference(Border.BackgroundProperty, "Hover"); };
        border.MouseLeave += (_, _) => { close.Visibility = Visibility.Hidden; if (!active && !compact) border.Background = Brushes.Transparent; };
        border.MouseLeftButtonUp += (_, _) => Select(tab);
        MakeDraggable(border, () => tab, 5);
        border.KeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Space && e.OriginalSource == border) Select(tab); };
        border.MouseDown += (_, e) => { if (e.ChangedButton == MouseButton.Middle) CloseTab(tab); };
        border.ContextMenuOpening += (_, e) =>
        {
            e.Handled = true;
            Ui.ContextMenu(border, e, TabMenu(tab));
        };
        return Ui.Hit(border);

        static UIElement Dock_(UIElement e, Dock d) { DockPanel.SetDock(e, d); return e; }
    }

    object[] TabMenu(BrowserTab tab) => new object[]
    {
                Ui.Item("Recarregar Aba", () => tab.Core?.Reload(), icon: Ui.Reload),
                Ui.Item("Duplicar Aba", () => { NewTab(tab.Url); if (tab.Shielded && current != null) SetShield(current, true); }, icon: Ui.Copy),
                Ui.Item("Modo Privacidade Nesta Aba", () =>
                {
                    SetShield(tab, !tab.Shielded);
                    if (tab.Shielded) Toast("Aba privada: usa os seus logins, não grava nada e não aparece em prints.");
                }, check: tab.Shielded, icon: Ui.Shield),
                Ui.Item(tab.Pinned ? "Desafixar Aba" : "Fixar Aba", () =>
                {
                    tab.Pinned = !tab.Pinned;
                    tabs.Remove(tab);
                    tabs.Insert(tabs.Count(t => t.Pinned && t != tab), tab);
                    RenderTabs();
                }, icon: Ui.Pin),
                Ui.Item(tab.Core?.IsMuted == true ? "Ativar Som" : "Silenciar Aba", () => { if (tab.Core != null) tab.Core.IsMuted = !tab.Core.IsMuted; }, icon: tab.Core?.IsMuted == true ? Ui.Sound : Ui.Muted),
                new Separator(),
                Ui.Item("Mover Aba para Nova Janela", () => DetachTab(tab, new Point(Left + 40, Top + 40)), enabled: tabs.Count > 1, icon: Ui.Frame),
                Ui.Item("Mesclar Todas as Janelas", MergeWindows, enabled: Siblings.Any()),
                Ui.Item("Novo Grupo com Estas Abas", NewGroup, enabled: !IsPrivate, icon: Ui.Tabs),
                new Separator(),
                Ui.Item("Fechar Aba", () => CloseTab(tab), "Ctrl+W", icon: Ui.Close),
                Ui.Item("Fechar as Outras Abas", () =>
                {
                    Select(tab);
                    foreach (var t in tabs.Where(t => t != tab && !t.Pinned).ToList()) CloseTab(t);
                })
    };
}
