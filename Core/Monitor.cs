using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;

namespace Marevo.Core;

/// <summary>Uma linha da lista: parte do navegador (com a aba, se houver) ou um programa do computador.</summary>
public sealed class Usage
{
    public string Id, Name, Detail, Glyph;
    public ImageSource Icon;
    public BrowserTab Tab;
    public double Cpu, Gpu;      // % do computador inteiro
    public long Memory;          // bytes só deste processo
    public int Processes, Threads, Pid;
    public double Read, Write;   // bytes de arquivos desde que o programa abriu
}

/// <summary>Leitura de um instante. NaN: o computador não informa essa medida.</summary>
public sealed class Reading
{
    public double[] Cores = Array.Empty<double>(), Clocks = Array.Empty<double>(); // %, GHz
    public double Cpu, Gpu = double.NaN, Down, Up, DiskRead, DiskWrite;
    public double Watts = double.NaN, Heat = double.NaN, Fps = double.NaN, VideoFps = double.NaN;
    public int Dropped;
    public long Memory, MemoryTotal, GpuMemory;
    public List<Sensor> Heats = new();
    public List<Fan> Fans = new();
    public double GpuFan = double.NaN, GpuPower = double.NaN;
    public double GpuClock = double.NaN, GpuMemoryClock = double.NaN, GpuVolts = double.NaN;
    public double Clock => Clocks.Length == 0 ? double.NaN : Clocks.Average();
    public List<(string Name, double Value)> Volts = new();
    public Dictionary<int, (double Busy, double Read, double Write)> Disks = new();
    public Battery Battery;
    public List<Draw> Power = new();
    public double OwnCpu, OwnGpu;
    public long OwnMemory;
    public int ProcessCount, ThreadCount;
    public Dictionary<string, double> Engines = new();
    public List<Usage> Browser = new(), Computer = new();
}

/// <summary>Mede o computador uma vez por segundo, e só enquanto alguém está olhando.</summary>
public static class Monitor
{
    public const int Span = 120;   // leituras no gráfico do painel
    const int Kept = 600;          // leituras guardadas, para os gráficos largos
    public static int Hertz => hertz == int.MaxValue ? 60 : hertz;
    public static Reading Now { get; private set; } = new();
    public static readonly Dictionary<string, Queue<double>> History = new();
    static readonly List<(object Owner, Func<bool> Watching, Action Update, bool Quiet)> viewers = new();
    static DispatcherTimer timer;
    static Pdh pdh;
    static bool busy;
    static int hertz = int.MaxValue;
    static DateTime last;
    static double baseClock;

    /// <param name="quiet">Gravação em segundo plano: uma leitura a cada 5 segundos basta e as páginas não são medidas.</param>
    public static void Watch(object owner, Func<bool> watching, Action update, bool quiet = false)
    {
        Leave(owner);
        viewers.Add((owner, watching, update, quiet));
        if (timer == null)
        {
            timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (_, _) => _ = TickAsync();
        }
        if (timer.IsEnabled) return;
        timer.Start();
        _ = TickAsync();
    }

    public static void Leave(object owner)
    {
        viewers.RemoveAll(v => v.Owner == owner);
        if (viewers.Count > 0) return;
        timer?.Stop();
    }

