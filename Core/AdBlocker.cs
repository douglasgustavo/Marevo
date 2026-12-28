using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Marevo.Core;

/// <summary>
/// Motor de bloqueio compatível com o subconjunto comum da sintaxe do EasyList.
/// Regras com opções não suportadas são ignoradas, para nunca bloquear além do que a lista pede.
/// </summary>
public static class AdBlocker
{
    // Endereços só de anúncio e telemetria. Valem apenas para terceiros, para não quebrar o próprio site.
    const string HostFile = "hagezi-light.txt";

    static readonly (string File, string Url)[] Lists =
    {
        ("easylist.txt", "https://easylist.to/easylist/easylist.txt"),
        ("easyprivacy.txt", "https://easylist.to/easylist/easyprivacy.txt"),
        ("easylistportuguese.txt", "https://easylist-downloads.adblockplus.org/easylistportuguese.txt"),
        ("ubo-filters.txt", "https://raw.githubusercontent.com/uBlockOrigin/uAssets/master/filters/filters.txt"),
        ("ubo-privacy.txt", "https://raw.githubusercontent.com/uBlockOrigin/uAssets/master/filters/privacy.txt"),
        (HostFile, "https://raw.githubusercontent.com/hagezi/dns-blocklists/main/adblock/light.txt"),
    };

    // Proteção mínima enquanto as listas ainda não foram baixadas.
    static readonly string[] Seed =
    {
        "doubleclick.net", "googlesyndication.com", "googleadservices.com", "google-analytics.com",
        "adnxs.com", "adsrvr.org", "amazon-adsystem.com", "taboola.com", "outbrain.com", "criteo.com",
        "scorecardresearch.com", "adform.net", "rubiconproject.com", "pubmatic.com", "adservice.google.com",
    };

    [Flags]
    public enum Kind { Other = 1, Script = 2, Image = 4, Style = 8, Xhr = 16, Frame = 32, Socket = 64, Media = 128, Font = 256, Ping = 512, All = 1023, Popup = 1024 }

    class Rule
    {
        public string Pattern;
        public Kind Types = Kind.All;
        public bool? ThirdParty;
        public string[] Include, Exclude;
        public bool IsRegex;
        Regex regex;
        bool broken;

        public bool Matches(string url, string page, Kind kind, bool third)
        {
            if ((Types & kind) == 0) return false;
            if (ThirdParty.HasValue && ThirdParty.Value != third) return false;
            if (Include != null && !Include.Any(d => IsDomain(page, d))) return false;
            if (Exclude != null && Exclude.Any(d => IsDomain(page, d))) return false;
            if (Pattern.Length == 0) return true;
            if (broken) return false;
            try
            {
                regex ??= new Regex(IsRegex ? Pattern : ToRegex(Pattern), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(20));
                return regex.IsMatch(url);
            }
            catch { broken = true; return false; }
        }
    }

    class RuleSet
    {
        readonly Dictionary<string, List<Rule>> byHost = new(), byToken = new(), byPage = new();
        readonly List<Rule> rest = new();

        public void Add(Rule r)
        {
            if (r.IsRegex)
            {
                // Sem token para indexar: pelo site quando a regra diz qual é, senão num grupo pequeno.
                if (r.Include != null) foreach (var d in r.Include) Get(byPage, d).Add(r);
                else if (rest.Count < 400) rest.Add(r);
                return;
            }
            if (r.Pattern.StartsWith("||"))
            {
                int end = 2;
                while (end < r.Pattern.Length && (char.IsLetterOrDigit(r.Pattern[end]) || r.Pattern[end] is '.' or '-' or '_')) end++;
                // Só indexa pelo domínio quando ele aparece completo na regra.
                if (end == r.Pattern.Length || r.Pattern[end] is '^' or '/' or ':')
                {
                    var host = r.Pattern[2..end].ToLowerInvariant();
                    if (end >= r.Pattern.Length - 1 && (end == r.Pattern.Length || r.Pattern[end] == '^')) r.Pattern = "";
                    Get(byHost, host).Add(r);
                    return;
                }
            }
            var token = BestToken(r.Pattern);
            if (token != null) Get(byToken, token).Add(r);
            else if (r.Include != null || rest.Count < 400) rest.Add(r);
        }

