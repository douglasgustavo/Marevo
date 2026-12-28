using System.Windows.Media;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Marevo.Core;
using Marevo.UI;

namespace Marevo;

public partial class BrowserTab
{
    BrowserWindow window;
    public WebView2 View { get; private set; }
    public string Url { get; private set; }
    public string Title { get; private set; }
    public BitmapImage Icon { get; private set; }
    public BitmapImage Thumbnail { get; private set; }
    public bool Pinned, Loading, Sleeping, CanRead;
    /// <summary>
    /// Aba privada: fora de prints e gravações, usa os logins que já existem e não grava nada (histórico, senhas,
    /// cookies novos, sessão). Para isso ela roda num perfil que só existe na memória, com uma cópia dos cookies.
    /// </summary>
    public bool Shielded;
    bool NoRecord => window.IsPrivate || Shielded;
    public int Blocked;
    public double Progress;
    public DateTime LastActive = DateTime.Now;
    Task<bool> ready;
    string youtubeId;

    public CoreWebView2 Core => View?.CoreWebView2;
    public bool IsStart => Url == Engine.StartUrl;
    public bool IsNative => Url is Engine.MonitorUrl or Engine.SettingsUrl or Engine.DownloadsUrl;
    public bool IsMonitor => Url == Engine.MonitorUrl;
    /// <summary>Telas do próprio navegador: sem endereço, proteções ou recarregar.</summary>
    public bool IsInternal => IsStart || IsNative;
    public FrameworkElement Native { get; private set; }
    /// <summary>O que ocupa a janela quando a aba está à frente: a página ou a tela nativa.</summary>
    public FrameworkElement Face => (FrameworkElement)View ?? Native;
    public string Glyph => Url switch { Engine.MonitorUrl => Ui.Activity, Engine.SettingsUrl => Ui.Gear, Engine.DownloadsUrl => Ui.Download, _ => Ui.Globe };
    public string Host => IsInternal ? "" : Engine.Host(Url);

    public BrowserTab(BrowserWindow window, string url, string title = null)
    {
        this.window = window;
        Url = url;
        Title = url switch { Engine.MonitorUrl => "Monitor de Atividade", Engine.SettingsUrl => "Ajustes", Engine.DownloadsUrl => "Downloads", Engine.StartUrl => title ?? "Página Inicial", _ => title ?? url };
    }

    /// <summary>Cria o processo da página só quando a aba é usada pela primeira vez.</summary>
    public Task<bool> EnsureAsync(bool navigate = true) => ready ??= CreateAsync(navigate);

