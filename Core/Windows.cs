using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Marevo.Core;

public sealed record Problem(DateTime When, string Kind, string Title, string Detail);
public sealed record Session(DateTime Start, DateTime? End, bool Clean, bool Now);
public sealed record Program(string Name, string Version, string Maker);
public sealed record Update(string Name, string Id, string Version, string Available);
public sealed record Driver(string Name, string Version, DateTime? Date, string Maker);
public sealed record Module(string Slot, long Size, int Speed, string Kind, string Maker);
public sealed record Talker(string Name, string Path, int Connections, List<string> Addresses);

/// <summary>Consultas ao Windows que não pedem administrador. Nada roda sozinho: cada tela chama a sua.</summary>
static class WindowsInfo
{
    // ---------- WMI, pelo componente que já vem no Windows ----------

    /// <summary>Os valores são pedidos pelo nome: ler a propriedade direto do objeto falha da segunda consulta em diante.</summary>
    static List<T> Wmi<T>(string query, Func<Func<string, object>, T> pick, string place = @"root\cimv2")
    {
        var list = new List<T>();
        dynamic locator = Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator", true));
        dynamic service = locator.ConnectServer(".", place);
        foreach (dynamic o in service.ExecQuery(query)) list.Add(pick(name => (object)o.Properties_.Item(name, 0).Value is var v and not DBNull ? v : null));
        return list;
    }

    static DateTime? Date(object cim) => cim is string { Length: >= 8 } s && DateTime.TryParseExact(s[..8], "yyyyMMdd", null, System.Globalization.DateTimeStyles.None, out var d) ? d : null;

    /// <summary>Monitores ligados: nome e tamanho que cada um declara.</summary>
    public static Task<List<Display>> DisplaysAsync() => Task.Run(() =>
    {
        const string place = @"root\wmi";
        static string Text(object codes) => codes is Array a ? new string(a.Cast<object>().Select(c => (char)Convert.ToInt32(c)).TakeWhile(c => c != 0).ToArray()).Trim() : "";
        static Dictionary<string, T> Map<T>(List<(string Id, T Value)> all) => all.Where(x => x.Id != null).DistinctBy(x => x.Id).ToDictionary(x => x.Id, x => x.Value);
        var names = Map(Wmi("SELECT InstanceName, UserFriendlyName FROM WmiMonitorID", o => ((string)o("InstanceName"), Text(o("UserFriendlyName"))), place));
        var ports = Map(Wmi("SELECT InstanceName, VideoOutputTechnology FROM WmiMonitorConnectionParams", o => ((string)o("InstanceName"), unchecked((uint)Convert.ToInt64(o("VideoOutputTechnology")))), place));
        return Wmi("SELECT InstanceName, MaxHorizontalImageSize, MaxVerticalImageSize FROM WmiMonitorBasicDisplayParams WHERE Active = TRUE", o =>
        {
            var id = (string)o("InstanceName") ?? "";
            var name = names.GetValueOrDefault(id);
            return new Display(id, string.IsNullOrEmpty(name) ? "Monitor" : name, Convert.ToDouble(o("MaxHorizontalImageSize") ?? 0), Convert.ToDouble(o("MaxVerticalImageSize") ?? 0),
                ports.GetValueOrDefault(id) is 6 or 11 or 13 or 0x80000000);
        }, place);
    });

    static Task<List<Module>> modules;
    public static Task<List<Module>> MemoryAsync() => modules is { IsFaulted: false } ? modules : modules = Task.Run(() => Wmi("SELECT DeviceLocator, Capacity, ConfiguredClockSpeed, SMBIOSMemoryType, Manufacturer FROM Win32_PhysicalMemory", o =>
    {
        int speed = 0; long size = 0;
        try { speed = Convert.ToInt32(o("ConfiguredClockSpeed")); } catch { }
        try { size = Convert.ToInt64(o("Capacity")); } catch { }
        string kind = Convert.ToInt32(o("SMBIOSMemoryType")) switch { 24 => "DDR3", 26 => "DDR4", 34 => "DDR5", 30 or 35 => "LPDDR", _ => "" };
        return new Module((string)o("DeviceLocator") ?? "", size, speed, kind, ((string)o("Manufacturer") ?? "").Trim());
    }));