        public bool Match(string url, string host, IReadOnlyList<string> tokens, string page, Kind kind, bool third)
        {
            for (var h = host; h.Contains('.'); h = h[(h.IndexOf('.') + 1)..])
                if (byHost.TryGetValue(h, out var list))
                    foreach (var r in list) if (r.Matches(url, page, kind, third)) return true;
            foreach (var t in tokens)
                if (byToken.TryGetValue(t, out var list))
                    foreach (var r in list) if (r.Matches(url, page, kind, third)) return true;
            for (var h = page; h.Contains('.'); h = h[(h.IndexOf('.') + 1)..])
                if (byPage.TryGetValue(h, out var list))
                    foreach (var r in list) if (r.Matches(url, page, kind, third)) return true;
            foreach (var r in rest) if (r.Matches(url, page, kind, third)) return true;
            return false;
        }

        static List<Rule> Get(Dictionary<string, List<Rule>> d, string k)
        {
            if (!d.TryGetValue(k, out var l)) d[k] = l = new(1);
            return l;
        }

        // Um token só serve se estiver delimitado dos dois lados dentro da regra.
        static string BestToken(string pattern)
        {
            string best = null;
            foreach (Match m in TokenRx.Matches(pattern.ToLowerInvariant()))
            {
                if (m.Index == 0 || pattern[m.Index - 1] == '*') continue;
                int end = m.Index + m.Length;
                if (end >= pattern.Length || pattern[end] == '*') continue;
                if (m.Value is "http" or "https" or "www" or "com") continue;
                if (best == null || m.Length > best.Length) best = m.Value;
            }
            return best;
        }
    }

    class Engine_
    {
        public readonly RuleSet Block = new(), Allow = new();
        public readonly List<string> Generic = new();
        public readonly Dictionary<string, List<string>> Specific = new(), Unhide = new();
        public readonly List<string> DocumentAllow = new();
        public readonly HashSet<string> Hosts = new();
        public int Count;
        string genericJson;
        public string GenericJson => genericJson ??= JsonSerializer.Serialize(Css(Generic.Where(s => !Unhide.ContainsKey(s))));
    }

    static readonly Regex TokenRx = new("[a-z0-9%]{3,}", RegexOptions.Compiled);
    static volatile Engine_ engine = new();
    public static string Folder => Path.Combine(Data.Folder, "filters");
    public static int RuleCount => engine.Count;
    public static DateTime? Updated { get; private set; }

    public static void Start()
    {
        var seed = new Engine_();
        foreach (var d in Seed) seed.Block.Add(new Rule { Pattern = "||" + d + "^", ThirdParty = true });
        engine = seed;
        _ = Task.Run(async () =>
        {
            Load();
            if (Updated == null || Lists.Any(l => !File.Exists(Path.Combine(Folder, l.File))) || DateTime.Now - Updated > TimeSpan.FromDays(3)) await UpdateAsync();
        });
    }