    async Task<bool> CreateAsync(bool navigate)
    {
        if (IsNative)
        {
            Native = Url switch { Engine.SettingsUrl => new SettingsView(window), Engine.DownloadsUrl => new DownloadsView(), _ => new MonitorView(window) };
            Native.Visibility = Visibility.Hidden;
            window.Views.Children.Add(Native);
            return true;
        }
        var view = View = new WebView2 { Visibility = Visibility.Hidden };
        var borrow = Shielded && !window.IsPrivate;
        Paint(Url);
        window.Views.Children.Add(Face);
        try
        {
            var options = Engine.Environment.CreateCoreWebView2ControllerOptions();
            // Nome à parte: a janela privada não pode receber os logins emprestados à aba privada.
            options.ProfileName = borrow ? window.ProfileId + "-aba" : window.ProfileId;
            options.IsInPrivateModeEnabled = NoRecord;
            await view.EnsureCoreWebView2Async(Engine.Environment, options);
            if (borrow && View == view) await BorrowCookiesAsync();
        }
        catch (Exception ex)
        {
            Data.Log(ex);
            if (View != view) return false;
            window.Views.Children.Remove(view);
            View = null;
            ready = null;
            return false;
        }
        if (View != view) return false; // fechada ou recriada durante a criação

        var core = Core;
        core.SetVirtualHostNameToFolderMapping("xbrowser.start", Engine.AssetsFolder, CoreWebView2HostResourceAccessKind.DenyCors);
        var image = Data.Settings.BackgroundImage;
        if (File.Exists(image))
            core.SetVirtualHostNameToFolderMapping("xbrowser.media", Path.GetDirectoryName(image), CoreWebView2HostResourceAccessKind.Allow);

        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
        core.WebResourceRequested += OnRequest;
        core.NavigationStarting += OnNavigationStarting;
        core.SourceChanged += (_, _) => { Url = Shown(core.Source); Paint(Url); window.Refresh(this); };
        core.HistoryChanged += (_, _) => window.Refresh(this);
        core.DocumentTitleChanged += (_, _) =>
        {
            Title = string.IsNullOrWhiteSpace(core.DocumentTitle) ? Url : core.DocumentTitle;
            window.Refresh(this);
        };
        core.ContentLoading += (_, _) => { Progress = .65; paper = false; window.Refresh(this); };
        core.DOMContentLoaded += (_, _) => { Progress = .85; Cosmetics(); FillPassword(); _ = PaperAsync(); window.Refresh(this); };
        core.NavigationCompleted += OnNavigationCompleted;
        core.FaviconChanged += async (_, _) => await LoadIconAsync();
        core.NewWindowRequested += OnNewWindow;
        core.DownloadStarting += (s, e) => window.OnDownload(s, e);
        core.PermissionRequested += OnPermission;
        core.WebMessageReceived += OnMessage;
        core.IsDocumentPlayingAudioChanged += (_, _) => window.Refresh(this);
        core.IsMutedChanged += (_, _) => window.Refresh(this);
        core.WindowCloseRequested += (_, _) => window.CloseTab(this);
        core.ContainsFullScreenElementChanged += (_, _) => window.SetFullScreen(core.ContainsFullScreenElement);
        core.ProcessFailed += OnProcessFailed;
        core.ServerCertificateErrorDetected += OnCertificateError;

        if (!window.IsPrivate) await core.AddScriptToExecuteOnDocumentCreatedAsync(Engine.PasswordScript);
        await ApplySettingsAsync();
        _ = window.RefreshExtensionsAsync();
        if (navigate) core.Navigate(Url);
        return true;
    }

    /// <summary>Copia os cookies do perfil para a aba privada. Só na ida: nada volta.</summary>
    async Task BorrowCookiesAsync()
    {
        var all = Application.Current.Windows.OfType<BrowserWindow>().Where(w => !w.IsPrivate && w.ProfileName == window.ProfileName)
            .SelectMany(w => w.AllTabs).Where(t => t != this && t.Core != null).ToList();
        if (all.Any(t => t.Shielded)) return; // a memória privada já está aberta, com o que aconteceu nela
        var source = all.FirstOrDefault()?.Core;
        WebView2 helper = null;
        try
        {
            if (source == null)
            {
                helper = new WebView2 { Visibility = Visibility.Hidden };
                window.Views.Children.Add(helper);
                var options = Engine.Environment.CreateCoreWebView2ControllerOptions();
                options.ProfileName = window.ProfileId;
                await helper.EnsureCoreWebView2Async(Engine.Environment, options);
                source = helper.CoreWebView2;
            }
            var cookies = await source.CookieManager.GetCookiesAsync(null);
            if (Core == null) return;
            var target = Core.CookieManager;
            foreach (var c in cookies)
            {
                var copy = target.CreateCookie(c.Name, c.Value, c.Domain, c.Path);
                if (!c.IsSession) copy.Expires = c.Expires;
                copy.IsHttpOnly = c.IsHttpOnly;
                copy.IsSecure = c.IsSecure;
                copy.SameSite = c.SameSite;
                target.AddOrUpdateCookie(copy);
            }
        }
        catch (Exception ex) { Data.Log(ex); }
        finally
        {
            if (helper != null) { window.Views.Children.Remove(helper); helper.Dispose(); }
        }
    }

    /// <summary>Troca o perfil da aba (comum ou privada): o motor só deixa escolher na criação.</summary>
    public void Recreate()
    {
        if (View == null) return;
        Dispose();
        (ready, youtubeId, signalId, fingerprintId, Sleeping, Loading, slim, Blocked) = (null, null, null, null, false, false, false, 0);
    }

