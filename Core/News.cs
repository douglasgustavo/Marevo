using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace Marevo.Core;

/// <summary>
/// Manchetes por RSS e tempo pela Open-Meteo, na página inicial. Nada é pedido à internet sem a pessoa
/// marcar um portal ou escrever uma cidade; a localização do computador nunca é usada.
/// </summary>
public static class News
{
    public static readonly (string Name, string Url)[] Portals =
    {
        ("G1", "https://g1.globo.com/rss/g1/"),
        ("Folha", "https://feeds.folha.uol.com.br/emcimadahora/rss091.xml"),
        ("CNN Brasil", "https://www.cnnbrasil.com.br/feed/"),
        ("BBC Brasil", "https://feeds.bbci.co.uk/portuguese/rss.xml"),
        ("Tecnoblog", "https://tecnoblog.net/feed/"),
        ("Agência Brasil", "https://agenciabrasil.ebc.com.br/rss/ultimasnoticias/feed.xml"),
    };

    public record Story(string Title, string Url, string Source, DateTime When);
    public record Weather(string City, int Now, int Min, int Max, string Sky);

    static readonly HttpClient http = Client();
    static HttpClient Client()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(12), MaxResponseContentBufferSize = 4 * 1024 * 1024 };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Marevo/1.0");
        return c;
    }

    // Cada endereço é pedido no máximo a cada 15 minutos.
    static readonly Dictionary<string, (DateTime At, Task<List<Story>> Task)> feeds = new();
    static (DateTime At, string Key, Task<Weather> Task) sky;

    public static bool Wanted => Data.Settings.ShowNews && (Data.Settings.Feeds.Count > 0 || Data.Settings.City.Length > 0);

    public static async Task<List<Story>> StoriesAsync()
    {
        var chosen = Data.Settings.Feeds.ToArray();
        var lists = await Task.WhenAll(chosen.Select(url =>
        {
            if (!feeds.TryGetValue(url, out var f) || DateTime.Now - f.At > TimeSpan.FromMinutes(15))
                feeds[url] = f = (DateTime.Now, Task.Run(() => ReadAsync(url)));
            return f.Task;
        }));
        // Um de cada portal por vez, para nenhum tomar a página toda.
        return lists.SelectMany(l => l.Select((s, i) => (s, i))).OrderBy(x => x.i).ThenByDescending(x => x.s.When).Select(x => x.s).Take(12).ToList();
    }

    static async Task<List<Story>> ReadAsync(string url)
    {
        try
        {
            var bytes = await http.GetByteArrayAsync(url);
            using var reader = XmlReader.Create(new MemoryStream(bytes), new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
            var doc = XDocument.Load(reader);
            var name = Portals.FirstOrDefault(p => p.Url == url).Name ?? new Uri(url).Host.Replace("www.", "");
            var list = new List<Story>();
            foreach (var item in doc.Descendants().Where(e => e.Name.LocalName is "item" or "entry"))
            {
                XElement Child(params string[] names) => item.Elements().FirstOrDefault(e => names.Contains(e.Name.LocalName));
                var title = Child("title")?.Value.Trim();
                var link = Child("link") is { } l ? (l.Attribute("href")?.Value ?? l.Value).Trim() : null;
                if (string.IsNullOrEmpty(title) || !Uri.TryCreate(link, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")) continue;
                DateTime.TryParse(Child("pubDate", "published", "updated", "date")?.Value, out var when);
                list.Add(new Story(title, u.AbsoluteUri, name, when));
                if (list.Count == 8) break;
            }
            return list;
        }
        catch (Exception ex) { Data.Log(ex); return new(); }
    }

    public static Task<Weather> WeatherAsync()
    {
        var city = Data.Settings.City.Trim();
        if (city.Length == 0) return Task.FromResult<Weather>(null);
        if (sky.Key != city || DateTime.Now - sky.At > TimeSpan.FromMinutes(20)) sky = (DateTime.Now, city, Task.Run(() => AskAsync(city)));
        return sky.Task;
    }

    static async Task<Weather> AskAsync(string city)
    {
        try
        {
            using var found = JsonDocument.Parse(await http.GetStringAsync($"https://geocoding-api.open-meteo.com/v1/search?count=1&language=pt&name={Uri.EscapeDataString(city)}"));
            if (!found.RootElement.TryGetProperty("results", out var results)) return null;
            var place = results[0];
            var at = FormattableString.Invariant($"latitude={place.GetProperty("latitude").GetDouble():0.##}&longitude={place.GetProperty("longitude").GetDouble():0.##}");
            using var doc = JsonDocument.Parse(await http.GetStringAsync($"https://api.open-meteo.com/v1/forecast?{at}&current=temperature_2m,weather_code&daily=temperature_2m_max,temperature_2m_min&forecast_days=1&timezone=auto"));
            var now = doc.RootElement.GetProperty("current");
            var day = doc.RootElement.GetProperty("daily");
            int Round(JsonElement e) => (int)Math.Round(e.GetDouble());
            var code = now.GetProperty("weather_code").GetInt32();
            var words = code == 0 ? "Céu limpo" : code <= 2 ? "Poucas nuvens" : code == 3 ? "Nublado" : code <= 48 ? "Neblina" : code <= 57 ? "Garoa"
                : code <= 67 ? "Chuva" : code <= 77 ? "Neve" : code <= 82 ? "Pancadas de chuva" : "Temporal";
            return new Weather(place.GetProperty("name").GetString(), Round(now.GetProperty("temperature_2m")),
                Round(day.GetProperty("temperature_2m_min")[0]), Round(day.GetProperty("temperature_2m_max")[0]), words);
        }
        catch (Exception ex) { Data.Log(ex); return null; }
    }
}