    static async Task TickAsync()
    {
        if (busy || !viewers.Any(v => v.Watching())) return;
        var quiet = viewers.All(v => v.Quiet || !v.Watching());
        if (quiet && DateTime.Now - last < TimeSpan.FromSeconds(4.5)) return;
        busy = true;
        if (hertz == int.MaxValue) hertz = Math.Max(30, (await Machine.ReadAsync()).Hertz);
        try
        {
            var engine = await EngineProcessesAsync();
            var frames = quiet ? (double.NaN, double.NaN, 0) : await FramesAsync();
            var before = last;
            var r = await Task.Run(() => Collect(engine));
            // Ao mudar de tamanho o motor desenha quadros extras, que a tela não chega a mostrar.
            (r.Fps, r.VideoFps, r.Dropped) = (Math.Min(frames.Item1, hertz), frames.Item2, frames.Item3);
            Now = r;
            Energy.Add(r.Power, before == default ? 0 : (last - before).TotalSeconds);
            var front = Recorder.FrontProcess();
            Recorder.Add(r, before == default ? 1 : (last - before).TotalSeconds, front == 0 ? null : engine.Any(e => e.Pid == front) ? "Marevo" : Describe(front).Name);
            if (quiet) { foreach (var v in viewers.ToList()) if (v.Watching()) v.Update(); return; }
            foreach (var t in r.Heats) Remember("heat:" + t.Id, t.Value);
            Remember("fan", r.GpuFan);
            Remember("cpu", r.Cpu); Remember("gpu", r.Gpu); Remember("memory", r.MemoryTotal > 0 ? 100.0 * r.Memory / r.MemoryTotal : double.NaN);
            Remember("own", r.OwnMemory / 1048576.0); Remember("fps", r.Fps); Remember("down", r.Down); Remember("up", r.Up);
            Remember("watts", r.Watts); Remember("read", r.DiskRead); Remember("write", r.DiskWrite); Remember("vram", r.GpuMemory / 1048576.0);
            Remember("ghz", r.Clock); Remember("gpu-clock", r.GpuClock); Remember("gpu-memory", r.GpuMemoryClock); Remember("gpu-volts", r.GpuVolts);
            Remember("gpu-watts", r.Power.FirstOrDefault(d => d.Key == "gpu")?.Watts ?? double.NaN); Remember("power", r.Power.Sum(d => d.Watts));
            foreach (var (name, v) in r.Volts) Remember("volts:" + name, v);
            foreach (var (n, d) in r.Disks) { Remember("busy" + n, d.Busy); Remember("read" + n, d.Read); Remember("write" + n, d.Write); }
            if (r.Battery is { } b) { Remember("battery", b.Percent); Remember("battery-watts", b.Watts); }
            foreach (var v in viewers.ToList()) if (v.Watching()) v.Update();
        }
        catch (Exception ex) { Data.Log(ex); }
        finally { busy = false; }
    }

    static void Remember(string key, double value)
    {
        if (!History.TryGetValue(key, out var q)) History[key] = q = new();
        q.Enqueue(value);
        while (q.Count > Kept) q.Dequeue();
    }

    // ---------- Navegador ----------

    sealed record Part(int Pid, string Kind, string Name, string Detail, BrowserTab Tab, ImageSource Icon);

    static IEnumerable<BrowserWindow> Windows => Application.Current.Windows.OfType<BrowserWindow>();

    /// <summary>Liga cada processo do motor às abas que ele desenha.</summary>
    static async Task<List<Part>> EngineProcessesAsync()
    {
        var parts = new List<Part> { new(Environment.ProcessId, "app", "Marevo", "Janela, menus e este monitor", null, null) };
        if (Engine.Environment == null) return parts;
        var tabs = Windows.SelectMany(w => w.Tabs).Where(t => t.Core != null).ToList();
        var byFrame = new Dictionary<uint, BrowserTab>();
        foreach (var t in tabs) byFrame[t.Core.FrameId] = t;
        // Sem nenhuma página aberta o motor desliga e a consulta falha: o monitor segue com o resto.
        IReadOnlyList<CoreWebView2ProcessExtendedInfo> running;
        try { running = await Engine.Environment.GetProcessExtendedInfosAsync(); }
        catch (Exception e) when (e is System.IO.IOException or System.Runtime.InteropServices.COMException or InvalidOperationException) { return parts; }
        foreach (var x in running)
        {
            var pid = x.ProcessInfo.ProcessId;
            if (x.ProcessInfo.Kind != CoreWebView2ProcessKind.Renderer)
            {
                var (name, detail) = x.ProcessInfo.Kind switch
                {
                    CoreWebView2ProcessKind.Browser => ("Motor de páginas", "Coordena abas e extensões"),
                    CoreWebView2ProcessKind.Gpu => ("Desenho da tela", "Páginas e vídeo na placa de vídeo"),
                    _ => ("Rede, áudio e serviços", "Serviços do motor"),
                };
                parts.Add(new(pid, x.ProcessInfo.Kind.ToString(), name, detail, null, null));
                continue;
            }
            var mains = new List<BrowserTab>();
            string inner = null;
            foreach (var f in x.AssociatedFrameInfos)
            {
                if (byFrame.TryGetValue(f.FrameId, out var t)) { if (!mains.Contains(t)) mains.Add(t); }
                else if (Engine.Host(f.Source) is { Length: > 0 } h) inner ??= h;
            }
            if (mains.Count > 0)
                parts.Add(new(pid, "tab", mains[0].Title + (mains.Count > 1 ? $" +{mains.Count - 1}" : ""),
                    mains.Count > 1 ? "Mesmo processo: " + string.Join(", ", mains.Select(m => m.Title)) : mains[0].IsStart ? "Página inicial" : mains[0].Host, mains[0], mains[0].Icon));
            else parts.Add(new(pid, "frame", inner ?? "Reserva e extensões", inner != null ? "Conteúdo embutido em uma página" : "Processos sem página visível", null, null));
        }
        return parts;
    }