    string signalId, fingerprintId;
    /// <summary>Liga ou desliga um script que roda antes de cada página.</summary>
    async Task<string> Keep(string id, bool wanted, string script)
    {
        if (wanted) return id ?? await Core.AddScriptToExecuteOnDocumentCreatedAsync(script);
        if (id != null) Core.RemoveScriptToExecuteOnDocumentCreated(id);
        return null;
    }

    public async Task ApplySettingsAsync()
    {
        if (Core == null) return;
        var s = Data.Settings;
        var cs = Core.Settings;
        cs.IsScriptEnabled = s.JavaScript;
        cs.IsGeneralAutofillEnabled = s.AutofillForms && !NoRecord;
        cs.IsPasswordAutosaveEnabled = false; // usa o cofre próprio, que permite importar e exportar
        cs.AreDevToolsEnabled = s.DevTools;
        cs.IsReputationCheckingRequired = s.FraudWarning;
        cs.IsStatusBarEnabled = true;
        cs.IsBuiltInErrorPageEnabled = false;
        Core.Profile.PreferredTrackingPreventionLevel = s.PreventTracking
            ? (s.StrictTracking ? CoreWebView2TrackingPreventionLevel.Strict : CoreWebView2TrackingPreventionLevel.Balanced)
            : CoreWebView2TrackingPreventionLevel.None;
        signalId = await Keep(signalId, s.DoNotTrack, Privacy.SignalScript);
        fingerprintId = await Keep(fingerprintId, s.ResistFingerprinting, Privacy.FingerprintScript);
        Core.Profile.PreferredColorScheme = s.Appearance switch
        {
            "light" => CoreWebView2PreferredColorScheme.Light,
            "dark" => CoreWebView2PreferredColorScheme.Dark,
            _ => CoreWebView2PreferredColorScheme.Auto,
        };
        if (!string.IsNullOrEmpty(s.DownloadFolder) && Directory.Exists(s.DownloadFolder))
            Core.Profile.DefaultDownloadFolderPath = s.DownloadFolder;

        if (s.BlockYouTubeAds && youtubeId == null)
        {
            youtubeId = "";
            var excluded = Data.Db.Sites.Where(p => p.Value.DisableBlockers).Select(p => p.Key);
            var guard = $"if({JsonSerializer.Serialize(excluded)}.includes(location.hostname))return;";
            youtubeId = await Core.AddScriptToExecuteOnDocumentCreatedAsync(
                Engine.YouTubeScript.Replace("const host = location.hostname;", "const host = location.hostname;" + guard));
        }
        else if (!s.BlockYouTubeAds && !string.IsNullOrEmpty(youtubeId))
        {
            Core.RemoveScriptToExecuteOnDocumentCreated(youtubeId);
            youtubeId = null;
        }
        if (IsStart) SendStartData();
    }

    /// <summary>Reinstala o script do YouTube (usado quando as exceções por site mudam).</summary>
    public async Task ReapplyBlockersAsync()
    {
        if (Core == null) return;
        if (!string.IsNullOrEmpty(youtubeId)) Core.RemoveScriptToExecuteOnDocumentCreated(youtubeId);
        youtubeId = null;
        await ApplySettingsAsync();
    }

    bool Protected => Data.Settings.BlockAds && !Data.Site(Host).DisableBlockers;

