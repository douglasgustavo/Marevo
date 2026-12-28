using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;

namespace Marevo.Core;

/// <summary>O que um programa fez em um minuto.</summary>
public sealed class AppMinute { public double Front { get; set; } public double Cpu { get; set; } public long Memory { get; set; } }

/// <summary>Resumo de um minuto. NaN: não houve leitura.</summary>
public sealed class Minute
{
    public DateTime Time { get; set; }
    public double Seconds { get; set; }
    public double Used { get; set; }      // segundos com alguém no computador
    public double Cpu { get; set; }
    public double Gpu { get; set; }
    public double Memory { get; set; }
    public double Watts { get; set; } = double.NaN;
    public double Down { get; set; }      // bytes no minuto
    public double Up { get; set; }
    public Dictionary<string, double> Heat { get; set; } = new();
    public Dictionary<string, double> Power { get; set; } = new(); // média em watts de cada parte
    public Dictionary<string, AppMinute> Apps { get; set; } = new();
}

/// <summary>Histórico no próprio computador, um arquivo por dia. Só grava com a permissão da pessoa e com o navegador aberto.</summary>
public static class Recorder
{
    const int Days = 90;
    static string Folder => Path.Combine(Data.Folder, "monitor");
    static readonly JsonSerializerOptions json = new() { NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals };
    static readonly object owner = new();
    static readonly object gate = new();
    static Minute current;
    static readonly Dictionary<string, (double Sum, double Weight)> sums = new();
    static readonly Dictionary<string, DateTime> warned = new();

    public static void Start()
    {
        if (!Data.Settings.RecordMonitor) { Stop(); return; }
        try
        {
            Directory.CreateDirectory(Folder);
            foreach (var f in Directory.GetFiles(Folder, "????-??-??.jsonl"))
                if (Day(f) is { } d && d < DateTime.Today.AddDays(-Days)) File.Delete(f);
        }
        catch (Exception ex) { Data.Log(ex); }
        Monitor.Watch(owner, () => true, () => { }, true);
    }

    public static void Stop() { Monitor.Leave(owner); Flush(); }

    public static void Enable(bool on) { Data.Settings.RecordMonitor = on; Data.Save(false); Start(); }

    static DateTime? Day(string file) => DateTime.TryParseExact(Path.GetFileNameWithoutExtension(file), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    /// <summary>Soma uma leitura ao minuto em andamento.</summary>
    public static void Add(Reading r, double seconds, string front)
    {
        Warn(r);
        if (!Data.Settings.RecordMonitor) return;
        seconds = Math.Clamp(seconds, 0, 10);
        var now = DateTime.Now;
        var minute = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0);
        if (current != null && current.Time != minute) Flush();
        lock (gate)
        {
            current ??= new Minute { Time = minute };
            current.Seconds += seconds;
            current.Down += r.Down * seconds;
            current.Up += r.Up * seconds;
            void Sum(string key, double v) { if (!double.IsNaN(v)) { var s = sums.GetValueOrDefault(key); sums[key] = (s.Sum + v * seconds, s.Weight + seconds); } }
            Sum("cpu", r.Cpu); Sum("gpu", r.Gpu); Sum("memory", 100.0 * r.Memory / Math.Max(1, r.MemoryTotal)); Sum("watts", r.Watts);
            foreach (var t in r.Heats) Sum("heat:" + t.Id, t.Value);
            foreach (var d in r.Power) Sum("power:" + d.Key, d.Watts);
            if (front != null) { current.Used += seconds; App(front).Front += seconds; }
            foreach (var u in r.Computer.Where(u => u.Cpu >= 1)) { var a = App(u.Name); a.Cpu += u.Cpu * seconds; a.Memory = Math.Max(a.Memory, u.Memory); }
        }
        static AppMinute App(string name) => current.Apps.TryGetValue(name, out var a) ? a : current.Apps[name] = new();
    }

    public static void Flush()
    {
        Minute done;
        lock (gate)
        {
            if (current == null) return;
            done = current;
            double Mean(string key) => sums.TryGetValue(key, out var s) && s.Weight > 0 ? Math.Round(s.Sum / s.Weight, 2) : double.NaN;
            (done.Cpu, done.Gpu, done.Memory, done.Watts) = (Mean("cpu"), Mean("gpu"), Mean("memory"), Mean("watts"));
            foreach (var k in sums.Keys.Where(k => k.StartsWith("heat:"))) done.Heat[k[5..]] = Mean(k);
            foreach (var k in sums.Keys.Where(k => k.StartsWith("power:"))) done.Power[k[6..]] = Mean(k);
            foreach (var a in done.Apps.Values) a.Cpu = Math.Round(a.Cpu, 1);
            current = null;
            sums.Clear();
        }
        if (!Data.Settings.RecordMonitor || done.Seconds < 1) return;
        try { Directory.CreateDirectory(Folder); File.AppendAllText(Path.Combine(Folder, done.Time.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".jsonl"), JsonSerializer.Serialize(done, json) + "\n"); }
        catch (Exception ex) { Data.Log(ex); }
    }

    /// <summary>Minutos gravados desde um momento, do mais antigo ao mais novo.</summary>
    public static Task<List<Minute>> LoadAsync(DateTime from) => Task.Run(() =>
    {
        var list = new List<Minute>();
        if (!Directory.Exists(Folder)) return list;
        foreach (var f in Directory.GetFiles(Folder, "????-??-??.jsonl").Where(f => Day(f) >= from.Date).Order())
            foreach (var line in ReadLines(f))
                try { if (JsonSerializer.Deserialize<Minute>(line, json) is { } m && m.Time >= from) list.Add(m); }
                catch (JsonException) { /* linha cortada por queda de energia */ }
        return list;
    });

