using System.Net.Http;
using System.Text.Json;

namespace Marevo.Core;

/// <summary>Pergunta ao GitHub qual é a última versão publicada. Só avisa: baixar e instalar é com a pessoa.</summary>
public static class NewVersion
{
    const string Repository = "douglasgustavo/Marevo";
    public const string Page = "https://github.com/" + Repository + "/releases/latest";

    /// <summary>Número da versão mais nova que esta, ou nulo.</summary>
    public static string Newer { get; private set; }

    public static Version Current => typeof(NewVersion).Assembly.GetName().Version;

    /// <summary>Falso quando não deu para saber (sem internet ou nada publicado ainda).</summary>
    public static async Task<bool> CheckAsync()
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Marevo");
            using var json = JsonDocument.Parse(await http.GetStringAsync("https://api.github.com/repos/" + Repository + "/releases/latest"));
            var tag = json.RootElement.GetProperty("tag_name").GetString().TrimStart('v', 'V');
            if (!Version.TryParse(tag, out var found)) return false;
            Newer = found > new Version(Current.Major, Current.Minor) ? tag : null;
            return true;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException) { return false; }
    }
}