    void OnRequest(object sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        if (Data.Settings.DoNotTrack && e.Request.Uri.StartsWith("http"))
        {
            e.Request.Headers.SetHeader("DNT", "1");
            e.Request.Headers.SetHeader("Sec-GPC", "1");
        }
        if (!Protected) return;
        var context = e.ResourceContext;
        var url = e.Request.Uri;
        // A página principal nunca é bloqueada.
        if (context == CoreWebView2WebResourceContext.Document && url == pendingDocument) return;
        var kind = context switch
        {
            CoreWebView2WebResourceContext.Document => AdBlocker.Kind.Frame,
            CoreWebView2WebResourceContext.Script => AdBlocker.Kind.Script,
            CoreWebView2WebResourceContext.Image => AdBlocker.Kind.Image,
            CoreWebView2WebResourceContext.Stylesheet => AdBlocker.Kind.Style,
            CoreWebView2WebResourceContext.XmlHttpRequest or CoreWebView2WebResourceContext.Fetch => AdBlocker.Kind.Xhr,
            CoreWebView2WebResourceContext.Websocket => AdBlocker.Kind.Socket,
            CoreWebView2WebResourceContext.Media => AdBlocker.Kind.Media,
            CoreWebView2WebResourceContext.Font => AdBlocker.Kind.Font,
            CoreWebView2WebResourceContext.Ping => AdBlocker.Kind.Ping,
            _ => AdBlocker.Kind.Other,
        };
        var host = Host;
        if (!AdBlocker.ShouldBlock(url, host, kind)) return;
        // Uma resposta comum (403) contaria como sucesso para a página. O Chromium recusa redirecionar para
        // "data:", então o pedido falha como em qualquer bloqueador. Quadros recebem uma página vazia.
        e.Response = kind == AdBlocker.Kind.Frame
            ? Engine.Environment.CreateWebResourceResponse(null, 403, "Blocked", "Content-Type: text/html")
            : Engine.Environment.CreateWebResourceResponse(null, 307, "Blocked", "Location: data:,");
        Blocked++;
        var blocked = Engine.Host(url);
        if (!NoRecord)
        {
            Data.Db.Trackers[blocked] = Data.Db.Trackers.GetValueOrDefault(blocked) + 1;
            Data.SaveLater();
        }
        window.RefreshShield(this);
    }

    string pendingDocument;
    bool slim;

    /// <summary>Pede ao motor que use menos memória enquanto ninguém olha para a página.</summary>
    public void Slim(bool on)
    {
        if (slim == on || Core == null || Sleeping) return;
        try { Core.MemoryUsageTargetLevel = on ? CoreWebView2MemoryUsageTargetLevel.Low : CoreWebView2MemoryUsageTargetLevel.Normal; slim = on; }
        catch (Exception ex) { Data.Log(ex); }
    }

    /// <summary>A página inicial é transparente, para o vidro da janela continuar nela; as páginas da internet têm fundo próprio.</summary>
    public void Paint(string url)
    {
        if (View == null) return;
        View.DefaultBackgroundColor = Theme.Glass && url == Engine.StartUrl ? System.Drawing.Color.Transparent
            : Theme.Dark && !paper ? System.Drawing.Color.FromArgb(18, 26, 32) : System.Drawing.Color.White;
    }

    bool paper; // a página carregada é do tipo clássico: sem cor própria, espera papel branco (texto preto)

    /// <summary>
    /// O fundo escuro serve só para não piscar branco enquanto carrega. Carregada a página, quem não se declarou
    /// escura recebe fundo branco; senão uma página sem cor de fundo ficaria com texto preto sobre o escuro.
    /// </summary>
    async Task PaperAsync()
    {
        if (IsInternal || Core == null) return;
        try
        {
            var dark = await Core.ExecuteScriptAsync("getComputedStyle(document.documentElement).colorScheme.includes('dark')&&matchMedia('(prefers-color-scheme:dark)').matches||!!document.querySelector('meta[name=color-scheme][content*=dark]')&&matchMedia('(prefers-color-scheme:dark)').matches");
            paper = dark == "false";
            Paint(Url);
        }
        catch (Exception ex) { Data.Log(ex); }
    }

    void OnNavigationStarting(object sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (UpgradeToHttps(e)) return;
        pendingDocument = e.Uri;
        Paint(Shown(e.Uri));
        Loading = true;
        Progress = .2;
        Blocked = 0;
        CanRead = false;
        if (e.Uri != Engine.ErrorUrl) (refusedCertificate, refusedUrl) = (null, null);
        Url = Shown(e.Uri);
        window.Refresh(this);
    }

