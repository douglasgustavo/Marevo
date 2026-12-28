using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Marevo.Core;

/// <summary>Uma temperatura, com os limites a partir dos quais merece atenção.</summary>
public sealed record Sensor(string Id, string Name, double Value, double Warm, double Hot)
{
    public string Word => Value >= Hot ? "Muito quente" : Value >= Warm ? "Quente" : "Normal";
}

public sealed record DiskInfo(int Number, string Name, long Size, bool Ssd, bool Asleep, bool? Healthy, double Temperature)
{
    /// <summary>Vida restante em %, horas ligado, bytes já gravados e setores trocados por defeito. NaN: o disco não diz.</summary>
    public double Life { get; init; } = double.NaN;
    public double Hours { get; init; } = double.NaN;
    public double Written { get; init; } = double.NaN;
    public double Bad { get; init; } = double.NaN;
    public string Grade => Asleep ? "Descansando" : Healthy == false || Life < 5 ? "Pode falhar" : Life < 20 || Bad > 50 ? "Atenção" : Healthy == true ? Life >= 90 && !(Bad > 0) ? "Ótimo" : "Saudável" : "Sem informação";
}

/// <summary>Temperaturas que o Windows entrega sem administrador nem driver próprio. A ideia de ler o disco sem permissão vem do Lastro (Apache 2.0).</summary>
static class Sensors
{
    public static double GpuFan { get; private set; } = double.NaN;
    /// <summary>Potência da placa de vídeo, em % do limite dela.</summary>
    public static double GpuPower { get; private set; } = double.NaN;
    /// <summary>Frequência do núcleo e da memória da placa de vídeo, em MHz, e tensão em volts.</summary>
    public static double GpuClock { get; private set; } = double.NaN;
    public static double GpuMemoryClock { get; private set; } = double.NaN;
    public static double GpuVolts { get; private set; } = double.NaN;
    static List<DiskInfo> disks = new();
    static DateTime disksAt;

    public static List<DiskInfo> Disks()
    {
        if (DateTime.Now - disksAt > TimeSpan.FromSeconds(15)) (disks, disksAt) = (ReadDisks(), DateTime.Now);
        return disks;
    }

    public static List<Sensor> Read()
    {
        var list = new List<Sensor>();
        try { Gpu(list); } catch (Exception ex) { Data.Log(ex); }
        try
        {
            foreach (var d in Disks())
                if (!double.IsNaN(d.Temperature)) list.Add(new("disk" + d.Number, d.Name, d.Temperature, d.Ssd ? 70 : 50, d.Ssd ? 80 : 60));
        }
        catch (Exception ex) { Data.Log(ex); }
        try { Reader.Read(list); } catch (Exception ex) { Data.Log(ex); }
        return list;
    }

    // ---------- Placa de vídeo: a mesma fonte do Gerenciador de Tarefas ----------

    static uint[] adapters;

    static unsafe void Gpu(List<Sensor> list)
    {
        if (adapters == null)
        {
            var found = new Adapter[16];
            fixed (Adapter* p = found)
            {
                var e = new AdapterList { Count = 16, Items = (IntPtr)p };
                adapters = D3DKMTEnumAdapters2(ref e) == 0 ? found.Take((int)e.Count).Select(a => a.Handle).ToArray() : Array.Empty<uint>();
            }
        }
        GpuFan = GpuPower = GpuClock = GpuMemoryClock = GpuVolts = double.NaN;
        var n = 0;
        foreach (var a in adapters)
        {
            var d = new AdapterPerformance();
            var q = new AdapterQuery { Adapter = a, Type = 62, Data = (IntPtr)(&d), Size = (uint)sizeof(AdapterPerformance) };
            if (D3DKMTQueryAdapterInfo(ref q) != 0 || d.Temperature == 0) continue; // décimos de grau; zero é falta de leitura
            list.Add(new("gpu" + n, n == 0 ? "Placa de vídeo" : $"Placa de vídeo {n + 1}", d.Temperature / 10.0, 80, 92));
            if (n++ > 0) continue;
            if (d.Fan > 0) GpuFan = d.Fan;
            if (d.Power > 0) GpuPower = d.Power / 10.0;
            GpuMemoryClock = Megahertz(d.Clock, d.MaxClock);
            // O primeiro motor da placa é o de desenho.
            var e = new NodePerformance();
            q = new AdapterQuery { Adapter = a, Type = 61, Data = (IntPtr)(&e), Size = (uint)sizeof(NodePerformance) };
            if (D3DKMTQueryAdapterInfo(ref q) != 0) continue;
            GpuClock = Megahertz(e.Clock, e.MaxClock);
            if (e.Volts is > 300 and < 2500) GpuVolts = e.Volts / 1000.0;
        }
    }

    /// <summary>Cada fabricante usa uma unidade (Hz, kHz ou dezenas de kHz); o valor máximo mostra qual é.</summary>
    static double Megahertz(ulong now, ulong max)
    {
        double top = Math.Max(now, max), unit = top >= 1e8 ? 1e6 : top >= 7e5 ? 1e3 : top >= 2e4 ? 100 : 1;
        return now == 0 ? double.NaN : now / unit;
    }

    // ---------- Discos ----------

