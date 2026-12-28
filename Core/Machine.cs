using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using Microsoft.Win32;

namespace Marevo.Core;

/// <summary>O que este computador é. Lido uma vez, do Registro e do Windows; nada sai daqui.</summary>
public sealed class Machine
{
    public string User, Name, System, Build, Board, Cpu, Gpu, GpuDriver, Screen, Plan, Engine, App, Disk;
    public long GpuMemory;
    public int Cores, Threads, Hertz;
    public bool GameMode, GpuScheduling, Transparency, Dark;

    public static TimeSpan Uptime => TimeSpan.FromMilliseconds(Environment.TickCount64);
    static Task<Machine> cached;
    public static Task<Machine> ReadAsync(bool again = false) => again || cached == null ? cached = Task.Run(Read) : cached;

    static T Reg<T>(string path, string name, T fallback = default)
    {
        try { return Registry.GetValue(path, name, null) is T v ? v : fallback; } catch { return fallback; }
    }

    static Machine Read()
    {
        const string nt = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", bios = @"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\BIOS";
        const string personal = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        var m = new Machine
        {
            User = Environment.UserName, Name = Environment.MachineName, Threads = Environment.ProcessorCount,
            Cpu = Reg(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", "").Trim(),
            GameMode = Reg(@"HKEY_CURRENT_USER\Software\Microsoft\GameBar", "AutoGameModeEnabled", 1) == 1,
            GpuScheduling = Reg(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 1) == 2,
            Transparency = Reg(personal, "EnableTransparency", 1) == 1, Dark = Reg(personal, "AppsUseLightTheme", 1) == 0,
            App = typeof(Machine).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor:00}" : "",
        };
        var build = Environment.OSVersion.Version.Build;
        // O Windows 11 ainda se chama "Windows 10" no Registro.
        var name = Reg(nt, "ProductName", "Windows");
        m.System = (build >= 22000 ? name.Replace("Windows 10", "Windows 11") : name) + " " + Reg(nt, "DisplayVersion", "");
        m.Build = $"{build}.{Reg(nt, "UBR", 0)}";
        m.Board = (Reg(bios, "BaseBoardManufacturer", "") + " " + Reg(bios, "BaseBoardProduct", "")).Trim();
        m.Cores = CoreCount();
        using (var adapters = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
            foreach (var id in adapters?.GetSubKeyNames() ?? Array.Empty<string>())
                try
                {
                    if (id.Length != 4) continue;
                    using var k = adapters.OpenSubKey(id);
                    var memory = k.GetValue("HardwareInformation.qwMemorySize") is long l ? l : 0;
                    if (k.GetValue("DriverDesc") is not string gpu || (m.Gpu != null && memory <= m.GpuMemory)) continue;
                    (m.Gpu, m.GpuMemory, m.GpuDriver) = (gpu, memory, k.GetValue("DriverVersion") as string);
                }
                catch { /* chave protegida */ }
        var mode = new DevMode { Size = 220 };
        if (EnumDisplaySettings(null, -1, ref mode)) (m.Screen, m.Hertz) = ($"{mode.Width} × {mode.Height}, {mode.Frequency} Hz", (int)mode.Frequency);
        m.Plan = PowerPlan();
        try { m.Engine = Microsoft.Web.WebView2.Core.CoreWebView2Environment.GetAvailableBrowserVersionString(); } catch { m.Engine = ""; }
        m.Disk = string.Join(", ", DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).Take(4)
            .Select(d => $"{d.Name[..2]} {(d.TotalSize - d.TotalFreeSpace) >> 30} de {d.TotalSize >> 30} GB"));
        return m;
    }

    static int CoreCount()
    {
        uint size = 0;
        GetLogicalProcessorInformationEx(0, IntPtr.Zero, ref size);
        if (size == 0) return Environment.ProcessorCount;
        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (!GetLogicalProcessorInformationEx(0, buffer, ref size)) return Environment.ProcessorCount;
            var n = 0;
            for (var at = 0; at < size; at += Marshal.ReadInt32(buffer, at + 4)) n++;
            return n;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    static string PowerPlan()
    {
        if (PowerGetActiveScheme(IntPtr.Zero, out var id) != 0) return "";
        try
        {
            uint size = 512;
            var name = new byte[size];
            return PowerReadFriendlyName(IntPtr.Zero, id, IntPtr.Zero, IntPtr.Zero, name, ref size) == 0 ? Encoding.Unicode.GetString(name, 0, (int)size).TrimEnd('\0') : "";
        }
        finally { LocalFree(id); }
    }

    /// <summary>Abre uma página dos Ajustes do Windows.</summary>
    public static void OpenSettings(string page)
    {
        try { Process.Start(new ProcessStartInfo("ms-settings:" + page) { UseShellExecute = true }); } catch (Exception ex) { Data.Log(ex); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DevMode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
        public ushort Spec, Driver, Size, Extra; public uint Fields; public int X, Y; public uint Orientation, Fixed;
        public short Color, Duplex, YRes, TT, Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Form;
        public ushort LogPixels; public uint Bits, Width, Height, Flags, Frequency, Icm, IcmIntent, Media, Dither, R1, R2, PanX, PanY;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "EnumDisplaySettingsW")] static extern bool EnumDisplaySettings(string device, int mode, ref DevMode m);
    [DllImport("kernel32.dll")] static extern bool GetLogicalProcessorInformationEx(int kind, IntPtr buffer, ref uint size);
    [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr id);
    [DllImport("powrprof.dll")] static extern uint PowerReadFriendlyName(IntPtr root, IntPtr id, IntPtr sub, IntPtr setting, byte[] name, ref uint size);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);
}
