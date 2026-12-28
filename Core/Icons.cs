using System.IO;

namespace Marevo.Core;

/// <summary>Ícones dos sites visitados, para a página inicial e a barra lateral. Nunca usado em janelas privadas.</summary>
public static class Icons
{
    static readonly string Folder = Path.Combine(Data.Folder, "icons");
    static string PathOf(string host) => Path.Combine(Folder, Uri.EscapeDataString(host.Replace("www.", "")) + ".png");

    static readonly HashSet<string> saved = new();

    /// <summary>Uma vez por site a cada abertura: há páginas que trocam o ícone sem parar.</summary>
    public static void Save(string host, byte[] png)
    {
        if (host.Length is 0 or > 120 || png.Length > 200_000) return;
        if (!saved.Add(host)) return;
        try { Directory.CreateDirectory(Folder); File.WriteAllBytes(PathOf(host), png); }
        catch (Exception ex) { Data.Log(ex); }
    }

    public static byte[] Load(string host)
    {
        try { return host.Length is > 0 and <= 120 && File.Exists(PathOf(host)) ? File.ReadAllBytes(PathOf(host)) : null; }
        catch (Exception ex) { Data.Log(ex); return null; }
    }

    public static string DataUri(string host) => Load(host) is { } b ? "data:image/png;base64," + Convert.ToBase64String(b) : null;

    public static void Clear()
    {
        saved.Clear();
        try { if (Directory.Exists(Folder)) Directory.Delete(Folder, true); } catch (Exception ex) { Data.Log(ex); }
    }
}