    public static Task<(string Version, DateTime? Date)> BiosAsync() => Task.Run(() =>
        Wmi("SELECT SMBIOSBIOSVersion, ReleaseDate FROM Win32_BIOS", o => ((string)o("SMBIOSBIOSVersion"), Date(o("ReleaseDate")))).FirstOrDefault());

    public static Task<List<Driver>> DriversAsync() => Task.Run(() =>
        Wmi("SELECT DeviceName, DriverVersion, DriverDate, DriverProviderName FROM Win32_PnPSignedDriver", o =>
            new Driver((string)o("DeviceName"), (string)o("DriverVersion"), Date(o("DriverDate")), (string)o("DriverProviderName") ?? ""))
        .Where(d => d.Name != null && !d.Maker.Contains("Microsoft")).DistinctBy(d => (d.Name, d.Version)).OrderBy(d => d.Maker).ThenBy(d => d.Name).ToList());

    /// <summary>Drivers mais novos no Windows Update. Usa a internet; só a pedido.</summary>
    public static Task<List<string>> NewDriversAsync() => Task.Run(() =>
    {
        dynamic session = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session", true));
        dynamic found = session.CreateUpdateSearcher().Search("IsInstalled=0 and Type='Driver' and IsHidden=0");
        var list = new List<string>();
        foreach (dynamic u in found.Updates) list.Add((string)u.Title);
        return list;
    });

    // ---------- Programas ----------

    public static Task<List<Program>> ProgramsAsync() => Task.Run(() =>
    {
        var list = new List<Program>();
        foreach (var (hive, view) in new[] { (RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.LocalMachine, RegistryView.Registry32), (RegistryHive.CurrentUser, RegistryView.Default) })
        {
            using var root = RegistryKey.OpenBaseKey(hive, view);
            using var all = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
            foreach (var id in all?.GetSubKeyNames() ?? Array.Empty<string>())
                try
                {
                    using var k = all.OpenSubKey(id);
                    if (k.GetValue("DisplayName") is not string { Length: > 0 } name || k.GetValue("SystemComponent") is 1 || k.GetValue("ParentKeyName") != null) continue;
                    list.Add(new(name.Trim(), k.GetValue("DisplayVersion") as string ?? "", k.GetValue("Publisher") as string ?? ""));
                }
                catch (System.Security.SecurityException) { }
        }
        return list.DistinctBy(p => (p.Name, p.Version)).OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    });