    static List<DiskInfo> ReadDisks()
    {
        var list = new List<DiskInfo>();
        for (var i = 0; i < 16; i++)
        {
            using var h = CreateFile($@"\\.\PhysicalDrive{i}", 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (h.IsInvalid) continue;
            var b = new byte[1024];
            if (!DeviceIoControl(h, 0x2D1400, new byte[12], 12, b, b.Length, out var n, IntPtr.Zero) || n < 32) continue;
            int at = BitConverter.ToInt32(b, 16), bus = BitConverter.ToInt32(b, 28);
            if (bus is not (3 or 11 or 17) || at <= 0 || at >= n) continue; // só ATA, SATA e NVMe
            var end = Array.IndexOf(b, (byte)0, at);
            var name = Encoding.ASCII.GetString(b, at, (end < 0 ? n : end) - at).Trim();
            var g = new byte[64];
            var size = DeviceIoControl(h, 0x700A0, null, 0, g, 64, out n, IntPtr.Zero) && n >= 32 ? BitConverter.ToInt64(g, 24) : 0;
            var seek = new byte[12];
            var ssd = bus == 17 || DeviceIoControl(h, 0x2D1400, new byte[] { 7, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, 12, seek, 12, out n, IntPtr.Zero) && n >= 9 && seek[8] == 0;
            var asleep = GetDevicePowerState(h, out var on) && !on; // disco parado não é acordado para medir
            bool? healthy = null;
            double heat = double.NaN, life = double.NaN, hours = double.NaN, written = double.NaN, bad = double.NaN;
            if (!asleep)
            {
                var t = new byte[512];
                if (DeviceIoControl(h, 0x2D1400, new byte[] { 52, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, 12, t, 512, out n, IntPtr.Zero) && n >= 32 && BitConverter.ToInt16(t, 12) > 0
                    && BitConverter.ToInt16(t, 26) is > 0 and < 120 and var c) heat = c;
                if (bus == 17)
                {
                    // Página de saúde do padrão NVMe.
                    var s = new byte[560];
                    foreach (var (offset, value) in new[] { (0, 50), (8, 3), (12, 2), (16, 2), (24, 40), (28, 512) }) BitConverter.GetBytes(value).CopyTo(s, offset);
                    var ask = (byte[])s.Clone();
                    if (DeviceIoControl(h, 0x2D1400, ask, ask.Length, s, s.Length, out n, IntPtr.Zero) && n >= 560 && s.Skip(48).Any(x => x != 0))
                    {
                        healthy = s[48] == 0;
                        life = Math.Max(0, 100 - s[48 + 5]);
                        written = BitConverter.ToUInt64(s, 48 + 48) * 512000.0;
                        hours = BitConverter.ToUInt64(s, 48 + 128);
                        if (double.IsNaN(heat) && BitConverter.ToUInt16(s, 48 + 1) - 273 is > 0 and < 120 and var k) heat = k;
                    }
                }
                var page = new byte[516];
                if (bus != 17 && DeviceIoControl(h, 0x2D1100, null, 0, page, 516, out n, IntPtr.Zero) && n >= 366)
                {
                    healthy = BitConverter.ToInt32(page, 0) == 0;
                    // Tabela de atributos do disco: 194 é a temperatura.
                    for (var k = 6; k + 12 <= 366; k += 12)
                        switch (page[k])
                        {
                            case 5: bad = BitConverter.ToUInt32(page, k + 5); break;
                            case 9: hours = BitConverter.ToUInt32(page, k + 5) & 0xFFFFFF; break;
                            case 241 when BitConverter.ToUInt32(page, k + 5) + ((long)BitConverter.ToUInt16(page, k + 9) << 32) is > 0 and var blocks: written = blocks * 512.0; break;
                            case 177 or 202 or 231 or 233 when ssd && double.IsNaN(life) && page[k + 3] is > 0 and <= 100: life = page[k + 3]; break;
                        }
                    for (var k = 6; double.IsNaN(heat) && k + 12 <= 366; k += 12) if (page[k] == 194 && page[k + 5] is > 0 and < 100) heat = page[k + 5];
                }
            }
            list.Add(new(i, name, size, ssd, asleep, healthy, heat) { Life = life, Hours = hours, Written = written, Bad = bad });
        }
        return list;
    }

    [StructLayout(LayoutKind.Sequential)] struct Adapter { public uint Handle, Low; public int High; public uint Sources; public int Moves; }
    [StructLayout(LayoutKind.Sequential)] struct AdapterList { public uint Count; public IntPtr Items; }
    [StructLayout(LayoutKind.Sequential)] struct AdapterQuery { public uint Adapter; public int Type; public IntPtr Data; public uint Size; }
    [StructLayout(LayoutKind.Sequential)] struct AdapterPerformance { public uint Index; public ulong Clock, MaxClock, MaxClockOver, Bandwidth, Pcie; public uint Fan, Power, Temperature; public byte State; }
    [StructLayout(LayoutKind.Sequential)] struct NodePerformance { public uint Node, Index; public ulong Clock, MaxClock, MaxClockOver; public uint Volts, MaxVolts, MaxVoltsOver; public ulong Latency; }
    [DllImport("gdi32.dll")] static extern int D3DKMTEnumAdapters2(ref AdapterList e);
    [DllImport("gdi32.dll")] static extern int D3DKMTQueryAdapterInfo(ref AdapterQuery q);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateFileW")] static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sa, uint mode, uint flags, IntPtr template);
    [DllImport("kernel32.dll")] static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] input, int inputSize, byte[] output, int outputSize, out int got, IntPtr overlapped);
    [DllImport("kernel32.dll")] static extern bool GetDevicePowerState(SafeFileHandle h, out bool on);
}