    const string FrameScript = """
        (()=>{const k=Symbol.for('xb.frames'),n=performance.now();let s=window[k];
        if(!s||n-s.seen>3000){s={c:0,seen:n,on:1};Object.defineProperty(window,k,{value:s,configurable:true});
        const f=t=>{s.c++;if(t-s.seen<3000)requestAnimationFrame(f)};requestAnimationFrame(f);s.t=n}
        const r=s.c/Math.max(1,n-s.t)*1000,ready=n-s.t>400;s.c=0;s.t=n;s.seen=n;let d=0,v=-1;
        const m=[...document.querySelectorAll('video')].filter(x=>!x.paused&&x.getVideoPlaybackQuality).sort((a,b)=>b.clientWidth-a.clientWidth)[0];
        if(m){const q=m.getVideoPlaybackQuality();d=q.droppedVideoFrames;if(s.m===m)v=(q.totalVideoFrames-s.f)/Math.max(1,n-s.vt)*1000;s.m=m;s.f=q.totalVideoFrames;s.vt=n}
        return [ready?r:-1,v,d].map(x=>Math.round(x)).join(' ')})()
        """;

    /// <summary>Quadros por segundo da página visível. Sem página à vista, não há o que medir.</summary>
    static async Task<(double, double, int)> FramesAsync()
    {
        var tab = Windows.Where(w => w.IsVisible && w.WindowState != WindowState.Minimized).OrderByDescending(w => w.IsActive)
            .Select(w => w.Current).FirstOrDefault(t => t?.Core != null && t.Face.IsVisible && !t.Sleeping && !t.Loading);
        if (tab == null) return (double.NaN, double.NaN, 0);
        try
        {
            var script = tab.Core.ExecuteScriptAsync(FrameScript);
            if (await Task.WhenAny(script, Task.Delay(300)) != script) return (double.NaN, double.NaN, 0); // página ocupada
            var p = (await script).Trim('"').Split(' ');
            if (p.Length != 3) return (double.NaN, double.NaN, 0);
            double N(string s) => double.TryParse(s, CultureInfo.InvariantCulture, out var v) && v >= 0 ? v : double.NaN;
            return (N(p[0]), N(p[1]), double.IsNaN(N(p[2])) ? 0 : (int)N(p[2]));
        }
        catch { return (double.NaN, double.NaN, 0); } // aba fechada no meio da leitura
    }

    // ---------- Computador ----------

