using System.IO;
using System.Text.Json;
using System.Windows.Threading;

namespace Marevo.Core;

public class Settings
{
    // Geral
    public string OpenWith { get; set; } = "session";        // session | start
    public string NewTab { get; set; } = "start";            // start | home | blank
    public string HomePage { get; set; } = "https://www.google.com/";
    public int HistoryDays { get; set; } = 365;
    public string DownloadFolder { get; set; } = "";
    /// <summary>Tipo dos gráficos do monitor: area, line, bars ou dots.</summary>
    public string ChartStyle { get; set; } = "area";
    public Dictionary<string, string> ChartColors { get; set; } = new();
    /// <summary>Endereços RSS marcados e a cidade do tempo, escritos pela pessoa. Vazios: nada é buscado.</summary>
    public List<string> Feeds { get; set; } = new();
    public string City { get; set; } = "";
    public bool ShowNews { get; set; } = true;
    public bool CheckUpdates { get; set; } = true;          // pergunta ao GitHub ao abrir
    public bool AutoUpdate { get; set; } = true;            // baixa e instala a versão nova, se for assinada
    // Abas
    public string TabLayout { get; set; } = "separate";      // separate | compact
    public bool LinksInTabs { get; set; } = true;
    public int SleepMinutes { get; set; } = 10;
    // Preenchimento e senhas
    public bool AutofillForms { get; set; } = true;
    public bool SavePasswords { get; set; } = true;
    public bool HelloAutofill { get; set; } = true;
    // Busca
    public string SearchEngine { get; set; } = "Google";
    /// <summary>"auto" segue o idioma do Windows.</summary>
    public string Language { get; set; } = "auto";
    /// <summary>Endereço da busca personalizada, com %s no lugar do que se procura.</summary>
    public string CustomSearch { get; set; } = "";
    public bool SearchSuggestions { get; set; } = true;
    // Segurança e privacidade
    public bool FraudWarning { get; set; } = true;
    public bool JavaScript { get; set; } = true;
    public bool PreventTracking { get; set; } = true;
    public bool StrictTracking { get; set; }
    public bool BlockThirdPartyCookies { get; set; }
    public bool HttpsOnly { get; set; }
    public string Dns { get; set; } = "";
    public bool HideWebRtcAddress { get; set; }
    public bool ResistFingerprinting { get; set; }
    public bool DoNotTrack { get; set; } = true;
    public bool ShowWelcome { get; set; }                     // só na primeira instalação
    public bool BlockAds { get; set; } = true;
    public bool BlockYouTubeAds { get; set; } = true;
    public bool BlockPopups { get; set; } = true;
    public bool PrivacyMode { get; set; }                    // fora de capturas e gravações de tela
    // Aparência
    public string Appearance { get; set; } = "auto";         // auto | light | dark
    public string Accent { get; set; } = "#00868B";
    public bool Transparency { get; set; } = true;
    public string WindowButtons { get; set; } = "right";     // left | right
    public int Look { get; set; }                            // versão da identidade visual já aplicada
    public string Background { get; set; } = "aurora";       // aurora | sunset | ocean | forest | plain | image
    public string BackgroundImage { get; set; } = "";
    public bool ShowFavorites { get; set; } = true;
    public bool ShowFrequent { get; set; } = true;
    public bool ShowPrivacyReport { get; set; } = true;
    public bool ShowPerformance { get; set; } = true;        // faixa do computador na página inicial
    public bool ShowReadingList { get; set; } = true;
    public bool ShowFavoritesBar { get; set; }
    // Avançado
    public bool FullAddress { get; set; }
    public double DefaultZoom { get; set; } = 1.0;
    public bool DevTools { get; set; } = true;
    // Monitor de Atividade
    public bool RecordMonitor { get; set; }                  // histórico no computador, só com permissão
    public Dictionary<string, string> FanNames { get; set; } = new();
    public double KwhPrice { get; set; }
    public double OtherWatts { get; set; }                   // monitor e outros aparelhos, informado pela pessoa
    public Dictionary<string, DisplayChoice> Displays { get; set; } = new(); // tipo e tamanho de cada monitor
    public string SupplySeal { get; set; } = "";             // selo 80 Plus da fonte; vazio usa um valor típico
    public double SupplyWatts { get; set; }                  // potência da fonte; zero supõe 500 W
    public double GpuWatts { get; set; }                     // limite da placa de vídeo; zero usa a tabela
    public Dictionary<string, string> FanColors { get; set; } = new();
    // Barra de ferramentas
    public List<string> ToolbarLeft { get; set; } = new() { "sidebar", "navigation" };
    public List<string> ToolbarRight { get; set; } = new() { "downloads", "extensions", "share", "newtab", "overview" };
    // Perfis
    public List<string> Profiles { get; set; } = new() { "Pessoal" };
    public string CurrentProfile { get; set; } = "Pessoal";
    public int LastSettingsPane { get; set; }
}

public record Page(string Url, string Title, DateTime When);
public class TabGroup { public string Name { get; set; } public List<string> Urls { get; set; } = new(); }
public class SessionTab { public string Url { get; set; } public string Title { get; set; } public bool Pinned { get; set; } public bool Shielded { get; set; } }

public class SiteSettings
{
    public bool DisableBlockers { get; set; }
    public bool AutoReader { get; set; }
    public double Zoom { get; set; }
    public bool AllowPopups { get; set; }
    public Dictionary<string, bool> Permissions { get; set; } = new();
}

