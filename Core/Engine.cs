using System.IO;
using Microsoft.Web.WebView2.Core;

namespace Marevo.Core;

/// <summary>Ambiente Chromium único (WebView2) e opções compartilhadas.</summary>
public static class Engine
{
    public const string ErrorUrl = "https://xbrowser.start/error.html";
    public const string StartUrl = "https://xbrowser.start/start.html";
    /// <summary>Aba desenhada pelo próprio navegador, sem página nem processo do motor.</summary>
    public const string MonitorUrl = "xbrowser://monitor", SettingsUrl = "xbrowser://ajustes", DownloadsUrl = "xbrowser://downloads";
    public static CoreWebView2Environment Environment { get; private set; }
    public static string AssetsFolder => Path.Combine(AppContext.BaseDirectory, "Assets");
    static string youtube, reader, passwords, error;
    public static string ErrorScript => error ??= File.ReadAllText(Path.Combine(AssetsFolder, "error.js")).Trim();
    public static string PasswordScript => passwords ??= File.ReadAllText(Path.Combine(AssetsFolder, "passwords.js"));
    public static string YouTubeScript => youtube ??= File.ReadAllText(Path.Combine(AssetsFolder, "youtube.js"));
    public static string ReaderScript => reader ??= File.ReadAllText(Path.Combine(AssetsFolder, "reader.js"));

    public static async Task StartAsync()
    {
        var options = new CoreWebView2EnvironmentOptions
        {
            AreBrowserExtensionsEnabled = true,
            Language = "pt-BR",
            AdditionalBrowserArguments = Privacy.EngineArguments(),
        };
        var userData = Path.Combine(Data.Folder, "engine");
        Privacy.SetDns(userData);
        Environment = await CoreWebView2Environment.CreateAsync(null, userData, options);
    }

    public static readonly Dictionary<string, (string Search, string Suggest)> SearchEngines = new()
    {
        ["Google"] = ("https://www.google.com/search?q=", "https://suggestqueries.google.com/complete/search?client=firefox&hl=pt-BR&q="),
        ["DuckDuckGo"] = ("https://duckduckgo.com/?q=", "https://duckduckgo.com/ac/?type=list&q="),
        ["Bing"] = ("https://www.bing.com/search?q=", "https://api.bing.com/osjson.aspx?query="),
        ["Ecosia"] = ("https://www.ecosia.org/search?q=", "https://ac.ecosia.org/autocomplete?type=list&q="),
        ["Brave"] = ("https://search.brave.com/search?q=", "https://search.brave.com/api/suggest?q="),
    };

    /// <summary>Transforma o texto digitado em endereço ou pesquisa.</summary>
    public static string Resolve(string input)
    {
        var s = input.Trim();
        if (s.Length == 0) return StartUrl;
        foreach (var own in new[] { MonitorUrl, SettingsUrl, DownloadsUrl })
            if (s.TrimEnd('/').Equals(own, StringComparison.OrdinalIgnoreCase)) return own;
        if (Uri.TryCreate(s, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" or "file" or "edge" or "about" or "chrome-extension")
            return u.AbsoluteUri;
        if (!s.Contains(' '))
        {
            var head = s.Split('/', '?', '#')[0];
            if (head.StartsWith("localhost", StringComparison.OrdinalIgnoreCase)) return "http://" + s;
            if (head.Contains('.') && !head.EndsWith('.') && Uri.TryCreate("https://" + s, UriKind.Absolute, out var w))
                return w.AbsoluteUri;
        }
        var engine = SearchEngines.TryGetValue(Data.Settings.SearchEngine, out var e) ? e : SearchEngines["Google"];
        return engine.Search + Uri.EscapeDataString(s);
    }

    public static string Host(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host.ToLowerInvariant() : "";
}