    static Reading Collect(List<Part> engine)
    {
        if (pdh == null)
        {
            pdh = new Pdh();
            pdh.Add("busy", @"\Processor Information(*)\% Processor Time");
            pdh.Add("speed", @"\Processor Information(*)\% Processor Performance");
            pdh.Add("gpu", @"\GPU Engine(*)\Utilization Percentage");
            pdh.Add("vram", @"\GPU Adapter Memory(*)\Dedicated Usage");
            pdh.Add("down", @"\Network Interface(*)\Bytes Received/sec");
            pdh.Add("up", @"\Network Interface(*)\Bytes Sent/sec");
            pdh.Add("read", @"\PhysicalDisk(*)\Disk Read Bytes/sec");
            pdh.Add("write", @"\PhysicalDisk(*)\Disk Write Bytes/sec");
            pdh.Add("idle", @"\PhysicalDisk(*)\% Idle Time");
            pdh.Add("power", @"\Energy Meter(*)\Power");
            pdh.Add("heat", @"\Thermal Zone Information(*)\Temperature");
            baseClock = (Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "~MHz", 0) as int? ?? 0) / 1000.0;
            pdh.Collect();
            Thread.Sleep(250); // uma taxa precisa de duas leituras
        }
        else if (DateTime.Now - last > TimeSpan.FromSeconds(12)) { pdh.Collect(); before.Clear(); Processes(out _); Thread.Sleep(250); } // depois de uma pausa
        last = DateTime.Now;
        pdh.Collect();
        var r = new Reading();
        var busy = Cores("busy");
        r.Cores = busy.Select(v => Math.Clamp(v, 0, 100)).ToArray();
        r.Clocks = Cores("speed").Select(v => v / 100 * baseClock).ToArray();
        r.Cpu = r.Cores.DefaultIfEmpty().Average();

        var gpuBy = new Dictionary<int, Dictionary<string, double>>();
        var gpu = pdh.Read("gpu");
        foreach (var (name, value) in gpu)
        {
            var bits = name.Split('_');
            var at = name.IndexOf("engtype_", StringComparison.Ordinal);
            if (at < 0 || bits.Length < 2 || !int.TryParse(bits[1], out var pid)) continue;
            var type = name[(at + 8)..];
            r.Engines[type] = r.Engines.GetValueOrDefault(type) + value;
            if (!gpuBy.TryGetValue(pid, out var own)) gpuBy[pid] = own = new();
            own[type] = own.GetValueOrDefault(type) + value;
        }
        if (gpu.Count > 0) r.Gpu = Math.Clamp(r.Engines.Values.DefaultIfEmpty().Max(), 0, 100);
        double GpuOf(int pid) => gpuBy.TryGetValue(pid, out var own) ? Math.Min(100, own.Values.Max()) : 0;
        r.GpuMemory = (long)pdh.Read("vram").Select(x => x.Value).DefaultIfEmpty().Max();
        // Adaptadores virtuais repetem o tráfego do real: vale o maior.
        r.Down = pdh.Read("down").Select(x => x.Value).DefaultIfEmpty().Max();
        r.Up = pdh.Read("up").Select(x => x.Value).DefaultIfEmpty().Max();
        foreach (var (key, name, value) in new[] { "read", "write", "idle" }.SelectMany(k => pdh.Read(k).Select(x => (k, x.Name, x.Value))))
        {
            if (name == "_Total") { if (key == "read") r.DiskRead = value; else if (key == "write") r.DiskWrite = value; continue; }
            if (!int.TryParse(name.Split(' ')[0], out var n)) continue; // "0 C:"
            var d = r.Disks.GetValueOrDefault(n);
            r.Disks[n] = key == "read" ? d with { Read = value } : key == "write" ? d with { Write = value } : d with { Busy = Math.Clamp(100 - value, 0, 100) };
        }
        var power = pdh.Read("power").Where(x => x.Name.EndsWith("_PKG")).ToList();
        if (power.Count > 0 && power.Sum(x => x.Value) is > 0 and var mw) r.Watts = mw / 1000;
        var heat = pdh.Read("heat").Select(x => x.Value - 273.15).Where(v => v is > 5 and < 120).ToList();
        r.Heats = Sensors.Read();
        r.Fans = Reader.Fans;
        (r.GpuFan, r.GpuPower) = (Sensors.GpuFan, Sensors.GpuPower);
        (r.GpuClock, r.GpuMemoryClock, r.GpuVolts, r.Volts) = (Sensors.GpuClock, Sensors.GpuMemoryClock, Sensors.GpuVolts, Reader.Volts);
        r.Battery = Battery.Read();
        if (r.Heats.Count > 0) r.Heat = r.Heats.Max(t => t.Value); else if (heat.Count > 0) r.Heat = heat.Max();

        var m = new MemoryStatus { Length = 64 };
        GlobalMemoryStatusEx(ref m);
        r.MemoryTotal = (long)m.Total;
        r.Memory = (long)(m.Total - m.Free);
        r.Power = Energy.Of(r);

