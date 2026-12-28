using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Marevo.Core;

/// <summary>Instala extensões da Chrome Web Store a partir do pacote CRX3 assinado.</summary>
public static class ChromeStore
{
    public record Info(string Name, string Permissions, string Popup, string Options);

    public sealed class Package : IDisposable
    {
        public Info Info;
        public string Temp, Target;

        public string Commit()
        {
            if (Directory.Exists(Target)) Directory.Delete(Target, true);
            Directory.Move(Temp, Target);
            return Target;
        }

        public void Dispose() { if (Directory.Exists(Temp)) Directory.Delete(Temp, true); }
    }

    static string Root => Path.Combine(Data.Folder, "extensions");

    public static string ParseId(string text)
    {
        var m = Regex.Match(text ?? "", "(?<![a-z])[a-p]{32}(?![a-z])");
        return m.Success ? m.Value : null;
    }

    public static bool IsStorePage(string url) =>
        Engine.Host(url) is "chromewebstore.google.com" && url.Contains("/detail/") && ParseId(url) != null;

    public static Info Installed(string id)
    {
        if (ParseId(id) != id) return null;
        var folder = Path.Combine(Root, id);
        try { return File.Exists(Path.Combine(folder, "manifest.json")) ? Read(folder) : null; }
        catch (Exception ex) { Data.Log(ex); return null; }
    }

    public static async Task<Package> DownloadAsync(string id)
    {
        var version = Engine.Environment.BrowserVersionString.Split(' ')[0];
        var url = $"https://clients2.google.com/service/update2/crx?response=redirect&prodversion={version}&acceptformat=crx3&x=id%3D{id}%26uc";
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(2), MaxResponseContentBufferSize = 100 * 1024 * 1024 };
        var crx = await http.GetByteArrayAsync(url);
        var (zip, key) = Verify(crx, id);

        Directory.CreateDirectory(Root);
        var package = new Package { Target = Path.Combine(Root, id), Temp = Path.Combine(Root, "tmp-" + Guid.NewGuid().ToString("N")) };
        try
        {
            using (var archive = new ZipArchive(new MemoryStream(zip)))
                archive.ExtractToDirectory(package.Temp); // recusa caminhos fora da pasta
            var metadata = Path.Combine(package.Temp, "_metadata");
            if (Directory.Exists(metadata)) Directory.Delete(metadata, true);
            // A chave pública mantém o mesmo ID da loja.
            var manifestPath = Path.Combine(package.Temp, "manifest.json");
            var manifest = JsonNode.Parse(File.ReadAllText(manifestPath), null, Lenient).AsObject();
            manifest["key"] = Convert.ToBase64String(key);
            File.WriteAllText(manifestPath, manifest.ToJsonString());
            package.Info = Read(package.Temp);
            return package;
        }
        catch { package.Dispose(); throw; }
    }

    static readonly JsonDocumentOptions Lenient = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    static Info Read(string folder)
    {
        var m = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "manifest.json")), null, Lenient);
        string Localize(string s)
        {
            if (s == null || !s.StartsWith("__MSG_")) return s;
            var key = s[6..^2];
            foreach (var locale in new[] { "pt_BR", (string)m["default_locale"], "en" })
            {
                var path = Path.Combine(folder, "_locales", locale ?? "en", "messages.json");
                if (!File.Exists(path)) continue;
                var messages = JsonNode.Parse(File.ReadAllText(path), null, Lenient).AsObject();
                var found = messages.FirstOrDefault(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Value;
                if (found != null) return (string)found["message"];
            }
            return s;
        }
        var permissions = new[] { "permissions", "host_permissions" }
            .SelectMany(k => m[k] is JsonArray a ? a.Select(v => v?.ToString()) : Enumerable.Empty<string>())
            .Concat(m["content_scripts"] is JsonArray cs ? cs.SelectMany(c => c["matches"] is JsonArray a ? a.Select(v => v.ToString()) : Enumerable.Empty<string>()) : Enumerable.Empty<string>())
            .Where(p => p != null).Distinct().Take(14).ToList();
        return new Info(Localize((string)m["name"]),
            permissions.Count == 0 ? "• nenhuma permissão especial" : string.Join("\n", permissions.Select(p => "• " + p)),
            (string)m["action"]?["default_popup"],
            (string)m["options_ui"]?["page"] ?? (string)m["options_page"]);
    }

    /// <summary>Confere a assinatura do desenvolvedor e devolve o ZIP e a chave pública.</summary>
    static (byte[] Zip, byte[] Key) Verify(byte[] crx, string id)
    {
        if (crx.Length < 12 || Encoding.ASCII.GetString(crx, 0, 4) != "Cr24" || BinaryPrimitives.ReadUInt32LittleEndian(crx.AsSpan(4)) != 3)
            throw new InvalidDataException("A loja não devolveu um pacote de extensão.");
        int length = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(crx.AsSpan(8)));
        var header = crx.AsSpan(12, length).ToArray();
        var zip = crx.AsSpan(12 + length).ToArray();

        var fields = Fields(header).ToList();
        var signed = fields.First(f => f.Number == 10000).Value;
        foreach (var proof in fields.Where(f => f.Number == 2))
        {
            var parts = Fields(proof.Value).ToList();
            var key = parts.First(p => p.Number == 1).Value;
            var hash = SHA256.HashData(key);
            var keyId = string.Concat(hash.Take(16).Select(b => $"{(char)('a' + (b >> 4))}{(char)('a' + (b & 15))}"));
            if (keyId != id) continue;

            var message = new MemoryStream();
            message.Write(Encoding.ASCII.GetBytes("CRX3 SignedData\0"));
            var size = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(size, (uint)signed.Length);
            message.Write(size);
            message.Write(signed);
            message.Write(zip);
            using var rsa = RSA.Create();
            rsa.ImportSubjectPublicKeyInfo(key, out _);
            if (rsa.VerifyData(message.ToArray(), parts.First(p => p.Number == 2).Value, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
                return (zip, key);
        }
        throw new InvalidDataException("A assinatura da extensão não confere.");
    }

    // Leitor mínimo de protobuf: só os campos com tamanho, que é o que o cabeçalho usa.
    static IEnumerable<(int Number, byte[] Value)> Fields(byte[] data)
    {
        int i = 0;
        ulong Varint()
        {
            ulong v = 0;
            for (int shift = 0; shift < 64; shift += 7)
            {
                byte b = data[i++];
                v |= (ulong)(b & 0x7f) << shift;
                if (b < 0x80) return v;
            }
            throw new InvalidDataException("Cabeçalho inválido.");
        }
        while (i < data.Length)
        {
            var tag = Varint();
            if ((tag & 7) != 2) throw new InvalidDataException("Cabeçalho inválido.");
            var size = checked((int)Varint());
            yield return ((int)(tag >> 3), data.AsSpan(i, size).ToArray());
            i += size;
        }
    }
}