    static string[] ReadLines(string file) { try { return File.ReadAllLines(file); } catch (IOException) { return Array.Empty<string>(); } }

    /// <summary>Médias em intervalos iguais até agora. Intervalo sem gravação fica NaN.</summary>
    public static double[] Series(List<Minute> data, DateTime from, int count, Func<Minute, double> pick)
    {
        var step = (DateTime.Now - from).TotalMinutes / count;
        var sum = new double[count];
        var weight = new int[count];
        foreach (var m in data)
        {
            var i = (int)((m.Time - from).TotalMinutes / step);
            var v = pick(m);
            if (i < 0 || i >= count || double.IsNaN(v)) continue;
            sum[i] += v; weight[i]++;
        }
        return sum.Select((s, i) => weight[i] == 0 ? double.NaN : s / weight[i]).ToArray();
    }

    /// <summary>Watts de um minuto. Registros antigos só têm o processador.</summary>
    public static double Watts(Minute m) => m.Power.Count > 0 ? m.Power.Values.Sum() : m.Watts;

    /// <summary>Quilowatts-hora de cada parte.</summary>
    public static Dictionary<string, double> Kwh(IEnumerable<Minute> data)
    {
        var sum = new Dictionary<string, double>();
        foreach (var m in data)
        {
            if (m.Power.Count == 0 && !double.IsNaN(m.Watts)) sum["cpu"] = sum.GetValueOrDefault("cpu") + m.Watts * m.Seconds / 3.6e6;
            foreach (var (k, w) in m.Power) if (!double.IsNaN(w)) sum[k] = sum.GetValueOrDefault(k) + w * m.Seconds / 3.6e6;
        }
        return sum;
    }

    public static void Clear()
    {
        lock (gate) { current = null; sums.Clear(); }
        if (Directory.Exists(Folder)) foreach (var f in Directory.GetFiles(Folder, "????-??-??.jsonl")) File.Delete(f);
    }

    public static string Csv(List<Minute> data)
    {
        var pt = CultureInfo.GetCultureInfo("pt-BR");
        var heats = data.SelectMany(m => m.Heat.Keys).Distinct().Order().ToList();
        string N(double v) => double.IsNaN(v) ? "" : v.ToString("0.##", pt);
        var b = new StringBuilder("Horário;Processador %;Placa de vídeo %;Memória %;Processador W;Computador W;Baixado MB;Enviado MB" + string.Concat(heats.Select(h => ";" + h + " °C")) + ";Programa na frente\r\n");
        foreach (var m in data)
        {
            var app = m.Apps.Where(a => a.Value.Front > 0).OrderByDescending(a => a.Value.Front).Select(a => a.Key).FirstOrDefault() ?? "";
            if (app.Length > 0 && "=+-@".Contains(app[0])) app = "'" + app; // planilha não deve ler um nome como fórmula
            b.Append(pt, $"{m.Time:dd/MM/yyyy HH:mm};{N(m.Cpu)};{N(m.Gpu)};{N(m.Memory)};{N(m.Watts)};{N(Watts(m))};{N(m.Down / 1048576)};{N(m.Up / 1048576)}");
            foreach (var h in heats) b.Append(';').Append(N(m.Heat.GetValueOrDefault(h, double.NaN)));
            b.Append(";\"").Append(app.Replace("\"", "\"\"")).Append("\"\r\n");
        }
        return b.ToString();
    }

    // ---------- Avisos ----------

    static void Warn(Reading r)
    {
        foreach (var t in r.Heats.Where(t => t.Value >= t.Hot)) Tell(t.Id, $"{t.Name} está muito quente: {t.Value:0} °C.");
        foreach (var d in Sensors.Disks().Where(d => d.Healthy == false)) Tell("health" + d.Number, $"O disco {d.Name} avisa que pode falhar. Faça uma cópia dos seus arquivos.");
        if (warned.TryGetValue("space", out var at) && DateTime.Now - at < TimeSpan.FromHours(1)) return;
        warned["space"] = DateTime.Now;
        foreach (var d in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady && d.TotalFreeSpace < d.TotalSize * .05))
            Tell("space" + d.Name, $"O disco {d.Name[..2]} está quase cheio: restam {d.TotalFreeSpace >> 30} GB.");
    }

    static void Tell(string key, string text)
    {
        if (warned.TryGetValue(key, out var at) && DateTime.Now - at < TimeSpan.FromHours(3)) return;
        warned[key] = DateTime.Now;
        var windows = Application.Current.Windows.OfType<BrowserWindow>().ToList();
        (windows.FirstOrDefault(w => w.IsActive) ?? windows.FirstOrDefault())?.Notify(text);
    }

    // ---------- Quem está na frente ----------

    /// <summary>Processo da janela em uso; zero se ninguém mexe no computador há 5 minutos.</summary>
    public static int FrontProcess()
    {
        var last = new LastInput { Size = 8 };
        if (GetLastInputInfo(ref last) && unchecked((uint)Environment.TickCount - last.Time) > 300_000) return 0;
        GetWindowThreadProcessId(GetForegroundWindow(), out var pid);
        return pid;
    }

    [StructLayout(LayoutKind.Sequential)] struct LastInput { public uint Size, Time; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput i);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
}