    static ProcessStartInfo Winget(params string[] args)
    {
        var s = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\winget.exe"))
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8 };
        foreach (var a in args) s.ArgumentList.Add(a);
        return s;
    }

    static async Task<(int Code, string Text)> RunAsync(ProcessStartInfo info, int minutes)
    {
        using var p = Process.Start(info);
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(minutes));
        try
        {
            var text = await p.StandardOutput.ReadToEndAsync(limit.Token);
            await p.WaitForExitAsync(limit.Token);
            return (p.ExitCode, text);
        }
        catch (OperationCanceledException) { throw new TimeoutException(); }
    }

    /// <summary>Programas com versão nova no catálogo da Microsoft (winget).</summary>
    public static async Task<List<Update>> UpdatesAsync()
    {
        var (_, text) = await RunAsync(Winget("upgrade", "--source", "winget", "--include-unknown", "--disable-interactivity"), 2);
        return Parse(text);
    }

    /// <summary>A tabela do winget muda de idioma, mas as colunas começam sempre sob os títulos.</summary>
    internal static List<Update> Parse(string text)
    {
        var lines = text.Split('\n').Select(l => l.TrimEnd('\r')).Select(l => l[(l.LastIndexOf('\r') + 1)..]).ToList();
        var list = new List<Update>();
        var rule = lines.FindIndex(l => l.Length > 20 && l.All(c => c == '-'));
        if (rule < 1) return list;
        var starts = Regex.Matches(lines[rule - 1], @"\S+").Select(m => m.Index).ToArray();
        if (starts.Length < 4) return list;
        string Part(string l, int i) => l.Length <= starts[i] ? "" : (i + 1 < starts.Length && l.Length > starts[i + 1] ? l[starts[i]..starts[i + 1]] : l[starts[i]..]).Trim();
        foreach (var l in lines.Skip(rule + 1))
        {
            if (l.Length <= starts[3]) break; // fim da tabela: "N atualizações disponíveis"
            var u = new Update(Part(l, 0), Part(l, 1), Part(l, 2), Part(l, 3));
            if (u.Id.Length > 0 && !u.Id.Contains(' ') && u.Available.Length > 0) list.Add(u);
        }
        return list;
    }

    /// <summary>Atualiza um programa. O Windows pede a permissão quando o instalador precisa.</summary>
    public static async Task<bool> UpgradeAsync(Update u)
    {
        if (u.Id.Contains('…')) return false;
        var (code, _) = await RunAsync(Winget("upgrade", "--id", u.Id, "--exact", "--source", "winget", "--silent", "--disable-interactivity"), 30);
        return code == 0;
    }

    // ---------- Problemas e vezes que o computador ficou ligado ----------

    static List<T> Events<T>(string log, string filter, int days, Func<EventRecord, T> pick)
    {
        var list = new List<T>();
        var ms = (long)days * 86400000;
        using var reader = new EventLogReader(new EventLogQuery(log, PathType.LogName, $"*[System[({filter}) and TimeCreated[timediff(@SystemTime) <= {ms}]]]") { ReverseDirection = true });
        for (var i = 0; i < 1000 && reader.ReadEvent() is { } e; i++) using (e) if (e.TimeCreated != null) list.Add(pick(e));
        return list;
    }

    static string Prop(EventRecord e, int i) => e.Properties.Count > i ? e.Properties[i].Value?.ToString() ?? "" : "";

    public static Task<List<Problem>> ProblemsAsync(int days) => Task.Run(() =>
    {
        var list = new List<Problem>();
        void Read(string log, string filter, Func<EventRecord, Problem> pick) { try { list.AddRange(Events(log, filter, days, pick)); } catch (EventLogException ex) { Data.Log(ex); } }
        Read("System", "Provider[@Name='Microsoft-Windows-Kernel-Power'] and EventID=41", e => new(e.TimeCreated.Value, "off", "O computador desligou sem encerrar o Windows",
            Prop(e, 0) is { Length: > 1 } code && code != "0" ? "Código " + code : "Queda de energia, botão segurado ou travamento. O Windows não diz qual."));
        Read("System", "Provider[@Name='Microsoft-Windows-WER-SystemErrorReporting'] and EventID=1001", e => new(e.TimeCreated.Value, "blue", "Tela azul", Prop(e, 0)));
        Read("System", "Provider[@Name='disk'] and (EventID=7 or EventID=11 or EventID=51 or EventID=153)", e => new(e.TimeCreated.Value, "disk", "Erro ao ler ou gravar em um disco", Prop(e, 0)));
        Read("System", "Provider[@Name='Microsoft-Windows-WHEA-Logger'] and (Level=1 or Level=2 or Level=3)", e => new(e.TimeCreated.Value, "hardware", "Erro informado por uma peça", "Registro WHEA " + e.Id));
        Read("Application", "Provider[@Name='Application Error'] and EventID=1000", e => new(e.TimeCreated.Value, "app", Prop(e, 0) + " fechou sozinho", "Módulo " + Prop(e, 3)));
        Read("Application", "Provider[@Name='Application Hang'] and EventID=1002", e => new(e.TimeCreated.Value, "app", Prop(e, 0) + " parou de responder", ""));
        return list.OrderByDescending(p => p.When).ToList();
    });

    public static Task<List<Session>> SessionsAsync(int days) => Task.Run(() =>
    {
        var marks = Events("System", "Provider[@Name='Microsoft-Windows-Kernel-General'] and (EventID=12 or EventID=13)", days, e => (When: e.TimeCreated.Value, Start: e.Id == 12)).OrderBy(m => m.When).ToList();
        var list = new List<Session>();
        for (var i = 0; i < marks.Count; i++)
        {
            if (!marks[i].Start) continue;
            var ended = i + 1 < marks.Count && !marks[i + 1].Start;
            var now = !marks.Skip(i + 1).Any();
            list.Add(new(marks[i].When, ended ? marks[i + 1].When : null, ended, now));
        }
        list.Reverse();
        return list;
    });

    // ---------- Internet por programa ----------

    /// <summary>Programas com conexões abertas neste instante.</summary>
    public static List<Talker> Talkers()
    {
        var found = new List<(int Pid, string To)>();
        foreach (var family in new[] { 2, 23 })
        {
            int size = 0;
            GetExtendedTcpTable(IntPtr.Zero, ref size, false, family, 5, 0);
            if (size == 0) continue;
            size += 8192;
            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                if (GetExtendedTcpTable(buffer, ref size, false, family, 5, 0) != 0) continue;
                int count = Marshal.ReadInt32(buffer), row = family == 2 ? 24 : 56;
                for (var i = 0; i < count; i++)
                {
                    var p = buffer + 4 + i * row;
                    var state = Marshal.ReadInt32(p, family == 2 ? 0 : 48);
                    if (state != 5) continue; // só conexões estabelecidas
                    IPAddress to;
                    if (family == 2) to = new IPAddress((uint)Marshal.ReadInt32(p, 12));
                    else { var b = new byte[16]; Marshal.Copy(p + 24, b, 0, 16); to = new IPAddress(b); if (to.IsIPv4MappedToIPv6) to = to.MapToIPv4(); }
                    if (!IPAddress.IsLoopback(to)) found.Add((Marshal.ReadInt32(p, family == 2 ? 20 : 52), to.ToString()));
                }
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
        return found.Select(f => (Who: Monitor.Describe(f.Pid), f.To)).GroupBy(f => f.Who.Name)
            .Select(g => new Talker(g.Key, g.Select(x => x.Who.Path).FirstOrDefault(p => p != null), g.Count(), g.Select(x => x.To).Distinct().Order().ToList()))
            .OrderByDescending(t => t.Connections).ThenBy(t => t.Name).ToList();
    }

    // ---------- Bloqueio pelo Firewall do Windows (como no Lastro: grupo próprio, sempre visível no Windows) ----------

    const string RuleGroup = "XBrowser";

    public static HashSet<string> Blocked()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            dynamic policy = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2", true));
            foreach (dynamic r in policy.Rules)
                if ((string)r.Grouping == RuleGroup && (bool)r.Enabled && (int)r.Action == 0 && (string)r.ApplicationName is { Length: > 0 } path) set.Add(Environment.ExpandEnvironmentVariables(path));
        }
        catch (Exception ex) { Data.Log(ex); }
        return set;
    }

    /// <summary>Partes do Windows e a proteção contra vírus ficam de fora: sem internet elas perdem as atualizações.</summary>
    public static bool CanBlock(string path) => path != null && Path.IsPathFullyQualified(path) && !path.StartsWith(@"\\") && path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
        && !path.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows) + @"\", StringComparison.OrdinalIgnoreCase) && !path.Contains("Windows Defender", StringComparison.OrdinalIgnoreCase)
        && !path.Equals(Environment.ProcessPath, StringComparison.OrdinalIgnoreCase) && !path.Contains("EdgeWebView", StringComparison.OrdinalIgnoreCase);

    /// <summary>Cria ou tira a regra. O Windows pergunta antes; devolve falso se nada mudou.</summary>
    public static async Task<bool> BlockAsync(string path, bool block)
    {
        if (block && !CanBlock(path)) return false;
        // O caminho vai codificado, para nada nele ser lido como comando.
        var script = $$"""
            $ErrorActionPreference='Stop'
            $p=[Text.Encoding]::Unicode.GetString([Convert]::FromBase64String('{{Convert.ToBase64String(Encoding.Unicode.GetBytes(path))}}'))
            Get-NetFirewallRule -Group '{{RuleGroup}}' -ErrorAction SilentlyContinue | Where-Object { ($_ | Get-NetFirewallApplicationFilter).Program -eq $p } | Remove-NetFirewallRule
            if ({{(block ? "$true" : "$false")}}) { foreach ($d in 'Outbound','Inbound') { New-NetFirewallRule -DisplayName ('Marevo: bloqueio de ' + [IO.Path]::GetFileName($p)) -Group '{{RuleGroup}}' -Program $p -Direction $d -Action Block -Profile Any | Out-Null } }
            """;
        try
        {
            using var x = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                "-NoProfile -NonInteractive -WindowStyle Hidden -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(script))) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden });
            await x.WaitForExitAsync().WaitAsync(TimeSpan.FromMinutes(2));
        }
        catch (System.ComponentModel.Win32Exception) { return false; } // a pessoa respondeu Não
        catch (TimeoutException) { return false; }
        return await Task.Run(() => Blocked().Contains(path)) == block;
    }

    [DllImport("iphlpapi.dll")] static extern int GetExtendedTcpTable(IntPtr table, ref int size, bool order, int family, int kind, int reserved);
}