    void OnNavigationCompleted(object sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        Loading = false;
        Progress = 1;
        Url = Shown(Core.Source);
        if (!IsStart) Marevo.Core.Monitor.Leave(this);
        var site = Data.Site(Host);
        View.ZoomFactor = site.Zoom > 0 ? site.Zoom : Data.Settings.DefaultZoom;
        if (e.IsSuccess && !IsStart && !IsRefusedPage && !NoRecord && Url.StartsWith("http"))
        {
            var history = window.Profile.History;
            if (history.Count == 0 || history[0].Url != Url)
            {
                history.Insert(0, new Page(Url, Title, DateTime.Now));
                if (history.Count > 5000) history.RemoveRange(5000, history.Count - 5000);
                Data.Save(false);
            }
        }
        _ = ShowErrorAsync(e);
        if (e.IsSuccess && site.AutoReader) ToggleReader();
        _ = window.CaptureLaterAsync(this);
        CheckReader();
        window.Refresh(this);
    }

    async void Cosmetics()
    {
        if (!Protected || IsStart || Host.Length == 0) return;
        var script = AdBlocker.CosmeticScript(Host);
        if (script == null) return;
        try { await Core.ExecuteScriptAsync(script); } catch (Exception ex) { Data.Log(ex); }
    }

    /// <summary>Como no Safari, o botão do Leitor só aparece quando a página tem um artigo.</summary>
    async void CheckReader()
    {
        if (Core == null || IsStart) return;
        const string script = "(()=>{const s=new Map();for(const p of document.querySelectorAll('p')){const n=p.innerText.trim().length;if(n<60)continue;" +
            "const e=p.parentElement;s.set(e,(s.get(e)||0)+n)}return Math.max(0,...s.values())>=400})()";
        try { CanRead = await Core.ExecuteScriptAsync(script) == "true"; window.Refresh(this); }
        catch (Exception ex) { Data.Log(ex); }
    }

    public async void ToggleReader()
    {
        if (Core == null || IsStart) return;
        if (await Core.ExecuteScriptAsync(Engine.ReaderScript) == "\"none\"")
            window.Toast("Esta página não tem um artigo para o Leitor.");
    }

    async Task LoadIconAsync()
    {
        try
        {
            using var stream = await Core.GetFaviconAsync(CoreWebView2FaviconImageFormat.Png);
            if (stream == null || string.IsNullOrEmpty(Core.FaviconUri)) Icon = null;
            else
            {
                var copy = new MemoryStream();
                await stream.CopyToAsync(copy);
                Icon = ToImage(copy, 32);
                if (!NoRecord && Icon != null) Icons.Save(Host, copy.ToArray());
            }
            window.Refresh(this);
        }
        catch (Exception ex) { Data.Log(ex); Icon = null; }
    }

