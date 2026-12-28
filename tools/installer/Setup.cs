using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Marevo.Setup;

enum Kind { All, User, Portable }

/// <summary>Três formas de instalar. Remove apenas os arquivos que instalou.</summary>
static class Setup
{
    const string Uninstall = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Marevo";
    const string Client = @"Software\Clients\StartMenuInternet\Marevo";
    const string ProgId = "XBrowserHTML";
    const string ListName = "instalado.txt";
    public const string Remover = "Desinstalar.exe";
    public const string PortableName = "Marevo Portátil.exe";
    const string Sensors = "XBrowserSensores", SensorsExe = "XBrowser.Sensores.exe";
    static readonly byte[] mark = System.Text.Encoding.ASCII.GetBytes("XBROWSER-PORTATIL-1");

    static string Known(Environment.SpecialFolder f) => Environment.GetFolderPath(f);
    static readonly string Local = Known(Environment.SpecialFolder.LocalApplicationData);
    public static readonly string DataFolder = Environment.GetEnvironmentVariable("MAREVO_DATA") is { Length: > 0 } d ? d : Path.Combine(Local, File.Exists(Path.Combine(Local, "XBrowser", "data.json")) && !File.Exists(Path.Combine(Local, "Marevo", "data.json")) ? "XBrowser" : "Marevo");
    // O leitor roda como administrador: fica sempre em Arquivos de Programas, onde um programa comum não consegue trocá-lo.
    static readonly string SensorsFolder = Path.Combine(Known(Environment.SpecialFolder.ProgramFiles), "XBrowser Sensores");
    static string StartLink(bool all) => Path.Combine(Known(all ? Environment.SpecialFolder.CommonPrograms : Environment.SpecialFolder.Programs), "Marevo.lnk");
    static string DesktopLink(bool all) => Path.Combine(Known(all ? Environment.SpecialFolder.CommonDesktopDirectory : Environment.SpecialFolder.DesktopDirectory), "Marevo.lnk");
    static RegistryKey Root(bool all) => all ? Registry.LocalMachine : Registry.CurrentUser;
    public static string Self => Assembly.GetExecutingAssembly().Location;
    public static Version Version => Assembly.GetExecutingAssembly().GetName().Version;
    public static Stream Payload() => Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip");
    public static bool Admin => new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent()).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);

    public static string Default(Kind k) => k switch
    {
        Kind.All => Path.Combine(Known(Environment.SpecialFolder.ProgramFiles), "Marevo"),
        Kind.User => Path.Combine(Local, "Programs", "Marevo"),
        _ => Path.Combine(Known(Environment.SpecialFolder.MyDocuments), "Marevo Portátil"),
    };

    /// <summary>Pasta de uma instalação existente, ou nulo.</summary>
    public static string Installed(bool all)
    {
        using var k = Root(all).OpenSubKey(Uninstall);
        return k?.GetValue("InstallLocation") is string { Length: > 0 } f && File.Exists(Path.Combine(f, ListName)) ? f.TrimEnd('\\') : null;
    }

    /// <summary>Uma pasta com outras coisas dentro nunca é usada diretamente: o navegador ganha uma só dele.</summary>
    public static string Choose(string folder, Kind kind)
    {
        folder = Path.GetFullPath(folder).TrimEnd('\\');
        if (folder.EndsWith(":")) folder += "\\Marevo";
        if (folder.StartsWith(@"\\") || (folder + "\\").StartsWith(Known(Environment.SpecialFolder.Windows) + "\\", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Escolha uma pasta deste computador, fora da pasta do Windows.");
        if (kind == Kind.Portable) return folder;
        static bool Taken(string f) => Directory.Exists(f) && !File.Exists(Path.Combine(f, ListName)) && Directory.EnumerateFileSystemEntries(f).Any();
        if (Taken(folder)) folder = Path.Combine(folder, "Marevo");
        if (Taken(folder)) throw new InvalidOperationException($"A pasta “{folder}” já tem outros arquivos. Escolha outra.");
        return folder;
    }

    /// <summary>Cópias do navegador abertas a partir da pasta instalada.</summary>
    public static List<Process> Running(string folder) => Process.GetProcessesByName("Marevo").Concat(Process.GetProcessesByName("XBrowser")).Where(p =>
    {
        try { return p.MainModule.FileName.StartsWith(folder + "\\", StringComparison.OrdinalIgnoreCase); }
        catch { return false; }
    }).ToList();

    /// <summary>Pede ao navegador que feche, para ele salvar a sessão. Nunca força.</summary>
    public static bool Close(string folder)
    {
        for (var i = 0; i < 40; i++)
        {
            var open = Running(folder);
            if (open.Count == 0) return true;
            if (i % 5 == 0) foreach (var p in open) p.CloseMainWindow(); // uma janela por vez
            System.Threading.Thread.Sleep(200);
        }
        return false;
    }

    public static bool HasDesktop(bool all) => File.Exists(DesktopLink(all)) || File.Exists(Path.Combine(Path.GetDirectoryName(DesktopLink(all)), "XBrowser.lnk"));

    public static bool HasStart(bool all) => File.Exists(StartLink(all)) || File.Exists(Path.Combine(Path.GetDirectoryName(StartLink(all)), "XBrowser.lnk"));

    public static void Install(Kind kind, string folder, bool desktop, Action<double> progress, bool start = true)
    {
        var all = kind == Kind.All;
        folder = Choose(folder, kind);
        var kb = Extract(folder, "sensores/", progress);
        Register(all, folder, kb);
        // Atalhos do nome antigo que apontam para esta instalação dão lugar aos novos.
        foreach (var l in new[] { StartLink(all), DesktopLink(all) }.Select(l => Path.Combine(Path.GetDirectoryName(l), "XBrowser.lnk")))
            if (File.Exists(l) && Target(l).StartsWith(folder + "\\", StringComparison.OrdinalIgnoreCase)) { File.Delete(l); desktop |= l == Path.Combine(Path.GetDirectoryName(DesktopLink(all)), "XBrowser.lnk"); }
        if (start) Link(StartLink(all), folder);
        else if (File.Exists(StartLink(all)) && Target(StartLink(all)).StartsWith(folder + "\\", StringComparison.OrdinalIgnoreCase)) File.Delete(StartLink(all));
        if (desktop) Link(DesktopLink(all), folder);
        progress(1);
        if (all) InstallSensors();
    }

    static int Extract(string folder, string skip, Action<double> progress)
    {
        var before = ReadList(folder);
        Directory.CreateDirectory(folder);
        using var stream = Payload();
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        var files = zip.Entries.Where(e => e.Name.Length > 0 && !e.FullName.Replace('\\', '/').StartsWith(skip)).ToList();
        var written = files.Select(f => f.FullName.Replace('/', '\\')).ToList();
        // A lista é gravada antes: uma instalação interrompida ainda pode ser removida.
        File.WriteAllLines(Path.Combine(folder, ListName), written.Union(before, StringComparer.OrdinalIgnoreCase));
        double total = files.Sum(f => f.Length), done = 0;
        var buffer = new byte[1 << 17];
        for (var i = 0; i < files.Count; i++)
        {
            var path = Path.Combine(folder, written[i]);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using var from = files[i].Open();
            using var to = File.Create(path);
            for (int n; (n = from.Read(buffer, 0, buffer.Length)) > 0;) { to.Write(buffer, 0, n); progress(.97 * (done += n) / total); }
        }
        Delete(folder, before.Except(written, StringComparer.OrdinalIgnoreCase));
        File.WriteAllLines(Path.Combine(folder, ListName), written);
        return (int)(total / 1024);
    }

    // ---------- Leitor de sensores: só na instalação completa ----------

    static int Sc(params string[] args)
    {
        using var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "sc.exe"), string.Join(" ", args)) { UseShellExecute = false, CreateNoWindow = true });
        p.WaitForExit();
        return p.ExitCode;
    }

    static void StopSensors()
    {
        if (Sc("query", Sensors) != 0) return;
        Sc("stop", Sensors);
        foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(SensorsExe))) using (p) p.WaitForExit(8000);
    }

    static void InstallSensors()
    {
        StopSensors();
        Directory.CreateDirectory(SensorsFolder);
        var exe = Path.Combine(SensorsFolder, SensorsExe);
        using (var stream = Payload())
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
            zip.Entries.First(e => e.Name == SensorsExe).ExtractToFile(exe, true);
        var path = $"binPath= \"\\\"{exe}\\\"\"";
        if (Sc("query", Sensors) != 0) Check(Sc("create", Sensors, path, "start= demand", "DisplayName= \"Sensores do Marevo\""));
        else Check(Sc("config", Sensors, path, "start= demand"));
        Sc("description", Sensors, "\"Lê temperaturas e rotações para o Monitor de Atividade do Marevo. Só funciona enquanto o monitor está em uso e não altera nada.\"");
        // Quem usa o computador pode ligar o leitor e consultar o estado; parar ou mudar continua só com administrador.
        Check(Sc("sdset", Sensors, "D:(A;;CCLCSWRPWPDTLOCRRC;;;SY)(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;BA)(A;;CCLCSWRPLOCRRC;;;IU)(A;;CCLCSWLOCRRC;;;SU)"));
        static void Check(int code) { if (code != 0) throw new InvalidOperationException($"O navegador foi instalado, mas o Windows recusou o leitor de sensores (código {code})."); }
    }

    static void RemoveSensors()
    {
        StopSensors();
        Sc("delete", Sensors);
        var exe = Path.Combine(SensorsFolder, SensorsExe);
        if (File.Exists(exe)) File.Delete(exe);
        if (Directory.Exists(SensorsFolder) && !Directory.EnumerateFileSystemEntries(SensorsFolder).Any()) Directory.Delete(SensorsFolder);
    }

    /// <summary>Roda uma cópia deste programa como administrador; o Windows pergunta antes.</summary>
    public static void Elevated(string exe, string args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true, Verb = "runas" });
            p.WaitForExit();
            if (p.ExitCode == 2) throw new InvalidOperationException("O Marevo continua aberto. Feche-o e tente de novo.");
            if (p.ExitCode != 0) throw new InvalidOperationException("A instalação como administrador não terminou. Nada dos seus dados foi alterado.");
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { throw new InvalidOperationException("Sem a permissão de administrador nada foi alterado. Você pode tentar de novo ou escolher “Só para mim”."); }
    }

    // ---------- Portátil: este mesmo arquivo, com uma marca no fim ----------

    static bool Marked(string file)
    {
        using var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        if (f.Length < mark.Length) return false;
        f.Seek(-mark.Length, SeekOrigin.End);
        var end = new byte[mark.Length];
        return f.Read(end, 0, end.Length) == end.Length && end.SequenceEqual(mark);
    }
    public static bool IsPortable => Marked(Self);

    public static string MakePortable(string folder, Action<double> progress)
    {
        var target = Path.Combine(Choose(folder, Kind.Portable), PortableName);
        if (File.Exists(target) && !Marked(target)) throw new InvalidOperationException($"Já existe outro arquivo chamado “{PortableName}” nessa pasta.");
        Directory.CreateDirectory(Path.GetDirectoryName(target));
        using (var from = File.OpenRead(Self))
        using (var to = File.Create(target))
        {
            var buffer = new byte[1 << 20];
            for (int n; (n = from.Read(buffer, 0, buffer.Length)) > 0;) { to.Write(buffer, 0, n); progress((double)from.Position / from.Length); }
            to.Write(mark, 0, mark.Length);
        }
        return target;
    }

    static string PortableProgram => Path.Combine(Path.GetDirectoryName(Self),
        Directory.Exists(Path.Combine(Path.GetDirectoryName(Self), "Dados do XBrowser")) ? "Dados do XBrowser" : "Dados do Marevo", "programa");
    static string PortableStamp => Version + " " + new FileInfo(Self).Length;
    public static bool PortableReady { get { var f = Path.Combine(PortableProgram, "portatil.txt"); return File.Exists(f) && (File.ReadAllText(f) == PortableStamp || Running(PortableProgram).Count > 0); } }

    /// <summary>Na primeira vez, prepara os arquivos ao lado do executável. Favoritos e ajustes ficam ali também.</summary>
    public static void PreparePortable(Action<double> progress)
    {
        Extract(PortableProgram, "sensores/", progress);
        File.WriteAllText(Path.Combine(PortableProgram, "portatil.txt"), PortableStamp); // também avisa ao navegador que ele é portátil
        progress(1);
    }

    public static void StartPortable(string[] args) =>
        Process.Start(new ProcessStartInfo(Path.Combine(PortableProgram, "Marevo.exe"), string.Join(" ", args.Select(a => "\"" + a.Replace("\"", "") + "\""))) { UseShellExecute = false });

    static List<string> ReadList(string folder)
    {
        var list = Path.Combine(folder, ListName);
        return File.Exists(list) ? File.ReadAllLines(list).Where(l => l.Length > 0).ToList() : new List<string>();
    }

    static void Delete(string folder, IEnumerable<string> files)
    {
        var root = Path.GetFullPath(folder) + "\\";
        var parents = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in files.ToList())
        {
            var path = Path.GetFullPath(Path.Combine(folder, f));
            if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;
            if (File.Exists(path)) File.Delete(path);
            for (var p = Path.GetDirectoryName(path); p.Length > root.Length - 1; p = Path.GetDirectoryName(p)) parents.Add(p);
        }
        foreach (var p in parents.OrderByDescending(p => p.Length))
            if (Directory.Exists(p) && !Directory.EnumerateFileSystemEntries(p).Any()) Directory.Delete(p);
    }

    public static void Remove(string folder, bool all)
    {
        folder = Path.GetFullPath(folder).TrimEnd('\\');
        var files = ReadList(folder);
        if (files.Count == 0) throw new InvalidOperationException("Não encontrei uma instalação do Marevo nesta pasta.");
        Delete(folder, files);
        File.Delete(Path.Combine(folder, ListName));
        if (!Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
        foreach (var l in new[] { StartLink(all), DesktopLink(all) }) if (File.Exists(l) && Target(l).StartsWith(folder + "\\", StringComparison.OrdinalIgnoreCase)) File.Delete(l);
        using (var key = Root(all).OpenSubKey(@"Software\RegisteredApplications", true)) key?.DeleteValue("XBrowser", false);
        foreach (var k in new[] { Uninstall, Client, @"Software\Classes\" + ProgId }) Root(all).DeleteSubKeyTree(k, false);
        SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
        if (all) RemoveSensors();
    }

    public static void RemoveData() { if (File.Exists(Path.Combine(DataFolder, "data.json"))) Directory.Delete(DataFolder, true); }

    /// <summary>Aparece em Aplicativos instalados e entre as opções de navegador padrão, sem se tornar o padrão.</summary>
    static void Register(bool all, string folder, int kilobytes)
    {
        var root = Root(all);
        var exe = Path.Combine(folder, "Marevo.exe");
        using (var k = root.CreateSubKey(Uninstall))
        {
            var remover = $"\"{Path.Combine(folder, Remover)}\"";
            k.SetValue("DisplayName", "Marevo");
            k.SetValue("DisplayVersion", $"{Version.Major}.{Version.Minor:00}");
            k.SetValue("DisplayIcon", exe);
            k.SetValue("Publisher", "Marevo");
            k.SetValue("InstallLocation", folder);
            k.SetValue("UninstallString", remover);
            k.SetValue("QuietUninstallString", remover + " --silent");
            k.SetValue("EstimatedSize", kilobytes, RegistryValueKind.DWord);
            k.SetValue("NoModify", 1, RegistryValueKind.DWord);
            k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        }
        var open = $"\"{exe}\" \"%1\"";
        using (var k = root.CreateSubKey(@"Software\Classes\" + ProgId))
        {
            k.SetValue("", "Página do Marevo");
            using (var i = k.CreateSubKey("DefaultIcon")) i.SetValue("", exe + ",0");
            using (var c = k.CreateSubKey(@"shell\open\command")) c.SetValue("", open);
        }
        using (var k = root.CreateSubKey(Client))
        {
            k.SetValue("", "Marevo");
            using (var i = k.CreateSubKey("DefaultIcon")) i.SetValue("", exe + ",0");
            using (var c = k.CreateSubKey(@"shell\open\command")) c.SetValue("", $"\"{exe}\"");
            using var a = k.CreateSubKey("Capabilities");
            a.SetValue("ApplicationName", "Marevo");
            a.SetValue("ApplicationDescription", Marevo.Core.Loc.T("Navegador leve com bloqueador de anúncios."));
            a.SetValue("ApplicationIcon", exe + ",0");
            using (var u = a.CreateSubKey("URLAssociations")) foreach (var s in new[] { "http", "https" }) u.SetValue(s, ProgId);
            using (var f = a.CreateSubKey("FileAssociations")) foreach (var s in new[] { ".htm", ".html" }) f.SetValue(s, ProgId);
        }
        using (var k = root.CreateSubKey(@"Software\RegisteredApplications")) k.SetValue("XBrowser", Client + @"\Capabilities");
        SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
    }

    static dynamic Shortcut(string path) => ((dynamic)Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"))).CreateShortcut(path);
    static string Target(string path) => (string)Shortcut(path).TargetPath;

    static void Link(string path, string folder)
    {
        var s = Shortcut(path);
        s.TargetPath = Path.Combine(folder, "Marevo.exe");
        s.WorkingDirectory = folder;
        s.Description = Marevo.Core.Loc.T("Navegar na internet");
        s.Save();
    }

    /// <summary>O motor de páginas vem no Windows 11 e na maioria dos Windows 10.</summary>
    public static bool HasEngine()
    {
        const string id = @"Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";
        return new[] { @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\", @"HKEY_LOCAL_MACHINE\SOFTWARE\", @"HKEY_CURRENT_USER\Software\" }
            .Any(r => Registry.GetValue(r + id, "pv", null) is string v && v.Length > 0 && v != "0.0.0.0");
    }

    [DllImport("shell32.dll")] static extern void SHChangeNotify(int ev, uint flags, IntPtr a, IntPtr b);
}