        var all = Processes(out var seconds);
        r.ProcessCount = all.Count;
        r.ThreadCount = all.Values.Sum(p => p.Threads);
        double CpuOf(Raw p) => seconds > 0 ? Math.Clamp(p.Delta / 1e7 / seconds / Environment.ProcessorCount * 100, 0, 100) : 0;

        var ours = new HashSet<int>(engine.Select(e => e.Pid));
        foreach (var g in engine.Where(e => all.ContainsKey(e.Pid)).GroupBy(e => e.Kind is "tab" ? e.Pid.ToString() : e.Kind == "frame" ? e.Name : e.Kind))
        {
            var first = g.First();
            r.Browser.Add(new Usage
            {
                Id = g.Key, Name = first.Name, Detail = first.Detail, Tab = first.Tab, Icon = first.Icon, Pid = first.Pid,
                Glyph = first.Kind switch { "tab" or "frame" => UI.Ui.Globe, "app" => UI.Ui.Frame, "Gpu" => UI.Ui.Layers, "Browser" => UI.Ui.Gear, _ => UI.Ui.Sound },
                Cpu = g.Sum(e => CpuOf(all[e.Pid])), Gpu = g.Sum(e => GpuOf(e.Pid)), Memory = g.Sum(e => all[e.Pid].Memory),
                Processes = g.Count(), Threads = g.Sum(e => all[e.Pid].Threads),
            });
        }
        r.OwnCpu = r.Browser.Sum(b => b.Cpu);
        r.OwnGpu = Math.Min(100, r.Browser.Sum(b => b.Gpu));
        r.OwnMemory = r.Browser.Sum(b => b.Memory);