    public async Task CaptureAsync()
    {
        if (Native is { IsVisible: true, ActualWidth: > 0 })
        {
            var scale = 480 / Native.ActualWidth;
            var draw = new DrawingVisual();
            using (var d = draw.RenderOpen())
            {
                d.DrawRectangle(UI.Hue.Card, null, new Rect(0, 0, 480, Native.ActualHeight * scale));
                d.DrawRectangle(new VisualBrush(Native), null, new Rect(0, 0, 480, Native.ActualHeight * scale));
            }
            var bitmap = new RenderTargetBitmap(480, Math.Max(1, (int)(Native.ActualHeight * scale)), 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(draw);
            var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } };
            using var picture = new MemoryStream();
            png.Save(picture);
            Thumbnail = ToImage(picture, 480);
            return;
        }
        if (Core == null || Sleeping || !Face.IsVisible) return;
        try
        {
            using var ms = new MemoryStream();
            await Core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Jpeg, ms);
            Thumbnail = ToImage(ms, 480);
        }
        catch (Exception ex) { Data.Log(ex); }
    }

    static BitmapImage ToImage(Stream stream, int width)
    {
        var copy = new MemoryStream();
        if (stream.CanSeek) stream.Position = 0; // o fluxo do ícone do site não permite reposicionar
        stream.CopyTo(copy);
        if (copy.Length == 0) return null;
        copy.Position = 0;
        var img = new BitmapImage();
        img.BeginInit();
        img.CacheOption = BitmapCacheOption.OnLoad;
        img.DecodePixelWidth = width;
        img.StreamSource = copy;
        img.EndInit();
        img.Freeze();
        return img;
    }

    void OnMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        // Só a página inicial local pode receber favoritos e histórico.
        if (e.Source == Engine.StartUrl) { if (e.WebMessageAsJson.StartsWith("\"monitor:")) window.OpenMonitor(e.WebMessageAsJson.Trim('"')[8..]); else SendStartData(); return; }
        try
        {
            using var doc = JsonDocument.Parse(e.WebMessageAsJson);
            var m = doc.RootElement;
            if (m.ValueKind != JsonValueKind.Object || !m.TryGetProperty("type", out var type) || type.ToString() is not ("xb-credential" or "xb-error")) return;
            if (type.ToString() == "xb-error") { OnErrorAction(m); return; }
            // A origem vem do motor, nunca do conteúdo da mensagem.
            var origin = Vault.Origin(e.Source);
            if (origin == null) return;
            var user = m.GetProperty("user").GetString() ?? "";
            var password = m.GetProperty("password").GetString();
            if (!string.IsNullOrEmpty(password) && !NoRecord) window.OfferPassword(origin, user, password);
        }
        catch (Exception ex) { Data.Log(ex); }
    }

    async void FillPassword()
    {
        // Só em conexões seguras e somente na mesma origem em que a senha foi salva.
        var origin = Vault.Origin(Core.Source);
        if (window.IsPrivate || !Data.Settings.SavePasswords || origin?.StartsWith("https://") != true) return;
        var entry = Vault.Find(window.ProfileName, origin);
        if (entry == null) return;
        if (Data.Settings.HelloAutofill && await Hello.AvailableAsync())
        {
            // Como no Safari: a senha só entra depois de a pessoa pedir e se identificar.
            window.OfferFill(this, origin, entry.User, async () => await FillAsync(entry, origin));
            return;
        }
        await FillAsync(entry, origin);
    }

    async Task FillAsync(Vault.Entry entry, string origin)
    {
        if (Core == null || Vault.Origin(Core.Source) != origin) return;
        var args = JsonSerializer.Serialize(new[] { entry.User, Vault.Reveal(entry), origin });
        var script = """
            (([user, pass, origin]) => {
              if (location.origin !== origin) return;
              const set = (el, v) => {
                Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value').set.call(el, v);
                el.dispatchEvent(new Event('input', { bubbles: true }));
                el.dispatchEvent(new Event('change', { bubbles: true }));
              };
              let tries = 0;
              const fill = () => {
                const p = [...document.querySelectorAll('input[type=password]')].find(e => e.offsetParent && !e.value && e.autocomplete !== 'new-password');
                if (!p) { if (++tries < 8) setTimeout(fill, 500); return; }
                const inputs = [...(p.form || document).querySelectorAll('input')];
                const u = inputs.slice(0, inputs.indexOf(p)).reverse().find(e => ['text', 'email', 'tel'].includes(e.type));
                if (u && !u.value) set(u, user);
                if (!u || u.value === user) set(p, pass);
              };
              fill();
            })
            """ + "(" + args + ")";
        try { await Core.ExecuteScriptAsync(script); } catch (Exception ex) { Data.Log(ex); }
    }

    static List<object> WithIcons(IEnumerable<Page> pages) =>
        pages.Select(p => (object)new { p.Url, p.Title, Icon = Icons.DataUri(Engine.Host(p.Url)) }).ToList();

    public void SendStartData()
    {
        if (Core == null || Core.Source != Engine.StartUrl) return;
        var s = Data.Settings;
        var p = window.Profile;
        var priv = window.IsPrivate;
        var frequent = !s.ShowFrequent || priv ? new List<Page>() : p.History
            .GroupBy(h => Engine.Host(h.Url)).Where(g => g.Count() > 2)
            .OrderByDescending(g => g.Count()).Take(8)
            .Select(g => new Page($"https://{g.Key}/", g.Key.Replace("www.", ""), DateTime.Now)).ToList();
        var image = s.Background == "image" && File.Exists(s.BackgroundImage)
            ? "https://xbrowser.media/" + Uri.EscapeDataString(Path.GetFileName(s.BackgroundImage)) : null;
        Core.PostWebMessageAsJson(JsonSerializer.Serialize(new
        {
            words = StartWords(),
            lang = Marevo.Core.Loc.Current,
            motion = Theme.Motion,
            glass = Theme.Glass,
            performance = s.ShowPerformance && !priv,
            dark = Theme.Dark,
            background = s.Background,
            image,
            @private = priv,
            favorites = s.ShowFavorites && !priv ? WithIcons(p.Favorites) : new(),
            frequent = WithIcons(frequent),
            report = s.ShowPrivacyReport && !priv
                ? new { total = Data.Db.Trackers.Values.Sum(), domains = Data.Db.Trackers.Count } : null,
            reading = s.ShowReadingList && !priv ? p.ReadingList.Take(6).ToList() : new(),
        }));
        WatchComputer();
        if (!priv) _ = SendNewsAsync();
    }

    /// <summary>As frases que a página inicial escreve sozinha, já no idioma escolhido.</summary>
    static Dictionary<string, string> StartWords() => new[]
    {
        "Página Inicial", "Resumo do computador", "{0} em {1}", "mín. {0}° · máx. {1}°", "Notícias", "Favoritos", "Visitados com Frequência",
        "Relatório de Privacidade", "Nenhum rastreador bloqueado ainda.", "anúncio ou rastreador bloqueado, de {0} domínio.",
        "anúncio ou rastreador bloqueado, de {0} domínios.", "anúncios e rastreadores bloqueados, de {0} domínio.",
        "anúncios e rastreadores bloqueados, de {0} domínios.", "Lista de Leitura", "Navegação Privada",
        "O Marevo não guarda o histórico nem os cookies desta janela. Arquivos baixados permanecem no seu computador.",
        "Ver {0} no Monitor de Atividade",
    }.ToDictionary(k => k, Marevo.Core.Loc.T);

    async Task SendNewsAsync()
    {
        if (!News.Wanted) return;
        var stories = News.StoriesAsync();
        var weather = News.WeatherAsync();
        await Task.WhenAll(stories, weather);
        if (Core == null || Core.Source != Engine.StartUrl) return;
        Core.PostWebMessageAsJson(JsonSerializer.Serialize(new
        {
            news = stories.Result.Select(x => new { x.Title, x.Url, x.Source }),
            weather = weather.Result is { } w ? w with { Sky = Marevo.Core.Loc.T(w.Sky) } : null,
        }));
    }

    /// <summary>Faixa do computador na página inicial. Mede a cada 5 segundos, e só com ela à vista.</summary>
    void WatchComputer()
    {
        if (!Data.Settings.ShowPerformance || window.IsPrivate) { Marevo.Core.Monitor.Leave(this); return; }
        Marevo.Core.Monitor.Watch(this, () => IsStart && Core != null && window.Current == this && window.WindowState != WindowState.Minimized, SendComputer, true);
        if (Marevo.Core.Monitor.Now.MemoryTotal > 0) SendComputer();
    }

    void SendComputer()
    {
        if (Core == null || Core.Source != Engine.StartUrl) return;
        var r = Marevo.Core.Monitor.Now;
        var items = new List<object>();
        void Add(string id, string name, double part, string value) { if (!double.IsNaN(part)) items.Add(new { id, name = Marevo.Core.Loc.T(name), part = Math.Round(Math.Clamp(part, 0, 1), 3), value }); }
        double Heat(string id) => r.Heats.FirstOrDefault(h => h.Id == id)?.Value ?? double.NaN;
        var (cpu, gpu, watts) = (Heat("cpu"), Heat("gpu0"), r.Power.Sum(d => d.Watts));
        Add("cpu", "Processador", r.Cpu / 100, UI.Hue.N(r.Cpu) + "%");
        Add("gpu", "Placa de vídeo", r.Gpu / 100, UI.Hue.N(r.Gpu) + "%");
        Add("memory", "Memória", r.MemoryTotal > 0 ? (double)r.Memory / r.MemoryTotal : double.NaN, UI.Hue.SizeText(r.Memory));
        if (double.IsNaN(cpu)) Add("heat", "Temp. do vídeo", gpu / 100, UI.Hue.N(gpu) + " °C"); else Add("heat", "Temperatura", cpu / 100, UI.Hue.N(cpu) + " °C");
        Add("power", "Consumo", watts / 400, UI.Hue.N(watts) + " W");
        Core.PostWebMessageAsJson(JsonSerializer.Serialize(new { computer = items }));
    }

    async void OnNewWindow(object sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        if (!e.IsUserInitiated && Data.Settings.BlockPopups && !Data.Site(Host).AllowPopups)
        {
            e.Handled = true;
            window.Toast("Janela pop-up bloqueada.");
            return;
        }
        if (Protected && (AdBlocker.ShouldBlock(e.Uri, Host, AdBlocker.Kind.Popup) || AdBlocker.ShouldBlock(e.Uri, Host, AdBlocker.Kind.Frame))) { e.Handled = true; return; }
        var deferral = e.GetDeferral();
        try
        {
            var target = window;
            if (!Data.Settings.LinksInTabs)
            {
                target = new BrowserWindow(window.ProfileName, window.IsPrivate);
                target.Show();
            }
            var tab = target.AddTab(e.Uri, this);
            if (Shielded) target.SetShield(tab, true);
            if (await tab.EnsureAsync(false)) e.NewWindow = tab.Core;
            e.Handled = true;
            target.Select(tab);
        }
        catch (Exception ex) { Data.Log(ex); }
        finally { deferral.Complete(); }
    }

    void OnPermission(object sender, CoreWebView2PermissionRequestedEventArgs e)
    {
        var host = Engine.Host(e.Uri);
        var key = e.PermissionKind.ToString();
        if (Data.Site(host).Permissions.TryGetValue(key, out var allow))
        {
            e.State = allow ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny;
            e.SavesInProfile = false;
            return;
        }
        var what = e.PermissionKind switch
        {
            CoreWebView2PermissionKind.Camera => "usar a câmera",
            CoreWebView2PermissionKind.Microphone => "usar o microfone",
            CoreWebView2PermissionKind.Geolocation => "saber sua localização",
            CoreWebView2PermissionKind.Notifications => "enviar notificações",
            CoreWebView2PermissionKind.ClipboardRead => "ler a área de transferência",
            _ => null,
        };
        if (what == null) return;
        allow = Alert.Show(window, $"Permitir que “{host}” possa {what}?", "Você pode mudar isso depois em Ajustes › Sites.", "Permitir", "Não Permitir");
        e.State = allow ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny;
        e.SavesInProfile = false;
        if (!NoRecord) { Data.Site(host, true).Permissions[key] = allow; Data.Save(false); }
    }

    public void Navigate(string url)
    {
        Url = url;
        if (Core != null) { Wake(); Core.Navigate(url); }
        else _ = EnsureAsync();
    }

    public bool CanSleep => Core != null && !Sleeping && !Loading && !Core.IsDocumentPlayingAudio && Face.Visibility != Visibility.Visible;

    public async void Sleep()
    {
        if (!CanSleep) return;
        try
        {
            Core.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low;
            Sleeping = await Core.TrySuspendAsync();
        }
        catch (Exception ex) { Data.Log(ex); }
    }

    public void Wake()
    {
        LastActive = DateTime.Now;
        if (Core == null) return;
        Core.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal;
        slim = false;
        if (Sleeping) Core.Resume();
        Sleeping = false;
    }

    /// <summary>Troca de janela sem recriar a página.</summary>
    public void MoveTo(BrowserWindow next)
    {
        if (Face is { } face)
        {
            window.Views.Children.Remove(face);
            face.Visibility = Visibility.Hidden;
            next.Views.Children.Add(face);
        }
        window = next;
        (Native as MonitorView)?.MoveTo(next);
    }

    public void Dispose()
    {
        Marevo.Core.Monitor.Leave(this);
        if (Native != null) { window.Views.Children.Remove(Native); Native = null; }
        if (View == null) return;
        window.Views.Children.Remove(Face);
        View.Dispose();
        View = null;
    }
}