public class ProfileData
{
    public List<Page> Favorites { get; set; } = new()
    {
        new("https://www.google.com/", "Google", DateTime.Now),
        new("https://www.youtube.com/", "YouTube", DateTime.Now),
        new("https://pt.wikipedia.org/", "Wikipédia", DateTime.Now),
    };
    public List<Page> ReadingList { get; set; } = new();
    public List<Page> History { get; set; } = new();
    public List<TabGroup> Groups { get; set; } = new();
    public List<SessionTab> Session { get; set; } = new();
}

public class Database
{
    public Settings Settings { get; set; } = new();
    public Dictionary<string, ProfileData> Profiles { get; set; } = new();
    public Dictionary<string, SiteSettings> Sites { get; set; } = new();
    public Dictionary<string, int> Trackers { get; set; } = new();
}

public static class Data
{
    /// <summary>Versão portátil: favoritos e ajustes ficam na pasta do próprio navegador.</summary>
    public static readonly bool Portable = File.Exists(Path.Combine(AppContext.BaseDirectory, "portatil.txt"));
    public static readonly string Folder =
        Environment.GetEnvironmentVariable("MAREVO_DATA") is { Length: > 0 } custom ? Path.GetFullPath(custom)
        : Portable ? Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "perfil")) : Home();

    /// <summary>Quem já usava o nome antigo continua com a mesma pasta: nada é movido nem perdido.</summary>
    static string Home()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string now = Path.Combine(local, "Marevo"), before = Path.Combine(local, "XBrowser");
        return !System.IO.File.Exists(Path.Combine(now, "data.json")) && System.IO.File.Exists(Path.Combine(before, "data.json")) ? before : now;
    }
    static readonly string File_ = Path.Combine(Folder, "data.json");
    static DispatcherTimer timer;

    public static Database Db { get; private set; } = new();
    public static Settings Settings => Db.Settings;
    public static event Action Changed;

    public static ProfileData Profile(string name)
    {
        if (!Db.Profiles.TryGetValue(name, out var p)) Db.Profiles[name] = p = new ProfileData();
        return p;
    }

    public static SiteSettings Site(string host, bool create = false)
    {
        if (Db.Sites.TryGetValue(host, out var s)) return s;
        s = new SiteSettings();
        if (create) Db.Sites[host] = s;
        return s;
    }

    public static void Load()
    {
        Directory.CreateDirectory(Folder);
        var first = !File.Exists(File_);
        try
        {
            if (!first) Db = JsonSerializer.Deserialize<Database>(File.ReadAllText(File_)) ?? new();
        }
        catch (Exception ex)
        {
            Log(ex);
            File.Copy(File_, File_ + ".bak", true); // preserva o arquivo ilegível antes de recomeçar
        }
        if (first) Settings.ShowWelcome = true;
        if (Settings.Look < 2)
        {
            // Nova identidade: botões à direita e cores próprias, para quem usava as anteriores.
            Settings.WindowButtons = "right";
            Settings.Accent = Settings.Accent switch { "#CB30E0" => "#6667AB", "#FF2D55" => "#BE3455", "#FF383C" => "#D9503F", "#FF8D28" => "#A87400", "#34C759" => "#5E8F2E", "#8E8E93" => "#5F6F78", _ => "#00868B" };
            Settings.Look = 2;
        }
        var limit = DateTime.Now.AddDays(-Settings.HistoryDays);
        foreach (var p in Db.Profiles.Values) p.History.RemoveAll(h => h.When < limit);

        timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        timer.Tick += (_, _) => Write();
    }

    /// <summary>Agenda a gravação e avisa as janelas.</summary>
    public static void Save(bool notify = true)
    {
        if (!timer.IsEnabled) timer.Start(); // não adia indefinidamente sob atividade contínua
        if (notify) Changed?.Invoke();
    }

    static DateTime later = DateTime.MaxValue;
    static Task writing = Task.CompletedTask;

    /// <summary>Contagens sem pressa (itens bloqueados): vão junto com a próxima gravação ou depois de um minuto.</summary>
    public static void SaveLater()
    {
        if (later != DateTime.MaxValue) return;
        later = DateTime.Now.AddMinutes(1);
        var wait = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMinutes(1) };
        wait.Tick += (_, _) => { wait.Stop(); if (later != DateTime.MaxValue && DateTime.Now >= later.AddSeconds(-5)) Save(false); };
        wait.Start();
    }

    /// <summary>Grava agora. O disco fica com outra linha de execução, para a janela nunca esperar por ele.</summary>
    static void Write()
    {
        timer.Stop();
        later = DateTime.MaxValue;
        if (!writing.IsCompleted) { timer.Start(); return; }
        try
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(Db);
            writing = Task.Run(() =>
            {
                try { File.WriteAllBytes(File_ + ".tmp", bytes); File.Move(File_ + ".tmp", File_, true); }
                catch (Exception ex) { Log(ex); }
            });
        }
        catch (Exception ex) { Log(ex); }
    }

    /// <returns>Falso se o arquivo não pôde ser gravado.</returns>
    public static bool SaveNow()
    {
        if (timer == null) return false;
        timer.Stop();
        writing.Wait(5000);
        try
        {
            var tmp = File_ + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(Db));
            File.Move(tmp, File_, true);
            return true;
        }
        catch (Exception ex) { Log(ex); return false; }
    }

    public static void Log(Exception ex)
    {
        try { File.AppendAllText(Path.Combine(Folder, "log.txt"), $"{DateTime.Now:s} {ex}\n"); } catch { }
    }
}