        foreach (var g in all.Values.Where(p => p.Pid != 0).GroupBy(p => ours.Contains(p.Pid) ? "Marevo" : p.Name, StringComparer.OrdinalIgnoreCase))
        {
            var u = new Usage { Id = g.Key, Cpu = g.Sum(CpuOf), Memory = g.Sum(p => p.Memory), Gpu = g.Sum(p => GpuOf(p.Pid)), Processes = g.Count(), Threads = g.Sum(p => p.Threads), Pid = g.First().Pid, Glyph = UI.Ui.Gear, Read = g.Sum(p => (double)p.Read), Write = g.Sum(p => (double)p.Write) };
            r.Computer.Add(u);
        }
        // Nome e ícone só para o que pode aparecer na lista.
        foreach (var u in r.Computer.OrderByDescending(u => u.Cpu).Take(30).Concat(r.Computer.OrderByDescending(u => u.Memory).Take(30)).Concat(r.Computer.OrderByDescending(u => u.Read + u.Write).Take(10)).Distinct())
            lock (identities) (u.Name, u.Icon) = Identity(u.Id, u.Id == "Marevo" ? Environment.ProcessId : u.Pid);
        foreach (var u in r.Computer) { u.Name ??= u.Id; u.Detail = UI.Ui.Count(u.Processes, "processo", "processos"); }
        return r;
    }

    /// <summary>Valores por núcleo na ordem "grupo,núcleo", sem os totais.</summary>
    static double[] Cores(string key) => pdh.Read(key).Where(x => !x.Name.Contains("_Total"))
        .Select(x => (Part: x.Name.Split(','), x.Value)).Where(x => x.Part.Length == 2 && int.TryParse(x.Part[1], out _))
        .OrderBy(x => x.Part[0]).ThenBy(x => int.Parse(x.Part[1])).Select(x => x.Value).ToArray();

    static readonly Dictionary<int, (string Name, string Path, DateTime At)> described = new();

    /// <summary>Nome e arquivo de um processo. O número pode ser reaproveitado pelo Windows, por isso a lembrança dura pouco.</summary>
    public static (string Name, string Path) Describe(int pid)
    {
        lock (described)
        {
            if (described.TryGetValue(pid, out var d) && DateTime.Now - d.At < TimeSpan.FromSeconds(30)) return (d.Name, d.Path);
            var path = PathOf(pid);
            var name = path == null ? pid == 4 ? "Sistema" : "Processo protegido" : System.IO.Path.GetFileName(path);
            if (path != null) lock (identities) name = Identity(name, pid).Item1;
            if (described.Count > 500) described.Clear();
            described[pid] = (name, path, DateTime.Now);
            return (name, path);
        }
    }

    static string PathOf(int pid)
    {
        var handle = OpenProcess(0x1000, false, pid);
        if (handle == IntPtr.Zero) return null;
        var path = new StringBuilder(1024);
        var size = path.Capacity;
        var ok = QueryFullProcessImageName(handle, 0, path, ref size);
        CloseHandle(handle);
        return ok ? path.ToString() : null;
    }

    static readonly Dictionary<string, (string, ImageSource)> identities = new(StringComparer.OrdinalIgnoreCase);

    static (string, ImageSource) Identity(string id, int pid)
    {
        if (identities.TryGetValue(id, out var known)) return known;
        var name = id.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? id[..^4] : id;
        ImageSource image = null;
        var handle = OpenProcess(0x1000, false, pid);
        if (handle != IntPtr.Zero)
        {
            var path = new StringBuilder(1024);
            var size = path.Capacity;
            if (QueryFullProcessImageName(handle, 0, path, ref size))
                try
                {
                    var info = FileVersionInfo.GetVersionInfo(path.ToString()).FileDescription?.Trim();
                    if (id != "Marevo" && info is { Length: > 0 and < 48 }) name = info;
                    using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path.ToString());
                    if (icon != null)
                    {
                        image = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                        image.Freeze();
                    }
                }
                catch { /* sem ícone: fica o símbolo */ }
            CloseHandle(handle);
        }
        return identities[id] = (name, image);
    }

    // ---------- Processos, numa chamada só ----------

    struct Raw { public int Pid, Threads; public string Name; public long Memory, Total, Delta, Read, Write; }
    static readonly Dictionary<(int, long), long> before = new();
    static long stamp;
    static int bufferSize = 1 << 20;

    static Dictionary<int, Raw> Processes(out double seconds)
    {
        var result = new Dictionary<int, Raw>();
        var now = Stopwatch.GetTimestamp();
        seconds = before.Count == 0 ? 0 : (now - stamp) / (double)Stopwatch.Frequency;
        var buffer = IntPtr.Zero;
        try
        {
            int status;
            do
            {
                if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer);
                buffer = Marshal.AllocHGlobal(bufferSize);
                status = NtQuerySystemInformation(5, buffer, bufferSize, out var needed);
                if (status == unchecked((int)0xC0000004)) bufferSize = Math.Max(bufferSize * 2, needed + 65536);
            } while (status == unchecked((int)0xC0000004));
            if (status != 0) return result;
            stamp = now;
            var fresh = new Dictionary<(int, long), long>();
            for (var p = buffer; ;)
            {
                var length = (ushort)Marshal.ReadInt16(p, 56);
                var text = Marshal.ReadIntPtr(p, 64);
                var raw = new Raw
                {
                    Pid = (int)Marshal.ReadInt64(p, 80), Threads = Marshal.ReadInt32(p, 4), Memory = Marshal.ReadInt64(p, 8),
                    Total = Marshal.ReadInt64(p, 40) + Marshal.ReadInt64(p, 48), Read = Marshal.ReadInt64(p, 232), Write = Marshal.ReadInt64(p, 240),
                    Name = text == IntPtr.Zero ? "Sistema" : Marshal.PtrToStringUni(text, length / 2),
                };
                var key = (raw.Pid, Marshal.ReadInt64(p, 32));
                fresh[key] = raw.Total;
                raw.Delta = before.TryGetValue(key, out var old) ? Math.Max(0, raw.Total - old) : 0;
                result[raw.Pid] = raw;
                var next = Marshal.ReadInt32(p);
                if (next == 0) break;
                p += next;
            }
            before.Clear();
            foreach (var f in fresh) before[f.Key] = f.Value;
        }
        finally { if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer); }
        return result;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MemoryStatus { public uint Length, Load; public ulong Total, Free, PageTotal, PageFree, VirtualTotal, VirtualFree, Extended; }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MemoryStatus m);
    [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int kind, IntPtr buffer, int size, out int needed);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);
}