    public static async Task<bool> UpdateAsync()
    {
        Directory.CreateDirectory(Folder);
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(40) };
        bool ok = true;
        foreach (var (file, url) in Lists)
        {
            try
            {
                var text = await http.GetStringAsync(url);
                if (text.Length < 1000) { ok = false; continue; }
                await File.WriteAllTextAsync(Path.Combine(Folder, file), text);
            }
            catch (Exception ex) { Data.Log(ex); ok = false; }
        }
        Load();
        return ok;
    }

    static void Load()
    {
        try
        {
            var files = Lists.Select(l => Path.Combine(Folder, l.File)).Where(File.Exists).ToList();
            var custom = Path.Combine(Folder, "meus-filtros.txt");
            if (File.Exists(custom)) files.Add(custom);
            if (files.Count == 0) return;
            var e = new Engine_();
            foreach (var d in Seed) e.Block.Add(new Rule { Pattern = "||" + d + "^", ThirdParty = true });
            var bad = new HashSet<string>();
            foreach (var f in files)
            {
                if (Path.GetFileName(f) == HostFile)
                {
                    foreach (var line in File.ReadLines(f))
                        if (line.StartsWith("||") && line.EndsWith('^') && !line.Contains('*') && e.Hosts.Add(line[2..^1])) e.Count++;
                    continue;
                }
                bool skip = false;
                foreach (var raw in File.ReadLines(f))
                {
                    var line = raw.Trim();
                    // Blocos condicionais (!#if) visam outros bloqueadores; são ignorados.
                    if (line.StartsWith("!#if")) skip = true;
                    else if (line.StartsWith("!#endif")) skip = false;
                    else if (!skip) Parse(e, line);
                }
            }
            engine = e;
            Updated = files.Max(File.GetLastWriteTime);
            // Ler as listas cria muito texto temporário: devolve essa memória ao Windows uma vez.
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, true, true);
        }
        catch (Exception ex) { Data.Log(ex); }
    }

    static void Parse(Engine_ e, string line)
    {
        if (line.Length < 3 || line[0] is '!' or '[') return;
        int hash = line.IndexOf('#');
        if (hash >= 0 && hash + 1 < line.Length && line[hash + 1] is '#' or '@' or '?' or '$')
        {
            ParseCosmetic(e, line, hash);
            return;
        }

        bool allow = line.StartsWith("@@");
        if (allow) line = line[2..];

        var rule = new Rule();
        int dollar = line.LastIndexOf('$');
        if (line[0] == '/' && line[^1] == '/') dollar = -1; // expressão regular sem opções
        if (dollar >= 0)
        {
            Kind include = 0, exclude = 0;
            foreach (var opt in line[(dollar + 1)..].Split(','))
            {
                bool not = opt.StartsWith('~');
                var o = not ? opt[1..] : opt;
                if (o is "third-party" or "3p") rule.ThirdParty = !not;
                else if (o is "first-party" or "1p") rule.ThirdParty = not;
                else if (o.StartsWith("domain=") || o.StartsWith("from="))
                {
                    var ds = o[(o.IndexOf('=') + 1)..].Split('|');
                    if (ds.Any(d => d.EndsWith(".*") || d.StartsWith('/'))) return;
                    rule.Include = ds.Where(d => !d.StartsWith('~')).ToArray() is { Length: > 0 } i ? i : null;
                    rule.Exclude = ds.Where(d => d.StartsWith('~')).Select(d => d[1..]).ToArray() is { Length: > 0 } x ? x : null;
                }
                else if (allow && o is "document" or "doc")
                {
                    var p = line[..dollar];
                    if (p.StartsWith("||")) e.DocumentAllow.Add(p[2..].TrimEnd('^', '/'));
                    return;
                }
                else
                {
                    Kind k = o switch
                    {
                        "script" => Kind.Script, "image" => Kind.Image, "stylesheet" or "css" => Kind.Style,
                        "xmlhttprequest" or "xhr" => Kind.Xhr, "subdocument" or "frame" => Kind.Frame,
                        "websocket" => Kind.Socket, "media" => Kind.Media, "font" => Kind.Font,
                        "ping" => Kind.Ping, "other" => Kind.Other,
                        "popup" => Kind.Popup, "all" => Kind.All | Kind.Popup, _ => 0
                    };
                    if (o == "match-case") continue;
                    if (k == 0) return; // opção não suportada
                    if (not) exclude |= k; else include |= k;
                }
            }
            rule.Types = (include == 0 ? Kind.All : include) & ~exclude;
            line = line[..dollar];
        }
        if (line == "*") line = "";
        if (line.Length < 3 && rule.Include == null) return; // regra ampla demais
        rule.IsRegex = line.Length > 4 && line[0] == '/' && line[^1] == '/' && line.IndexOfAny(['\\', '^', '[', '(', '$']) > 0;
        rule.Pattern = rule.IsRegex ? line[1..^1] : line;
        (allow ? e.Allow : e.Block).Add(rule);
        e.Count++;
    }

    static void ParseCosmetic(Engine_ e, string line, int hash)
    {
        bool unhide = line[hash + 1] == '@';
        if (line[hash + 1] is '?' or '$') return;
        int start = hash + (unhide ? 3 : 2);
        if (start >= line.Length || (unhide && line[hash + 2] != '#')) return;
        var sel = line[start..];
        // Scriptlets e seletores procedurais não são CSS.
        if (sel.StartsWith("+js") || sel.StartsWith('^') || sel.Contains(":has-text(") || sel.Contains(":matches-") ||
            sel.Contains(":upward(") || sel.Contains(":xpath(") || sel.Contains(":remove") || sel.Contains(":style(") ||
            sel.Contains('{') || sel.Contains('}')) return;
        var domains = line[..hash].Split(',', StringSplitOptions.RemoveEmptyEntries);
        if (domains.Length == 0)
        {
            if (unhide) Add(e.Unhide, sel, "*"); else e.Generic.Add(sel);
        }
        else
        {
            foreach (var d in domains)
            {
                if (d.StartsWith('~') || d.EndsWith(".*")) continue;
                Add(unhide ? e.Unhide : e.Specific, unhide ? sel : d, unhide ? d : sel);
            }
        }
        e.Count++;

        static void Add(Dictionary<string, List<string>> map, string k, string v)
        {
            if (!map.TryGetValue(k, out var l)) map[k] = l = new(1);
            l.Add(v);
        }
    }

    static string ToRegex(string p)
    {
        var sb = new StringBuilder();
        if (p.StartsWith("||")) { sb.Append(@"^[a-z\-]+://([^/?#]*\.)?"); p = p[2..]; }
        else if (p.StartsWith('|')) { sb.Append('^'); p = p[1..]; }
        bool endAnchor = p.EndsWith('|');
        if (endAnchor) p = p[..^1];
        foreach (var c in p)
        {
            if (c == '*') sb.Append(".*");
            else if (c == '^') sb.Append(@"(?:[^a-z0-9_\-.%]|$)");
            else sb.Append(Regex.Escape(c.ToString()));
        }
        if (endAnchor) sb.Append('$');
        return sb.ToString();
    }

    public static bool IsDomain(string host, string domain) =>
        host.Equals(domain, StringComparison.OrdinalIgnoreCase) ||
        host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase);

    // Aproximação do domínio registrável, suficiente para a distinção de terceiros.
    static string Site(string host)
    {
        var p = host.Split('.');
        if (p.Length <= 2) return host;
        int n = p[^1].Length == 2 && p[^2].Length <= 3 ? 3 : 2;
        return string.Join('.', p[^n..]);
    }

    public static bool ShouldBlock(string url, string pageHost, Kind kind)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https" or "ws" or "wss")) return false;
        var e = engine;
        var host = u.Host.ToLowerInvariant();
        bool third = pageHost.Length == 0 || Site(host) != Site(pageHost);
        if (e.DocumentAllow.Any(d => IsDomain(pageHost, d))) return false;
        var lower = url.Length > 2000 ? url[..2000].ToLowerInvariant() : url.ToLowerInvariant();
        var tokens = TokenRx.Matches(lower).Select(m => m.Value).Distinct().ToList();
        return ((third && IsListed(e.Hosts, host)) || e.Block.Match(url, host, tokens, pageHost, kind, third)) &&
              !e.Allow.Match(url, host, tokens, pageHost, kind, third);
    }

    static bool IsListed(HashSet<string> hosts, string host)
    {
        for (var h = host; h.Contains('.'); h = h[(h.IndexOf('.') + 1)..]) if (hosts.Contains(h)) return true;
        return false;
    }

    static string Css(IEnumerable<string> selectors)
    {
        // Em grupos pequenos: um seletor inválido só derruba o próprio grupo.
        var sb = new StringBuilder();
        foreach (var chunk in selectors.Chunk(20))
            sb.Append(string.Join(",", chunk)).Append("{display:none!important}\n");
        return sb.ToString();
    }

    /// <summary>Script que aplica as regras cosméticas da página atual.</summary>
    public static string CosmeticScript(string host)
    {
        var e = engine;
        if (e.DocumentAllow.Any(d => IsDomain(host, d))) return null;
        var specific = new List<string>();
        for (var h = host.ToLowerInvariant(); h.Contains('.'); h = h[(h.IndexOf('.') + 1)..])
            if (e.Specific.TryGetValue(h, out var l)) specific.AddRange(l);
        specific.RemoveAll(s => e.Unhide.TryGetValue(s, out var d) && d.Any(x => x == "*" || IsDomain(host, x)));
        var css = e.GenericJson + "+" + JsonSerializer.Serialize(Css(specific));
        return "(()=>{if(document.getElementById('xb-hide'))return;const s=document.createElement('style');s.id='xb-hide';s.textContent="
             + css + ";(document.head||document.documentElement).appendChild(s)})()";
    }
}
