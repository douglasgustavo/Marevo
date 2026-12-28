using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using Windows.Networking.Connectivity;

namespace Marevo.Core;

/// <summary>Quanto um programa usou de internet.</summary>
public sealed class AppTraffic { public string Id, Name, Path; public ImageSource Icon; public double Down, Up; public double Total => Down + Up; }

/// <summary>
/// Consumo de internet por programa. Quem conta é o próprio Windows, o tempo todo e mesmo com o navegador fechado;
/// aqui só se pergunta a ele, quando a tela é aberta. Nada disso pede administrador.
/// </summary>
static class Traffic
{
    static readonly Dictionary<string, (string Name, ImageSource Icon)> known = new(StringComparer.OrdinalIgnoreCase);
    static readonly NetworkUsageStates any = new() { Roaming = TriStates.DoNotCare, Shared = TriStates.DoNotCare };

    static List<ConnectionProfile> Profiles() => NetworkInformation.GetConnectionProfiles().ToList();

    public static Task<List<AppTraffic>> AppsAsync(DateTime from) => Task.Run(async () =>
    {
        var all = new Dictionary<string, AppTraffic>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Profiles())
            try
            {
                foreach (var u in await p.GetAttributedNetworkUsageAsync(from, DateTimeOffset.Now, any))
                {
                    var id = u.AttributionId ?? "";
                    if (!all.TryGetValue(id, out var a)) all[id] = a = new AppTraffic { Id = id };
                    a.Down += u.BytesReceived; a.Up += u.BytesSent;
                }
            }
            catch (Exception ex) { Data.Log(ex); } // uma rede antiga pode não responder; as outras seguem
        foreach (var a in all.Values) Name(a);
        // O mesmo programa em pastas de versões diferentes vira uma linha só.
        var list = all.Values.GroupBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).Select(g =>
        {
            var first = g.OrderByDescending(a => a.Total).First();
            return new AppTraffic { Id = first.Id, Name = first.Name, Path = first.Path, Icon = g.Select(a => a.Icon).FirstOrDefault(i => i != null), Down = g.Sum(a => a.Down), Up = g.Sum(a => a.Up) };
        });
        return list.Where(a => a.Total > 0).OrderByDescending(a => a.Total).ToList();
    });

    /// <summary>Total de cada dia, do mais antigo até hoje.</summary>
    public static Task<(double Down, double Up)[]> DaysAsync(int count) => Task.Run(async () =>
    {
        var days = new (double Down, double Up)[count];
        var from = DateTime.Today.AddDays(1 - count);
        foreach (var p in Profiles())
            try
            {
                var got = await p.GetNetworkUsageAsync(from, DateTimeOffset.Now, DataUsageGranularity.PerDay, any);
                for (var i = 0; i < got.Count && i < count; i++) { days[i].Down += got[i].BytesReceived; days[i].Up += got[i].BytesSent; }
            }
            catch (Exception ex) { Data.Log(ex); }
        return days;
    });

    static void Name(AppTraffic a)
    {
        lock (known)
        {
            if (known.TryGetValue(a.Id, out var k)) { (a.Name, a.Icon) = k; if (a.Id.Contains('\\')) a.Path = Local(a.Id); return; }
            if (a.Id.Length == 0) a.Name = "Windows e serviços";
            else if (a.Id.Contains('\\'))
            {
                a.Path = Local(a.Id);
                a.Name = System.IO.Path.GetFileNameWithoutExtension(a.Path);
                try
                {
                    if (File.Exists(a.Path))
                    {
                        if (FileVersionInfo.GetVersionInfo(a.Path).FileDescription?.Trim() is { Length: > 0 and < 48 } text) a.Name = text;
                        using var icon = System.Drawing.Icon.ExtractAssociatedIcon(a.Path);
                        if (icon != null)
                        {
                            a.Icon = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                            a.Icon.Freeze();
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.Runtime.InteropServices.COMException) { }
            }
            else
            {
                // Aplicativo da loja: "Fabricante.Nome_código".
                var family = a.Id.Split('!')[0].Split('_')[0];
                a.Name = family[(family.LastIndexOf('.') + 1)..];
                if (a.Name.Length == 0) a.Name = a.Id;
            }
            known[a.Id] = (a.Name, a.Icon);
        }
    }

    static Dictionary<string, string> volumes;
    /// <summary>"\Device\HarddiskVolume3\..." vira "C:\...".</summary>
    static string Local(string path)
    {
        if (!path.StartsWith(@"\Device\", StringComparison.OrdinalIgnoreCase)) return path;
        if (volumes == null)
        {
            volumes = new(StringComparer.OrdinalIgnoreCase);
            foreach (var d in DriveInfo.GetDrives())
            {
                var b = new System.Text.StringBuilder(260);
                if (QueryDosDevice(d.Name[..2], b, b.Capacity) > 0) volumes[b.ToString()] = d.Name[..2];
            }
        }
        foreach (var (device, letter) in volumes) if (path.StartsWith(device + "\\", StringComparison.OrdinalIgnoreCase)) return letter + path[device.Length..];
        return path;
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, EntryPoint = "QueryDosDeviceW")]
    static extern int QueryDosDevice(string name, System.Text.StringBuilder path, int size);
}
