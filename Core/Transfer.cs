using System.IO;
using System.Text;
using System.Text.Json;

namespace Marevo.Core;

/// <summary>Importação e exportação de senhas (CSV) e de ajustes (JSON).</summary>
public static class Transfer
{
    public static List<List<string>> ParseCsv(string text)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c != '"') field.Append(c);
                else if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                else quoted = false;
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { row.Add(field.ToString()); field.Clear(); }
            else if (c == '\n') { row.Add(field.ToString()); field.Clear(); rows.Add(row); row = new(); }
            else if (c != '\r') field.Append(c);
        }
        if (field.Length > 0 || row.Count > 0) { row.Add(field.ToString()); rows.Add(row); }
        return rows;
    }

    /// <summary>Aceita os formatos do Safari, Chrome, Edge, Firefox e Bitwarden.</summary>
    public static int ImportPasswords(string profile, string file)
    {
        var rows = ParseCsv(File.ReadAllText(file));
        if (rows.Count < 2) return 0;
        var head = rows[0].Select(h => h.Trim().ToLowerInvariant()).ToList();
        int Column(params string[] names) => head.FindIndex(names.Contains);
        int url = Column("url", "website", "login_uri"), user = Column("username", "login_username"), pass = Column("password", "login_password");
        if (url < 0 || user < 0 || pass < 0) throw new InvalidDataException("O arquivo precisa das colunas url, username e password.");
        int count = 0;
        foreach (var r in rows.Skip(1))
        {
            if (r.Count <= Math.Max(url, Math.Max(user, pass)) || r[pass].Length == 0) continue;
            var origin = Vault.Origin(r[url]);
            if (origin == null) continue;
            Vault.Set(profile, origin, r[user], r[pass], false);
            count++;
        }
        Vault.Write(profile);
        return count;
    }

    public static void ExportPasswords(string profile, string file)
    {
        static string Q(string s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
        var lines = new List<string> { "name,url,username,password" };
        lines.AddRange(Vault.List(profile).Select(e => string.Join(",", Q(Engine.Host(e.Origin)), Q(e.Origin), Q(e.User), Q(Vault.Reveal(e)))));
        File.WriteAllLines(file, lines);
    }

    public class Backup
    {
        public Settings Settings { get; set; }
        public Dictionary<string, SiteSettings> Sites { get; set; }
        public List<Page> Favorites { get; set; }
        public List<Page> ReadingList { get; set; }
        public List<TabGroup> Groups { get; set; }
    }

    public static void ExportSettings(string profile, string file)
    {
        var p = Data.Profile(profile);
        var backup = new Backup { Settings = Data.Settings, Sites = Data.Db.Sites, Favorites = p.Favorites, ReadingList = p.ReadingList, Groups = p.Groups };
        File.WriteAllText(file, JsonSerializer.Serialize(backup, new JsonSerializerOptions { WriteIndented = true }));
    }

    public static void ImportSettings(string profile, string file)
    {
        var b = JsonSerializer.Deserialize<Backup>(File.ReadAllText(file));
        if (b?.Settings == null) throw new InvalidDataException("Este arquivo não é um backup do Marevo.");
        var current = Data.Settings;
        // Caminhos locais e perfis deste computador não vêm de um arquivo importado.
        b.Settings.HelloAutofill = current.HelloAutofill; // um arquivo não afrouxa a proteção das senhas
        b.Settings.DownloadFolder = current.DownloadFolder;
        b.Settings.BackgroundImage = current.BackgroundImage;
        b.Settings.Profiles = current.Profiles;
        b.Settings.CurrentProfile = current.CurrentProfile;
        Data.Db.Settings = b.Settings;
        foreach (var (host, site) in b.Sites ?? new()) Data.Db.Sites[host] = site;
        var p = Data.Profile(profile);
        Merge(p.Favorites, b.Favorites);
        Merge(p.ReadingList, b.ReadingList);
        foreach (var g in b.Groups ?? new())
            if (p.Groups.All(x => x.Name != g.Name)) p.Groups.Add(g);
        Data.Save();

        static void Merge(List<Page> to, List<Page> from)
        {
            foreach (var page in from ?? new())
                if (page.Url != null && to.All(x => x.Url != page.Url)) to.Add(page);
        }
    }
}
