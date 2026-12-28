using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shell;
using Microsoft.Win32;
using Marevo.Core;
using Marevo.UI;

namespace Marevo;

/// <summary>Ajustes em uma aba, no desenho do medidor: áreas no topo e caixas de borda fina.</summary>
public class SettingsView : UserControl, IHeaded
{
    readonly BrowserWindow owner;
    BrowserTab tab => owner.Tabs.FirstOrDefault(t => t.Core != null && !t.Shielded); // a aba privada tem um motor sem extensões // o motor, para dados de sites e extensões
    int current = -1;
    readonly ScrollViewer scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    StackPanel body = new();
    static Settings S => Data.Settings;
    readonly Action<int> mark;
    public FrameworkElement Head { get; }

    (string Name, string Icon, Action Build)[] Panes => new (string, string, Action)[]
    {
        ("Geral", Ui.Gear, General), ("Abas", Ui.Tabs, Tabs), ("Preencher", Ui.Pen, AutoFill),
        ("Senhas", Ui.Key, Passwords), ("Busca", Ui.Search, Search), ("Segurança", Ui.Lock, Security),
        ("Privacidade", Ui.Hand, Privacy), ("Sites", Ui.Globe, Sites), ("Perfis", Ui.Person, Profiles),
        ("Extensões", Ui.Puzzle, Extensions), ("Aparência", Ui.Star, Appearance), ("Avançado", Ui.Sliders, Advanced),
        ("Desempenho", Ui.Gauge, Performance), ("Notícias", Ui.Reader, Feed), ("Sobre", Ui.Globe, About),
    };

    bool passwordsUnlocked; // vale só enquanto a aba dos Ajustes está à vista

