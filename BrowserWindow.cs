using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Marevo.Core;
using Marevo.UI;

namespace Marevo;

public partial class BrowserWindow : Window
{
    public readonly string ProfileName;
    public readonly bool IsPrivate;
    public ProfileData Profile => Data.Profile(ProfileName);
    public string ProfileId => "p" + Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes(ProfileName))[..Math.Min(40, ProfileName.Length * 2)];

    public readonly Grid Views = new();
    readonly List<BrowserTab> tabs = new();
    readonly Stack<(string Url, bool Shielded)> closed = new();
    BrowserTab current;
    TabGroup group;

    public BrowserWindow(string profile, bool isPrivate)
    {
        ProfileName = profile;
        IsPrivate = isPrivate;
        Title = "Marevo";
        Width = 1240; Height = 800; MinWidth = 640; MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        SetResourceReference(BackgroundProperty, "Window");
        FontFamily = (FontFamily)FindResource("UiFont");
        UseLayoutRounding = true;
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 48, GlassFrameThickness = new Thickness(-1), UseAeroCaptionButtons = false,
            ResizeBorderThickness = new Thickness(6), CornerRadius = new CornerRadius(12),
        });

        BuildLayout();

        SourceInitialized += (_, _) => Theme.Backdrop(this);
        StateChanged += (_, _) => { FitMaximized(); if (WindowState != WindowState.Minimized) current?.Slim(false); };
        PreviewKeyDown += OnKey;
        Data.Changed += OnDataChanged;
        SourceInitialized += (_, _) => ApplyTabShield();
        Closed += (_, _) => Shield.Window(hiddenHandle, false);
        Theme.Changed += OnDataChanged;
        var sleeper = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        sleeper.Tick += (_, _) =>
        {
            // Fora da vista há um minuto, a página devolve a memória que não está usando; ao voltar, segue normal.
            foreach (var t in tabs) t.Slim(WindowState == WindowState.Minimized || t != current && DateTime.Now - t.LastActive > TimeSpan.FromMinutes(1));
            var minutes = Data.Settings.SleepMinutes;
            if (minutes <= 0) return;
            foreach (var t in tabs.Where(t => t != current && DateTime.Now - t.LastActive > TimeSpan.FromMinutes(minutes))) t.Sleep();
        };
        sleeper.Start();
        Closing += (_, _) => SaveSession();
        Closed += (_, _) =>
        {
            sleeper.Stop();
            Data.Changed -= OnDataChanged;
            Theme.Changed -= OnDataChanged;
            foreach (var t in tabs.ToList()) t.Dispose();
        };
    }

    // ---------- Abas ----------

    public void Restore(string url)
    {
        if (Data.Settings.OpenWith == "session" && !IsPrivate)
            foreach (var s in Profile.Session.ToList())
                tabs.Add(new BrowserTab(this, s.Url, s.Title) { Pinned = s.Pinned, Shielded = s.Shielded });
        if (url != null) NewTab(Engine.Resolve(url));
        else if (tabs.Count == 0) NewTab();
        else Select(tabs[^1]);
    }

    string NewTabUrl() => Data.Settings.NewTab switch
    {
        "home" => Engine.Resolve(Data.Settings.HomePage),
        "blank" => "about:blank",
        _ => Engine.StartUrl,
    };

    public IEnumerable<BrowserTab> AllTabs => tabs;

    public BrowserTab AddTab(string url, BrowserTab after = null)
    {
        var tab = new BrowserTab(this, url);
        var i = after == null ? -1 : tabs.IndexOf(after);
        if (i < 0) tabs.Add(tab); else tabs.Insert(i + 1, tab);
        return tab;
    }

    public void NewTab(string url = null)
    {
        var tab = AddTab(url ?? NewTabUrl());
        Select(tab);
        if (url == null) Dispatcher.BeginInvoke(FocusAddress, DispatcherPriority.Input);
    }

    public async void Select(BrowserTab tab, bool keepOverview = false)
    {
        if (!tabs.Contains(tab)) return;
        if (!keepOverview) HideOverview(tab);
        if (current != null && current != tab) current.LastActive = DateTime.Now;
        // O texto digitado pertence à aba anterior: solta o campo para ele mostrar a nova.
        if (current != tab && address.IsKeyboardFocused) System.Windows.Input.Keyboard.ClearFocus();
        current = tab;
        ApplyTabShield();
        RenderTabs();
        UpdateChrome(true);
        if (!await tab.EnsureAsync() || current != tab || tab.Face == null) return;
        tab.Wake();
        foreach (var t in tabs) if (t.Face != null) t.Face.Visibility = t == tab ? Visibility.Visible : Visibility.Hidden;
        _ = CaptureLaterAsync(tab);
        if (!address.IsKeyboardFocused && !overviewOpen) tab.Face.Focus();
        UpdateChrome(true);
    }

    public void CloseTab(BrowserTab tab)
    {
        var i = tabs.IndexOf(tab);
        if (i < 0) return;
        if (!IsPrivate && !tab.IsStart && !tab.Shielded) closed.Push((tab.Url, tab.Shielded));
        tabs.RemoveAt(i);
        tab.Dispose();
        if (tabs.Count == 0)
        {
            if (group != null) { NewTab(); return; }
            Close();
            return;
        }
        if (current == tab) Select(tabs[Math.Min(i, tabs.Count - 1)], overviewOpen); else RenderTabs();
        if (overviewOpen) RefreshCards();
    }

    void Reopen()
    {
        if (closed.Count == 0) return;
        Restore(closed.Pop());
    }

    void Restore((string Url, bool Shielded) tab)
    {
        NewTab(tab.Url);
        if (tab.Shielded && current != null) SetShield(current, true);
    }

    void SaveSession()
    {
        if (IsPrivate || emptied) return; // a última aba foi para outra janela
        if (group != null) { group.Urls = tabs.Where(t => !t.IsInternal && !t.Shielded).Select(t => t.Url).ToList(); }
        else
        {
            Profile.Session = tabs.Where(t => !t.Shielded && (!t.IsStart || t.Pinned))
                .Select(t => new SessionTab { Url = t.Url, Title = t.Title, Pinned = t.Pinned, Shielded = t.Shielded }).ToList();
        }
        Data.Save(false);
    }

    /// <summary>Troca as abas da janela pelas de um grupo (null volta às abas soltas).</summary>
    public void OpenGroup(TabGroup next)
    {
        if (next == group) return;
        SaveSession();
        foreach (var t in tabs) t.Dispose();
        tabs.Clear();
        current = null;
        group = next;
        if (group != null) foreach (var u in group.Urls) tabs.Add(new BrowserTab(this, u));
        else foreach (var s in Profile.Session) tabs.Add(new BrowserTab(this, s.Url, s.Title) { Pinned = s.Pinned, Shielded = s.Shielded });
        if (tabs.Count == 0) NewTab(); else Select(tabs[0]);
        RenderSidebar();
    }

    void NewGroup()
    {
        var g = new TabGroup { Name = $"Grupo {Profile.Groups.Count + 1}" };
        g.Urls = tabs.Where(t => !t.IsInternal && !t.Shielded).Select(t => t.Url).ToList();
        Profile.Groups.Add(g);
        OpenGroup(g);
        ShowSidebar("groups");
        Data.Save(false);
    }

    // ---------- Navegação ----------

    void Go(string text)
    {
        CloseSuggestions();
        var url = Engine.Resolve(text);
        if (url == Engine.MonitorUrl) { OpenMonitor(); return; }
        if (url is Engine.SettingsUrl or Engine.DownloadsUrl) { OpenPage(url); return; }
        if (current.IsNative)
        {
            // A tela nativa não navega: uma página toma o lugar dela.
            var old = current;
            var page = AddTab(url, old);
            Select(page);
            CloseTab(old);
            return;
        }
        current.Navigate(url);
        current.View?.Focus();
    }

    void Back() { if (current?.Core?.CanGoBack == true) current.Core.GoBack(); }
    void Forward() { if (current?.Core?.CanGoForward == true) current.Core.GoForward(); }

    void Reload(bool hard = false)
    {
        var core = current?.Core;
        if (core == null) return;
        if (current.RetryRefused()) return;
        if (current.Loading) core.Stop();
        else if (hard) _ = core.CallDevToolsProtocolMethodAsync("Page.reload", "{\"ignoreCache\":true}");
        else core.Reload();
    }

    void Zoom(double delta)
    {
        if (current?.View == null) return;
        var z = delta == 0 ? Data.Settings.DefaultZoom : Math.Clamp(current.View.ZoomFactor + delta, .5, 3);
        current.View.ZoomFactor = z;
        if (!IsPrivate && !current.Shielded && current.Host.Length > 0) { Data.Site(current.Host, true).Zoom = delta == 0 ? 0 : z; Data.Save(false); }
        Toast($"Zoom {z:P0}");
    }

    void AddFavorite()
    {
        if (current == null || current.IsInternal) return;
        var list = Profile.Favorites;
        if (list.All(f => f.Url != current.Url)) list.Add(new Page(current.Url, current.Title, DateTime.Now));
        Data.Save();
        Toast("Adicionado aos Favoritos.");
    }

    void AddReading()
    {
        if (current == null || current.IsInternal) return;
        var list = Profile.ReadingList;
        list.RemoveAll(f => f.Url == current.Url);
        list.Insert(0, new Page(current.Url, current.Title, DateTime.Now));
        Data.Save();
        Toast("Adicionado à Lista de Leitura.");
    }

    void CopyLink()
    {
        if (current == null || current.IsInternal) return;
        try { Clipboard.SetText(current.Url); Toast("Link copiado."); }
        catch (Exception ex) { Data.Log(ex); }
    }

    void OpenWindow(bool isPrivate, string profile = null)
    {
        var w = new BrowserWindow(profile ?? ProfileName, isPrivate) { Left = Left + 28, Top = Top + 28, WindowStartupLocation = WindowStartupLocation.Manual };
        w.Show();
        w.NewTab();
    }

    public void SwitchProfile(string name)
    {
        Data.Settings.CurrentProfile = name;
        Data.Save(false);
        var existing = Application.Current.Windows.OfType<BrowserWindow>().FirstOrDefault(w => w.ProfileName == name && !w.IsPrivate);
        if (existing != null) { existing.Activate(); return; }
        var w = new BrowserWindow(name, false);
        w.Show();
        w.Restore(null);
    }

    void OpenSettings(int? pane = null)
    {
        var tab = OpenPage(Engine.SettingsUrl);
        void Go() => (tab.Native as SettingsView)?.Go(pane);
        if (tab.Native != null) Go(); else Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, Go);
    }

    bool fullScreen, windowFull, pageFull;
    public bool FullScreen => fullScreen;
    WindowState previousState;

    /// <summary>Tela cheia pedida pela página (vídeo): esconde toda a interface.</summary>
    public void SetFullScreen(bool on) { pageFull = on; ApplyFullScreen(); }

    /// <summary>Tela cheia da janela: como no Safari, a barra de ferramentas continua visível.</summary>
    void ToggleFullScreen() { windowFull = !windowFull; ApplyFullScreen(); }

    /// <summary>Maximizada, a janela passa 8 px da área livre em cada lado; a margem traz o conteúdo de volta.</summary>
    void FitMaximized() => root.Margin = new Thickness(WindowState == WindowState.Maximized && !fullScreen ? 8 : 0);

    void Minimize() => WindowState = WindowState.Minimized;

    void MaximizeButton()
    {
        if (fullScreen) { ToggleFullScreen(); return; }
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    void ApplyFullScreen()
    {
        chrome.Visibility = corner.Visibility = pageFull ? Visibility.Collapsed : Visibility.Visible;
        sidebar.Visibility = sidebarOpen && !pageFull ? Visibility.Visible : Visibility.Collapsed;
        var on = windowFull || pageFull;
        if (on == fullScreen) return;
        fullScreen = on;
        if (on)
        {
            previousState = WindowState;
            WindowState = WindowState.Normal;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowState = WindowState.Maximized;
        }
        else
        {
            ResizeMode = ResizeMode.CanResize;
            WindowStyle = WindowStyle.SingleBorderWindow;
            // Passa pelo tamanho normal para o Windows recalcular a área livre e não cobrir a barra de tarefas.
            WindowState = WindowState.Normal;
            WindowState = previousState;
        }
        FitMaximized();
        Theme.Backdrop(this);
    }

    // ---------- Atalhos (Ctrl no lugar de ⌘) ----------

    void OnKey(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        var shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        var alt = (Keyboard.Modifiers & ModifierKeys.Alt) != 0;
        Action action = null;
        if (ctrl && !alt)
        {
            action = key switch
            {
                Key.T => shift ? Reopen : () => NewTab(),
                Key.N => () => OpenWindow(shift),
                Key.W => () => { if (shift) Close(); else CloseTab(current); },
                Key.L => shift ? () => ShowSidebar("bookmarks") : FocusAddress,
                Key.R => shift ? current.ToggleReader : () => Reload(),
                Key.D => shift ? AddReading : AddFavorite,
                Key.F => ShowFind,
                Key.H => () => ShowSidebar("history"),
                Key.Y => () => ShowSidebar("history"),
                Key.B when shift => () => { Data.Settings.ShowFavoritesBar = !Data.Settings.ShowFavoritesBar; Data.Save(); },
                Key.J => () => OpenPage(Engine.DownloadsUrl),
                Key.OemComma => () => OpenSettings(),
                Key.OemPlus or Key.Add => () => Zoom(.1),
                Key.OemMinus or Key.Subtract => () => Zoom(-.1),
                Key.D0 or Key.NumPad0 => () => Zoom(0),
                Key.Oem5 or Key.OemBackslash => ShowOverview,
                Key.P => () => current?.Core?.ShowPrintUI(),
                Key.Tab => () => Cycle(shift ? -1 : 1),
                >= Key.D1 and <= Key.D9 => () => { var i = key == Key.D9 ? tabs.Count - 1 : key - Key.D1; if (i < tabs.Count) Select(tabs[i]); },
                _ => null,
            };
        }
        else if (alt && key == Key.Left) action = Back;
        else if (alt && key == Key.Right) action = Forward;
        else if (shift && key == Key.Escape) action = () => OpenMonitor();
        else if (key == Key.F5) action = () => Reload(shift);
        else if (key == Key.F11) action = () => ToggleFullScreen();
        else if (key == Key.Escape && Ui.ClosePopovers()) { e.Handled = true; return; }
        else if (key == Key.Escape && overviewOpen) action = () => HideOverview();
        else if (key == Key.Escape && findBar.Visibility == Visibility.Visible) action = HideFind;
        if (action == null) return;
        e.Handled = true;
        Dispatcher.BeginInvoke(action);
    }

    void Cycle(int step)
    {
        if (tabs.Count > 1) Select(tabs[(tabs.IndexOf(current) + step + tabs.Count) % tabs.Count]);
    }

    void OnDataChanged()
    {
        Dispatcher.BeginInvoke(async () =>
        {
            ApplyChromeSettings();
            RenderTabs();
            RenderSidebar();
            UpdateChrome(false);
            foreach (var t in tabs) await t.ApplySettingsAsync();
        });
    }
}
