using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using Microsoft.Win32;

namespace Marevo.Core;

/// <summary>
/// Pergunta ao GitHub qual é a última versão publicada. Num navegador instalado, baixa o instalador,
/// confere a assinatura e deixa pronto: entra ao reiniciar (ou, na instalação só do usuário, ao fechar).
/// </summary>
public static class NewVersion
{
    const string Repository = "douglasgustavo/Marevo";
    public const string Page = "https://github.com/" + Repository + "/releases/latest";

    /// <summary>Número da versão mais nova que esta, ou nulo.</summary>
    public static string Newer { get; private set; }

    /// <summary>Instalador já baixado e conferido, ou nulo.</summary>
    static string ready, signature;

    public static bool Ready => ready != null;

    public static Version Current => typeof(NewVersion).Assembly.GetName().Version;

    /// <summary>Verdadeiro para todos os usuários, falso só para este; nulo quando não é uma instalação (portátil, cópia solta).</summary>
    static bool? Installation
    {
        get
        {
            var here = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
            // O instalador grava em "Marevo"; "XBrowser" é a chave das versões com o nome antigo.
            foreach (var (root, all) in new[] { (Registry.LocalMachine, true), (Registry.CurrentUser, false) })
                foreach (var name in new[] { "Marevo", "XBrowser" })
                {
                    using var k = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + name);
                    if (k?.GetValue("InstallLocation") is string f && here.Equals(Path.TrimEndingDirectorySeparator(f), StringComparison.OrdinalIgnoreCase)) return all;
                }
            return null;
        }
    }

    /// <summary>Este navegador consegue se atualizar sozinho (é uma instalação).</summary>
    public static bool CanInstall => Installation != null;

    static HttpClient Client()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Marevo");
        return http;
    }

    static Task<bool> running;

    /// <summary>Falso quando não deu para saber (sem internet ou nada publicado ainda).</summary>
    public static async Task<bool> CheckAsync(bool download = false)
    {
        var waited = false;
        while (running is { IsCompleted: false }) { await running; waited = true; }
        if (waited && (!download || Ready)) return running.Result;
        return await (running = LookAsync(download));
    }

    static async Task<bool> LookAsync(bool download)
    {
        try
        {
            using var http = Client();
            using var json = JsonDocument.Parse(await http.GetStringAsync("https://api.github.com/repos/" + Repository + "/releases/latest"));
            var tag = json.RootElement.GetProperty("tag_name").GetString().TrimStart('v', 'V');
            if (!Version.TryParse(tag, out var found)) return false;
            Newer = found > new Version(Current.Major, Current.Minor) ? tag : null;
            if (Newer != null && !Ready && (download || Data.Settings.AutoUpdate) && CanInstall)
            {
                const string name = "Marevo.exe";
                string program = null, proof = null;
                foreach (var a in json.RootElement.GetProperty("assets").EnumerateArray())
                {
                    var asset = a.GetProperty("name").GetString();
                    if (asset == name) program = a.GetProperty("browser_download_url").GetString();
                    if (asset == name + ".sig") proof = a.GetProperty("browser_download_url").GetString();
                }
                if (program != null && proof != null) await DownloadAsync(http, program, proof, name, tag);
            }
            return true;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or IOException or UnauthorizedAccessException)
        {
            Data.Log(ex);
            return false;
        }
    }

    static async Task DownloadAsync(HttpClient http, string program, string proof, string name, string version)
    {
        var folder = Directory.CreateDirectory(Path.Combine(Data.Folder, "atualizacao")).FullName;
        var file = Path.Combine(folder, name);
        foreach (var old in Directory.GetFiles(folder))
            if (old != file) try { File.Delete(old); } catch (IOException) { }
        var expected = await http.GetStringAsync(proof);
        if (!File.Exists(file) || !Check(file, version, expected))
        {
            var part = file + ".parte";
            using (var from = await http.GetStreamAsync(program))
            using (var to = File.Create(part))
                await from.CopyToAsync(to);
            File.Move(part, file, true);
        }
        if (Check(file, version, expected)) { ready = file; signature = expected; }
        else File.Delete(file);
    }

    static bool Check(string file, string version, string expected)
    {
        using var f = File.OpenRead(file);
        return Signature.Verify(f, version, expected);
    }

    /// <summary>Abre o instalador em silêncio. Quem chamou fecha o navegador em seguida. Falso se nada foi aberto.</summary>
    public static bool Install(bool relaunch)
    {
        if (ready == null || Installation is not { } all) return false;
        try
        {
            // Conferido de novo na hora, e travado contra troca enquanto é aberto.
            using var hold = new FileStream(ready, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (!Signature.Verify(hold, Newer, signature)) return false;
            var args = "--silent --update " + (all ? "--all" : "--user") + (relaunch ? " --relaunch" : "");
            using var p = Process.Start(new ProcessStartInfo(ready, args) { UseShellExecute = false });
            ready = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or UnauthorizedAccessException)
        {
            Data.Log(ex);
            return false;
        }
    }

    /// <summary>Instalação só do usuário: entra sozinha ao fechar, sem pedir nada.</summary>
    public static void InstallOnExit()
    {
        if (Ready && Installation == false) Install(false);
    }
}