    static Color Tone(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    public SettingsView(BrowserWindow owner)
    {
        this.owner = owner;
        SetResourceReference(Control.ForegroundProperty, "Label");
        FontFamily = (FontFamily)Application.Current.FindResource("UiFont");
        Focusable = true;
        FocusVisualStyle = null;
        (Head, mark) = Headed.Bar(Panes.Select(p => p.Name).ToArray(), Select);
        scroll.Focusable = false;
        Content = new Grid { Children = { new Glow(), scroll } };
        IsVisibleChanged += (_, _) => { if (!IsVisible) passwordsUnlocked = false; };
        Select(S.LastSettingsPane);
    }

    /// <summary>Nulo fica na última área vista.</summary>
    public void Go(int? pane) { if (pane is int n) Select(n); }

    void Select(int index) => Select(index, false);

    void Select(int index, bool keepPlace)
    {
        var place = keepPlace ? scroll.VerticalOffset : 0;
        var panes = Panes;
        index = Math.Clamp(index, 0, panes.Length - 1);
        current = S.LastSettingsPane = index;
        Data.Save(false);
        mark(index);
        card = null;
        body = new StackPanel { Margin = new Thickness(24, 0, 24, 28), MaxWidth = 760 };
        scroll.Content = body;
        panes[index].Build();
        Headed.Square(body);
        // Mudar uma opção não rola nem anima o painel.
        scroll.UpdateLayout();
        scroll.ScrollToVerticalOffset(place);
        if (!keepPlace) Ui.Appear(body, 6, 180);
    }

    void Rebuild() => Select(current, true);

    // ---------- Construtores ----------

    StackPanel card;

    void Section(string title = null)
    {
        card = new StackPanel();
        // Blocos sem nome são separados só por espaço; o primeiro leva o nome da área.
        if (title != null || body.Children.Count == 0) body.Children.Add(Headed.Title(title ?? Panes[current].Name).Row);
        else card.Margin = new Thickness(0, 22, 0, 0);
        body.Children.Add(card);
    }

    void Row(string label, FrameworkElement control)
    {
        var row = new DockPanel { MinHeight = 38 };
        if (control != null)
        {
            DockPanel.SetDock(control, Dock.Right);
            control.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetName(control, label);
            row.Children.Add(control);
        }
        var text = Ui.Text(label);
        text.TextWrapping = TextWrapping.Wrap;
        text.Margin = new Thickness(0, 6, 12, 6);
        row.Children.Add(text);
        if (card.Children.Count > 0)
        {
            var line = new System.Windows.Shapes.Rectangle { Height = 1 };
            line.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Stroke");
            card.Children.Add(line);
        }
        card.Children.Add(row);
    }

    void Note(string text)
    {
        var t = Ui.Text(text, 12, "Label2");
        t.TextWrapping = TextWrapping.Wrap;
        t.Margin = new Thickness(4, -4, 4, 12);
        body.Children.Add(t);
    }

    void Switch(string label, bool value, Action<bool> set)
    {
        var sw = new CheckBox { Style = (Style)Application.Current.FindResource("Switch"), IsChecked = value };
        sw.Click += (_, _) => { set(sw.IsChecked == true); Data.Save(); };
        Row(label, sw);
    }

    void Choice<T>(string label, T value, Action<T> set, params (T Value, string Name)[] options)
    {
        var name = options.FirstOrDefault(o => Equals(o.Value, value)).Name ?? value?.ToString();
        Button button = null;
        button = Ui.PopUp(name, () => Ui.Menu(button, options.Select(o => (object)Ui.Item(o.Name, () =>
        {
            set(o.Value);
            Data.Save();
            Rebuild();
        }, check: Equals(o.Value, value))).ToArray()));
        Row(label, button);
    }

    void Field(string label, string value, Action<string> set)
    {
        var box = new TextBox { Text = value, Width = 300, Style = (Style)Application.Current.FindResource("Field") };
        box.LostKeyboardFocus += (_, _) => { if (box.Text != value) { set(box.Text.Trim()); Data.Save(); } };
        Row(label, box);
    }

    // ---------- Painéis ----------

    void Credit(string name, string about)
    {
        var line = new StackPanel { Margin = new Thickness(0, 5, 0, 5) };
        line.Children.Add(Ui.Text(name, 13, "Label", FontWeights.SemiBold));
        var text = Ui.Text(about, 12, "Label2"); text.TextWrapping = TextWrapping.Wrap;
        line.Children.Add(text);
        card.Children.Add(line);
    }

    void About()
    {
        Section();
        Row("Apresentação do Marevo", Ui.Push("Ver de Novo", () => UI.Welcome.Show(owner)));
        Section("Sobre o Marevo");
        var number = typeof(SettingsView).Assembly.GetName().Version;
        var version = $"{number.Major}.{number.Minor:00}";
        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 18) };
        var picture = Path.Combine(AppContext.BaseDirectory, "Assets", "marevo.png");
        if (File.Exists(picture)) head.Children.Add(new Image { Width = 84, Height = 84, Margin = new Thickness(0, 0, 20, 0), Source = new System.Windows.Media.Imaging.BitmapImage(new Uri(picture)) });
        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        names.Children.Add(Ui.Text("Marevo", 30, "Label", FontWeights.Bold));
        names.Children.Add(Ui.Text($"Versão {version} (64 bits){(Data.Portable ? ", portátil" : "")}", 13, "Label2"));
        var line = Ui.Text("Navegue leve, com menos anúncios e mais privacidade.", 13, "Label");
        line.Margin = new Thickness(0, 6, 0, 0);
        names.Children.Add(line);
        head.Children.Add(names);
        card.Children.Add(head);
        var engine = Engine.Environment.BrowserVersionString;
        var runtime = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription;
        var system = $"Windows {(Environment.OSVersion.Version.Build >= 22000 ? "11" : "10")}, compilação {Environment.OSVersion.Version.Build}";
        Row("Motor de páginas", Ui.Text("Chromium (Microsoft Edge WebView2) " + engine, 12, "Label2"));
        Row("Plataforma", Ui.Text(runtime, 12, "Label2"));
        Row("Sistema", Ui.Text(system, 12, "Label2"));
        Row("Informações da versão", Ui.Push("Copiar", () => Clipboard.SetText($"Marevo {version}\nWebView2 {engine}\n{runtime}\n{system}")));
        Note("O motor de páginas é atualizado pelo próprio Windows, junto com o WebView2.");
        if (!Core.Package.Store)
        {
            Section("Atualização");
            var state = Ui.Text("", 12, "Label2");
            Button act = null;
            // Havendo versão nova, o mesmo botão atualiza de uma vez.
            void Show()
            {
                if (NewVersion.Newer is not { } newer) return;
                state.Text = NewVersion.Ready ? $"Versão {newer} pronta" : $"Versão {newer} disponível";
                act.Content = NewVersion.CanInstall ? "Atualizar agora" : "Baixar";
            }
            act = Ui.Push("Procurar", async () =>
            {
                if (NewVersion.Newer != null && !NewVersion.CanInstall) { owner.NewTab(NewVersion.Page); return; }
                var update = NewVersion.Newer != null;
                act.IsEnabled = false;
                state.Text = update ? "Baixando…" : "Procurando…";
                var reached = NewVersion.Ready || await NewVersion.CheckAsync(update);
                act.IsEnabled = true;
                if (!reached) state.Text = "Não foi possível verificar agora";
                else if (NewVersion.Newer == null) state.Text = "Esta é a versão mais recente";
                else
                {
                    Show();
                    if (update && !owner.RestartToUpdate()) state.Text = "Não foi possível atualizar agora";
                }
            });
            Show();
            Row("Procurar versão nova", new StackPanel { Orientation = Orientation.Horizontal, Children = { state, act } });
            state.Margin = new Thickness(0, 0, 12, 0);
            state.VerticalAlignment = VerticalAlignment.Center;
            Switch("Verificar ao abrir o Marevo", S.CheckUpdates, v => S.CheckUpdates = v);
            Switch("Baixar e instalar sozinho", S.AutoUpdate, v => S.AutoUpdate = v);
            Note("A versão nova vem das publicações no GitHub e só é instalada se estiver assinada pelo projeto. Ao atualizar, o Marevo reinicia; na instalação para todos, o Windows pede permissão.");
        }
        Section("Créditos");
        Credit("Chromium", "Motor das páginas · The Chromium Authors · BSD");
        Credit("Microsoft Edge WebView2", "Liga o motor ao navegador · © Microsoft · licença própria da Microsoft");
        Credit(".NET e WPF", "Base do programa · © .NET Foundation e colaboradores · MIT");
        Credit("EasyList, EasyPrivacy e EasyList Portuguese", "Filtros de anúncios · The EasyList authors · GPL 3 ou CC BY-SA 3.0");
        Credit("uBlock Origin (uAssets)", "Filtros de anúncios e privacidade · Raymond Hill e colaboradores · GPL 3");
        Credit("HaGeZi DNS Blocklists", "Lista de endereços de anúncios · HaGeZi · GPL 3");
        Credit("Open-Meteo", "Previsão do tempo · open-meteo.com · CC BY 4.0");
        Credit("GeoNames", "Busca da cidade, pela Open-Meteo · geonames.org · CC BY 4.0");
        Credit("G-Helper, OmenHwCtl e Lenovo Legion Toolkit", "Referência para sensores de notebooks, pelos autores de cada projeto");
        Note("Os filtros e o tempo são baixados desses serviços; os nomes e marcas pertencem aos seus donos.");
    }

    void Feed()
    {
        Section();
        Switch("Mostrar notícias e tempo na página inicial", S.ShowNews, v => S.ShowNews = v);
        Section("Tempo");
        Field("Sua cidade", S.City, v => S.City = v);
        Note("A cidade que você escrever é enviada à Open-Meteo para buscar o tempo. Deixe vazio para não usar.");
        Section("Portais na página inicial");
        foreach (var (name, url) in News.Portals)
            Switch(name, S.Feeds.Contains(url), on => { S.Feeds.Remove(url); if (on) S.Feeds.Add(url); });
        foreach (var url in S.Feeds.Where(f => News.Portals.All(p => p.Url != f)).ToList())
            Row(url, Ui.Push("Remover", () => { S.Feeds.Remove(url); Data.Save(); Rebuild(); }));
        Section("Outro site");
        var box = new TextBox { Width = 300, Style = (Style)Application.Current.FindResource("Field"), Margin = new Thickness(0, 0, 8, 0) };
        AutomationProperties.SetName(box, "Endereço RSS");
        var add = new StackPanel { Orientation = Orientation.Horizontal, Children = { box, Ui.Push("Adicionar", () =>
        {
            if (!Uri.TryCreate(box.Text.Trim(), UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")) { Alert.Show(owner, "Endereço inválido", "Cole o endereço RSS completo, começando com https://."); return; }
            if (!S.Feeds.Contains(u.AbsoluteUri)) S.Feeds.Add(u.AbsoluteUri);
            Data.Save();
            Rebuild();
        }) } };
        Row("Endereço RSS", add);
    }

    static readonly string[] Palette = { "#3F8FD6", "#3FC1B4", "#66A636", "#C98F1E", "#FF7F6E", "#E0678F", "#9384E0", "#8694A6" };

    void Performance()
    {
        Section("Gráficos do monitor");
        Choice("Tipo de gráfico", S.ChartStyle, v => S.ChartStyle = v, Paint.Styles.Select(o => (o.Key, o.Name)).ToArray());
        card.Children.Add(new Sample { Height = 90, Margin = new Thickness(0, 10, 0, 10) });
        Section("Cores");
        foreach (var m in Hue.Measures)
        {
            var now = S.ChartColors.GetValueOrDefault(m.Key) ?? m.Default;
            var swatches = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var hex in Palette)
            {
                var dot = new System.Windows.Shapes.Ellipse { Width = 18, Height = 18, Fill = new SolidColorBrush(Tone(hex)), StrokeThickness = 2.5 };
                if (hex == now) dot.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Label");
                var b = Ui.Push("", () => Paintwork(() => S.ChartColors[m.Key] = hex));
                b.Content = dot;
                b.Padding = new Thickness(3);
                b.BorderThickness = new Thickness(0);
                b.Background = Brushes.Transparent;
                AutomationProperties.SetName(b, $"{m.Name}: cor {Array.IndexOf(Palette, hex) + 1}");
                swatches.Children.Add(b);
            }
            Row(m.Name, swatches);
        }
        Row("Voltar ao padrão", Ui.Push("Restaurar", () => Paintwork(() => { S.ChartColors.Clear(); S.ChartStyle = "area"; })));
        Section("Onde aparece");
        Switch("Faixa de desempenho na página inicial", S.ShowPerformance, v => S.ShowPerformance = v);
        Switch("Gravar o histórico de uso", S.RecordMonitor, v => Recorder.Enable(v));
    }

    void Paintwork(Action change)
    {
        change();
        Hue.Colorize();
        Data.Save();
        Rebuild();
    }

    /// <summary>Amostra do gráfico como vai aparecer no monitor.</summary>
    sealed class Sample : FrameworkElement
    {
        static readonly double[] wave = Enumerable.Range(0, 60).Select(i => .48 + .26 * Math.Sin(i / 5.0) + .14 * Math.Sin(i / 2.1)).ToArray();
        protected override void OnRender(DrawingContext d) =>
            Paint.Series(d, wave, 4, (ActualWidth - 8) / (wave.Length - 1), ActualHeight, ActualHeight - 4, Hue.Cpu, Paint.Style);
    }

    void General()
    {
        Section();
        Choice("Idioma", S.Language, v => S.Language = v, Loc.Languages.Select(l => (l.Code, l.Name)).Prepend(("auto", "Automático (do Windows)")).ToArray());
        Note("A troca de idioma vale depois de fechar e abrir o Marevo.");
        Section();
        Choice("Ao abrir o Marevo", S.OpenWith, v => S.OpenWith = v, ("session", "Reabrir a última sessão"), ("start", "Uma nova janela"));
        Choice("Novas abas abrem com", S.NewTab, v => S.NewTab = v, ("start", "Página Inicial"), ("home", "Sua homepage"), ("blank", "Página em branco"));
        Field("Homepage", S.HomePage, v => S.HomePage = v);
        Section();
        Choice("Remover itens do histórico", S.HistoryDays, v => S.HistoryDays = v,
            (1, "Após um dia"), (7, "Após uma semana"), (31, "Após um mês"), (365, "Após um ano"), (36500, "Manualmente"));
        var folder = string.IsNullOrEmpty(S.DownloadFolder) ? "Downloads" : Path.GetFileName(S.DownloadFolder);
        Row("Local dos downloads", Ui.Push(folder + "…", () =>
        {
            var d = new OpenFolderDialog();
            if (d.ShowDialog(owner) != true) return;
            S.DownloadFolder = d.FolderName;
            Data.Save();
            Rebuild();
        }));
        Section("Favoritos");
        Row("Importar favoritos de um arquivo HTML", Ui.Push("Importar…", ImportBookmarks));
        Row("Exportar favoritos", Ui.Push("Exportar…", ExportBookmarks));
        Section("Ajustes, sites, favoritos, lista de leitura e grupos");
        Row("Importar de um backup", Ui.Push("Importar…", () =>
        {
            var d = new OpenFileDialog { Filter = Marevo.Core.Loc.T("Backup do Marevo|*.json") };
            if (d.ShowDialog(owner) != true) return;
            try
            {
                Transfer.ImportSettings(owner.ProfileName, d.FileName);
                Theme.Apply();
                Rebuild();
            }
            catch (Exception ex) { Alert.Show(owner, "Não foi possível importar", ex.Message); }
        }));
        Row("Exportar um backup", Ui.Push("Exportar…", () =>
        {
            var d = new SaveFileDialog { Filter = Marevo.Core.Loc.T("Backup do Marevo|*.json"), FileName = "marevo-backup.json" };
            if (d.ShowDialog(owner) == true) Transfer.ExportSettings(owner.ProfileName, d.FileName);
        }));
        Note("Senhas não entram no backup; use o painel Senhas.");
    }

    void Tabs()
    {
        Section();
        Choice("Layout das abas", S.TabLayout, v => S.TabLayout = v, ("separate", "Separado"), ("compact", "Compacto"));
        Switch("Abrir links de novas janelas em abas", S.LinksInTabs, v => S.LinksInTabs = v);
        Choice("Suspender abas inativas", S.SleepMinutes, v => S.SleepMinutes = v,
            (5, "Após 5 minutos"), (10, "Após 10 minutos"), (30, "Após 30 minutos"), (0, "Nunca"));
        Note("Abas suspensas liberam memória e voltam ao ponto em que estavam quando você as seleciona.\n\nAtalhos: Ctrl+T nova aba, Ctrl+W fechar, Ctrl+Shift+T reabrir, Ctrl+Tab alternar, Ctrl+1 a Ctrl+9 ir para a aba.");
    }

    void AutoFill()
    {
        Section();
        Switch("Preencher formulários com dados já digitados", S.AutofillForms, v => S.AutofillForms = v);
        Note("Os dados ficam somente neste computador. Nenhuma conta é necessária.");
    }

    void Passwords()
    {
        var profile = owner.ProfileName;
        Section();
        Switch("Oferecer para salvar e preencher senhas", S.SavePasswords, v => S.SavePasswords = v);
        Row("Importar senhas de um arquivo CSV", Ui.Push("Importar…", () =>
        {
            var d = new OpenFileDialog { Filter = "CSV|*.csv" };
            if (d.ShowDialog(owner) != true) return;
            try
            {
                var n = Transfer.ImportPasswords(profile, d.FileName);
                Alert.Show(owner, Ui.Count(n, "senha importada", "senhas importadas"), "Apague o arquivo CSV: ele contém as senhas em texto aberto.");
                Rebuild();
            }
            catch (Exception ex) { Alert.Show(owner, "Não foi possível importar", ex.Message); }
        }));
        Row("Exportar senhas para CSV", Ui.Push("Exportar…", async () =>
        {
            if (!await Hello.VerifyAsync(owner, "Exportar todas as senhas salvas")) return;
            if (!Alert.Show(owner, "Exportar todas as senhas?", "O arquivo CSV guarda as senhas em texto aberto. Qualquer pessoa ou programa com acesso a ele poderá lê-las.", "Exportar", "Cancelar", true)) return;
            var d = new SaveFileDialog { Filter = "CSV|*.csv", FileName = "senhas.csv" };
            if (d.ShowDialog(owner) == true) Transfer.ExportPasswords(profile, d.FileName);
        }));

        // Ligar ou desligar a proteção também exige identificação.
        var protect = new CheckBox { Style = (Style)Application.Current.FindResource("Switch"), IsChecked = S.HelloAutofill };
        protect.Click += async (_, _) =>
        {
            if (await Hello.VerifyAsync(owner, "Alterar a proteção das senhas")) { S.HelloAutofill = protect.IsChecked == true; Data.Save(); }
            else protect.IsChecked = S.HelloAutofill;
        };
        Row("Exigir Windows Hello para preencher senhas", protect);

        var list = Vault.List(profile);
        if (!passwordsUnlocked)
        {
            Section("Senhas salvas");
            Row(Ui.Count(list.Count, "senha protegida", "senhas protegidas"), Ui.Push("Desbloquear…", async () =>
            {
                if (!await Hello.VerifyAsync(owner, "Ver as senhas salvas", reuse: true)) return;
                passwordsUnlocked = true;
                Rebuild();
            }));
            Note("Para ver, copiar ou apagar senhas, confirme que é você com o Windows Hello (rosto, digital ou PIN). Sem o Windows Hello configurado no Windows, não há confirmação.");
            return;
        }
        Section($"Senhas salvas ({list.Count})");
        if (list.Count == 0) Row("Nenhuma senha salva", null);
        foreach (var entry in list.OrderBy(e => e.Origin).ToList())
        {
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            Button show = null;
            show = Ui.Push("Mostrar", () => show.Content = show.Content as string == "Mostrar" ? Vault.Reveal(entry) : "Mostrar");
            show.MaxWidth = 180;
            var copy = Ui.Push("Copiar", () => { try { Clipboard.SetText(Vault.Reveal(entry)); } catch (Exception ex) { Data.Log(ex); } });
            var remove = Ui.Push("Apagar", () =>
            {
                if (!Alert.Show(owner, "Apagar esta senha?", $"{entry.User} em {Engine.Host(entry.Origin)}. Não é possível desfazer.", "Apagar", "Cancelar", true)) return;
                Vault.Remove(profile, entry);
                Rebuild();
            });
            copy.Margin = remove.Margin = new Thickness(6, 0, 0, 0);
            buttons.Children.Add(show);
            buttons.Children.Add(copy);
            buttons.Children.Add(remove);
            Row($"{Engine.Host(entry.Origin)}\n{entry.User}", buttons);
        }
        Note("As senhas ficam somente neste computador, cifradas com a sua conta do Windows.");
    }

    void Search()
    {
        Section();
        Choice("Ferramenta de busca", S.SearchEngine, v => S.SearchEngine = v, Engine.SearchEngines.Keys.Append(Engine.Custom).Select(k => (k, k)).ToArray());
        Field("Busca personalizada", S.CustomSearch, v => S.CustomSearch = v);
        Note("Para usar outra ferramenta, escolha “Personalizado” e cole o endereço da busca dela, com %s no lugar do que se procura. Exemplo: https://br.search.yahoo.com/search?p=%s");
        Switch("Incluir sugestões da ferramenta de busca", S.SearchSuggestions, v => S.SearchSuggestions = v);
        Note("Com as sugestões ativadas, o texto digitado no campo de endereço é enviado à ferramenta de busca. Janelas privadas nunca enviam.");
    }

    void Security()
    {
        Section();
        Switch("Avisar ao visitar um site fraudulento", S.FraudWarning, v => S.FraudWarning = v);
        Switch("Ativar JavaScript", S.JavaScript, v => S.JavaScript = v);
        Switch("Bloquear janelas pop-up", S.BlockPopups, v => S.BlockPopups = v);
        Note("O aviso de sites fraudulentos usa o Microsoft SmartScreen, que verifica os endereços visitados.");
    }

    void Privacy()
    {
        Section("Modo Privacidade");
        Switch("Esconder o Marevo de prints e gravações de tela", S.PrivacyMode, v => Shield.Set(v));
        Note("Print Screen, gravadores e chamadas de vídeo com a tela compartilhada não mostram as janelas do navegador. Um selo no topo lembra que está ativado. Listas que a própria página abre fora da janela podem aparecer, e nada impede uma foto da tela.");

        Section("Rastreamento");
        Switch("Enviar o sinal “não me rastreie”", S.DoNotTrack, v => { S.DoNotTrack = v; Data.Save(); });
        Note("Pede aos sites que não rastreiem nem vendam seus dados (DNT e Global Privacy Control). Vale em todas as abas e janelas. O site pode ignorar o pedido.");
        Switch("Bloquear cookies de terceiros *", S.BlockThirdPartyCookies, v => S.BlockThirdPartyCookies = v);
        Switch("Bloqueio estrito de rastreadores", S.StrictTracking, v => { S.StrictTracking = v; Data.Save(); });
        Switch("Dificultar a identificação do computador (impressão digital)", S.ResistFingerprinting, v => { S.ResistFingerprinting = v; Data.Save(); });
        Note("A aba privada usa os logins que você já tem e não grava histórico, senhas nem cookies novos.");
        Note("Cookies bloqueados e bloqueio estrito podem impedir logins e vídeos incorporados em alguns sites. A impressão digital fica mais difícil de ler, mas não impossível.");

        Section("Conexão");
        Choice("DNS criptografado *", S.Dns, v => S.Dns = v, Core.Privacy.Resolvers.Select(r => (r.Key, r.Name)).ToArray());
        Switch("Abrir sites somente com HTTPS", S.HttpsOnly, v => S.HttpsOnly = v);
        Switch("Não revelar o endereço de rede pelo WebRTC *", S.HideWebRtcAddress, v => S.HideWebRtcAddress = v);
        Note("* Vale depois de fechar e abrir o Marevo. Com DNS criptografado, o provedor de internet deixa de ver as consultas de nomes, que passam a ir para a empresa escolhida. Em redes que exigem página de login, volte para o DNS do sistema. O ajuste do WebRTC pode piorar chamadas de vídeo.");

        Section("Bloqueador de conteúdo");
        Switch("Bloquear anúncios e rastreadores", S.BlockAds, v => S.BlockAds = v);
        Switch("Bloquear anúncios do YouTube", S.BlockYouTubeAds, v => S.BlockYouTubeAds = v);
        Switch("Impedir rastreamento entre sites", S.PreventTracking, v => S.PreventTracking = v);
        var updated = AdBlocker.Updated is { } d ? d.ToString("g") : "ainda não baixadas";
        Button update = null;
        update = Ui.Push("Atualizar Agora", async () =>
        {
            update.IsEnabled = false;
            update.Content = "Atualizando…";
            var ok = await AdBlocker.UpdateAsync();
            if (!ok) Alert.Show(owner, "Listas não atualizadas", "Não foi possível baixar todas as listas. Verifique a conexão e tente novamente.");
            Rebuild();
        });
        Row($"{AdBlocker.RuleCount:N0} regras · listas de {updated}", update);
        Row("Meus filtros (sintaxe do EasyList)", Ui.Push("Editar…", () =>
        {
            Directory.CreateDirectory(AdBlocker.Folder);
            var file = Path.Combine(AdBlocker.Folder, "meus-filtros.txt");
            if (!File.Exists(file)) File.WriteAllText(file, "! Uma regra por linha. Depois clique em Atualizar Agora.\n");
            Process.Start("notepad.exe", $"\"{file}\"");
        }));

        Section("Relatório de Privacidade");
        Row($"{Data.Db.Trackers.Values.Sum():N0} bloqueios em {Data.Db.Trackers.Count:N0} domínios", Ui.Push("Zerar", () =>
        {
            Data.Db.Trackers.Clear();
            Data.Save();
            Rebuild();
        }));
        foreach (var (domain, count) in Data.Db.Trackers.OrderByDescending(p => p.Value).Take(8))
            Row(domain, Ui.Text(count.ToString("N0"), 12, "Label2"));

        Section("Dados dos sites");
        Row("Cookies, cache e armazenamento deste perfil", Ui.Push("Remover…", () =>
        {
            if (!Alert.Show(owner, "Remover os dados de todos os sites?", "Cookies e armazenamento serão apagados, e você sairá das suas contas. Não é possível desfazer.", "Remover", "Cancelar", true)) return;
            _ = tab?.Core?.Profile.ClearBrowsingDataAsync(Microsoft.Web.WebView2.Core.CoreWebView2BrowsingDataKinds.AllSite |
                Microsoft.Web.WebView2.Core.CoreWebView2BrowsingDataKinds.DiskCache);
        }));
    }

    void Sites()
    {
        if (Data.Db.Sites.Count == 0) Note("Nenhum site tem ajustes próprios. Use o ícone de escudo no campo de endereço para criá-los.");
        foreach (var (host, site) in Data.Db.Sites.OrderBy(p => p.Key).ToList())
        {
            Section(host);
            Switch("Desativar o bloqueador", site.DisableBlockers, v => site.DisableBlockers = v);
            Switch("Permitir pop-ups", site.AllowPopups, v => site.AllowPopups = v);
            Switch("Leitor automático", site.AutoReader, v => site.AutoReader = v);
            foreach (var (permission, allowed) in site.Permissions.ToList())
                Switch(permission switch
                {
                    "Camera" => "Câmera", "Microphone" => "Microfone", "Geolocation" => "Localização",
                    "Notifications" => "Notificações", "ClipboardRead" => "Área de transferência", _ => permission,
                }, allowed, v => site.Permissions[permission] = v);
            Row(site.Zoom > 0 ? $"Zoom: {site.Zoom:P0}" : "Zoom padrão", Ui.Push("Remover Ajustes", () =>
            {
                Data.Db.Sites.Remove(host);
                Data.Save();
                Rebuild();
            }));
        }
    }

    void Profiles()
    {
        Section();
        foreach (var name in S.Profiles.ToList())
        {
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            buttons.Children.Add(Ui.Push("Abrir", () => owner.SwitchProfile(name)));
            if (S.Profiles.Count > 1 && name != owner.ProfileName)
            {
                var remove = Ui.Push("Apagar", () =>
                {
                    if (!Alert.Show(owner, $"Apagar o perfil “{name}”?", "Os favoritos, o histórico e as senhas dele também serão apagados. Não é possível desfazer.", "Apagar", "Cancelar", true)) return;
                    S.Profiles.Remove(name);
                    Vault.Clear(name);
                    Data.Db.Profiles.Remove(name);
                    if (S.CurrentProfile == name) S.CurrentProfile = owner.ProfileName;
                    Data.Save();
                    Rebuild();
                });
                remove.Margin = new Thickness(6, 0, 0, 0);
                buttons.Children.Add(remove);
            }
            Row(name, buttons);
        }
        var box = new TextBox { Width = 200, Style = (Style)Application.Current.FindResource("Field"), Margin = new Thickness(0, 0, 8, 0) };
        var add = new StackPanel { Orientation = Orientation.Horizontal };
        add.Children.Add(box);
        add.Children.Add(Ui.Push("Criar", () =>
        {
            var n = box.Text.Trim();
            if (n.Length is 0 or > 20 || S.Profiles.Contains(n, StringComparer.OrdinalIgnoreCase)) return;
            S.Profiles.Add(n);
            Data.Save();
            Rebuild();
        }));
        Row("Novo perfil", add);
        Note("Cada perfil tem cookies, senhas, histórico, favoritos e grupos separados.");
    }

    async void Extensions()
    {
        var host = body;
        Section("Chrome Web Store");
        var link = new TextBox { Width = 260, Style = (Style)Application.Current.FindResource("Field"), Margin = new Thickness(0, 0, 8, 0) };
        var add = new StackPanel { Orientation = Orientation.Horizontal };
        add.Children.Add(link);
        add.Children.Add(Ui.Push("Instalar", async () => { await owner.InstallExtensionAsync(link.Text); if (body == host) Rebuild(); }));
        Row("Link ou ID", add);
        Row("Procurar extensões", Ui.Push("Abrir a Loja", () => { owner.NewTab("https://chromewebstore.google.com/"); }));
        Section("Instaladas");
        var target = card;
        Note("Extensões podem ler as páginas visitadas: instale apenas as de confiança. Algumas funções do Chrome não existem neste motor, e extensões antigas (Manifest V2) não carregam.");
        var profile = tab?.Core?.Profile;
        if (profile == null) return;
        try
        {
            var list = await profile.GetBrowserExtensionsAsync();
            if (body != host) return; // o painel mudou enquanto carregava
            card = target;
            foreach (var x in list)
            {
                var controls = new StackPanel { Orientation = Orientation.Horizontal };
                var sw = new CheckBox { Style = (Style)Application.Current.FindResource("Switch"), IsChecked = x.IsEnabled, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
                AutomationProperties.SetName(sw, "Ativar " + x.Name);
                sw.Click += async (_, _) => await x.EnableAsync(sw.IsChecked == true);
                controls.Children.Add(sw);
                controls.Children.Add(Ui.Push("Remover", async () => { await x.RemoveAsync(); await owner.RefreshExtensionsAsync(); Rebuild(); }));
                Row(x.Name, controls);
            }
            Row("Carregar de uma pasta descompactada", Ui.Push("Carregar Pasta…", async () =>
            {
                var d = new OpenFolderDialog();
                if (d.ShowDialog(owner) != true) return;
                try { await profile.AddBrowserExtensionAsync(d.FolderName); Rebuild(); }
                catch (Exception ex) { Alert.Show(owner, "Não foi possível carregar a extensão", ex.Message); }
            }));
        }
        catch (Exception ex) { Data.Log(ex); }
    }

    void Appearance()
    {
        Section();
        void Look() => Theme.Apply();
        Choice("Aparência", S.Appearance, v => { S.Appearance = v; Look(); }, ("auto", "Automática"), ("light", "Clara"), ("dark", "Escura"));
        Choice("Cor de destaque", S.Accent, v => { S.Accent = v; Look(); },
            ("#00868B", "Turquesa"), ("#6667AB", "Peri"), ("#D9503F", "Coral"), ("#A87400", "Mimosa"), ("#BE3455", "Magenta"), ("#1F6FB2", "Azul"), ("#5E8F2E", "Verde"), ("#5F6F78", "Grafite"));
        Switch("Transparência (vidro)", S.Transparency, v => { S.Transparency = v; Look(); });
        Choice("Botões da janela", S.WindowButtons, v => S.WindowButtons = v, ("right", "À direita"), ("left", "À esquerda"));
        Switch("Mostrar barra de favoritos", S.ShowFavoritesBar, v => S.ShowFavoritesBar = v);

        Section("Página Inicial");
        Switch("Favoritos", S.ShowFavorites, v => S.ShowFavorites = v);
        Switch("Visitados com frequência", S.ShowFrequent, v => S.ShowFrequent = v);
        Switch("Relatório de privacidade", S.ShowPrivacyReport, v => S.ShowPrivacyReport = v);
        Switch("Resumo do computador", S.ShowPerformance, v => S.ShowPerformance = v);
        Switch("Lista de leitura", S.ShowReadingList, v => S.ShowReadingList = v);
        Choice("Imagem de fundo", S.Background, v => { S.Background = v; },
            ("aurora", "Aurora"), ("sunset", "Pôr do sol"), ("ocean", "Oceano"), ("forest", "Floresta"), ("plain", "Nenhuma"), ("image", "Sua foto"));
        Row("Escolher foto", Ui.Push("Escolher…", () =>
        {
            var d = new OpenFileDialog { Filter = Marevo.Core.Loc.T("Imagens|*.jpg;*.jpeg;*.png;*.webp;*.bmp") };
            if (d.ShowDialog(owner) != true) return;
            // Copia para uma pasta própria: só ela fica acessível à página inicial.
            var folder = Path.Combine(Data.Folder, "background");
            Directory.CreateDirectory(folder);
            var copy = Path.Combine(folder, "background" + Path.GetExtension(d.FileName).ToLowerInvariant());
            File.Copy(d.FileName, copy, true);
            S.BackgroundImage = copy;
            S.Background = "image";
            Data.Save();
            Rebuild();
        }));
        Note("Uma foto nova aparece nas abas abertas depois de escolhida.");
    }

    void Advanced()
    {
        Section();
        Switch("Mostrar o endereço completo do site", S.FullAddress, v => S.FullAddress = v);
        Choice("Zoom padrão das páginas", S.DefaultZoom, v => S.DefaultZoom = v,
            (0.85, "85%"), (1.0, "100%"), (1.15, "115%"), (1.25, "125%"), (1.5, "150%"));
        Switch("Mostrar recursos para desenvolvedores", S.DevTools, v => S.DevTools = v);
        if (!Data.Portable) Row("Definir como navegador padrão", Ui.Push("Apps Padrão do Windows…",
            () => Process.Start(new ProcessStartInfo("ms-settings:defaultapps") { UseShellExecute = true })));
        Section();
        Row("Pasta de dados", Ui.Push("Abrir", () => Process.Start("explorer.exe", $"\"{Data.Folder}\"")));
    }

    void ImportBookmarks() => ImportBookmarks(owner, owner.Profile.Favorites);

    public static void ImportBookmarks(Window over, List<Page> list)
    {
        var d = new OpenFileDialog { Filter = Marevo.Core.Loc.T("Favoritos em HTML|*.html;*.htm") };
        if (d.ShowDialog(over) != true) return;
        var added = 0;
        foreach (Match m in Regex.Matches(File.ReadAllText(d.FileName), "<a\\s[^>]*href=\"(https?://[^\"]+)\"[^>]*>(.*?)</a>", RegexOptions.IgnoreCase))
        {
            var url = WebUtility.HtmlDecode(m.Groups[1].Value);
            if (list.Any(f => f.Url == url)) continue;
            list.Add(new Page(url, WebUtility.HtmlDecode(m.Groups[2].Value), DateTime.Now));
            added++;
        }
        Data.Save();
        Alert.Show(over, Ui.Count(added, "favorito importado", "favoritos importados"), "Eles já aparecem na barra lateral e na página inicial.");
    }

    void ExportBookmarks()
    {
        var d = new SaveFileDialog { Filter = "HTML|*.html", FileName = "favoritos.html" };
        if (d.ShowDialog(owner) != true) return;
        var lines = owner.Profile.Favorites.Select(f => $"<DT><A HREF=\"{WebUtility.HtmlEncode(f.Url)}\">{WebUtility.HtmlEncode(f.Title)}</A>");
        File.WriteAllText(d.FileName, "<!DOCTYPE NETSCAPE-Bookmark-file-1>\n<meta charset=\"utf-8\">\n<DL><p>\n" + string.Join("\n", lines) + "\n</DL>\n");
    }
}
