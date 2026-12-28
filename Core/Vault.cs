using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Marevo.Core;

/// <summary>Cofre de senhas local. Cada senha é cifrada com a conta do Windows (DPAPI).</summary>
public static class Vault
{
    public class Entry
    {
        public string Origin { get; set; }
        public string User { get; set; }
        public string Secret { get; set; }
    }

    static readonly Dictionary<string, List<Entry>> cache = new();

    static string PathOf(string profile) =>
        Path.Combine(Data.Folder, "passwords-" + Convert.ToHexString(Encoding.UTF8.GetBytes(profile)) + ".json");

    public static List<Entry> List(string profile)
    {
        if (cache.TryGetValue(profile, out var list)) return list;
        list = new();
        var path = PathOf(profile);
        try { if (File.Exists(path)) list = JsonSerializer.Deserialize<List<Entry>>(File.ReadAllText(path)) ?? new(); }
        catch (Exception ex)
        {
            Data.Log(ex);
            File.Copy(path, path + ".bak", true);
        }
        return cache[profile] = list;
    }

    public static string Origin(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme is "http" or "https"
            ? u.GetLeftPart(UriPartial.Authority).ToLowerInvariant() : null;

    public static Entry Find(string profile, string origin, string user = null) =>
        List(profile).FirstOrDefault(e => e.Origin == origin && (user == null || e.User == user));

    public static string Reveal(Entry e)
    {
        try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(e.Secret), null, DataProtectionScope.CurrentUser)); }
        catch (Exception ex) { Data.Log(ex); return ""; }
    }

    public static void Set(string profile, string origin, string user, string password, bool write = true)
    {
        var entry = Find(profile, origin, user);
        if (entry == null) List(profile).Add(entry = new Entry { Origin = origin, User = user });
        entry.Secret = Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(password), null, DataProtectionScope.CurrentUser));
        if (write) Write(profile);
    }

    public static void Remove(string profile, Entry e)
    {
        List(profile).Remove(e);
        Write(profile);
    }

    public static void Clear(string profile)
    {
        List(profile).Clear();
        Write(profile);
    }

    public static void Write(string profile)
    {
        var path = PathOf(profile);
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(List(profile)));
        File.Move(path + ".tmp", path, true);
    }
}
