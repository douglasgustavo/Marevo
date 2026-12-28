using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Marevo.Core;

/// <summary>Uma ventoinha. O nome pode ser trocado pela pessoa, porque a placa só informa o número.</summary>
public sealed record Fan(string Id, string Name, int Rpm);

/// <summary>
/// Conversa com o leitor de sensores, que só existe na instalação completa (feita com administrador).
/// O navegador descobre sozinho em qual caso está: sem o leitor, mostra apenas o básico.
/// </summary>
static class Reader
{
    public enum State { Basic, Waiting, Full, Unsupported }
    const string Name = "XBrowserSensores";
    public static State Now { get; private set; } = State.Basic;
    public static List<Fan> Fans { get; private set; } = new();
    public static List<(string Name, double Value)> Volts { get; private set; } = new();
    /// <summary>De onde vêm as leituras: o chip da placa ou o firmware do fabricante.</summary>
    public static string Source { get; private set; }
    static void Clear() { Fans = new(); Volts = new(); }
    static DateTime checkedAt;
    static bool present;
    static readonly HashSet<int> spun = new();

    public static void Read(List<Sensor> list)
    {
        if (DateTime.Now - checkedAt > TimeSpan.FromSeconds(30)) (present, checkedAt) = (Service(false), DateTime.Now);
        if (!present) { Clear(); Now = State.Basic; return; }
        try
        {
            using var pipe = new NamedPipeClientStream(".", Name, PipeDirection.In, PipeOptions.None, System.Security.Principal.TokenImpersonationLevel.Anonymous);
            try { pipe.Connect(250); }
            catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException)
            {
                Clear();
                Now = State.Waiting;
                Service(true); // o leitor se encerra quando ninguém usa; aqui ele acorda
                return;
            }
            var bytes = new byte[4096];
            int size = 0, n;
            while (size < bytes.Length && (n = pipe.Read(bytes, size, bytes.Length - size)) > 0) size += n;
            using var json = JsonDocument.Parse(bytes.AsMemory(0, size));
            var o = json.RootElement;
            if (o.TryGetProperty("why", out _)) { Now = State.Unsupported; Clear(); return; }
            Source = o.GetProperty("chip").GetString();
            if (o.GetProperty("cpu") is { ValueKind: JsonValueKind.Number } cpu) list.Insert(0, new("cpu", "Processador", cpu.GetDouble(), 80, 92));
            if (o.GetProperty("board") is { ValueKind: JsonValueKind.Number } board) list.Add(new("board", "Placa-mãe", board.GetDouble(), 60, 75));
            var i = 0;
            foreach (var h in o.GetProperty("heats").EnumerateArray())
            {
                var name = h[0].GetString();
                i++;
                // A temperatura do vídeo já vem do Windows quando ele a conhece.
                if (h[1].ValueKind != JsonValueKind.Number || name.StartsWith("Vídeo") && list.Any(t => t.Id.StartsWith("gpu"))) continue;
                list.Add(new("part" + i, name, h[1].GetDouble(), 70, 90));
            }
            Volts = o.GetProperty("volts").EnumerateArray().Select(v => (v[0].GetString(), v[1].GetDouble())).ToList();
            var fans = new List<Fan>();
            i = 0;
            foreach (var f in o.GetProperty("fans").EnumerateArray())
            {
                var rpm = f[1].GetInt32();
                if (rpm is > 0 and < 20000) spun.Add(i);
                if (spun.Contains(i)) fans.Add(new("fan" + i, f[0].GetString(), rpm)); // conector vazio não aparece
                i++;
            }
            Fans = fans;
            Now = State.Full;
        }
        catch (Exception ex) when (ex is IOException or JsonException or KeyNotFoundException or InvalidOperationException or FormatException or IndexOutOfRangeException) { Clear(); }
    }

    /// <summary>Verifica se o leitor está instalado e, se pedido, o liga.</summary>
    static bool Service(bool start)
    {
        var manager = OpenSCManager(null, null, 1);
        if (manager == IntPtr.Zero) return false;
        var service = OpenService(manager, Name, start ? 0x14u : 0x4u);
        if (service != IntPtr.Zero) { if (start) StartService(service, 0, IntPtr.Zero); CloseServiceHandle(service); }
        CloseServiceHandle(manager);
        return service != IntPtr.Zero;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, EntryPoint = "OpenSCManagerW")] static extern IntPtr OpenSCManager(string machine, string database, uint access);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, EntryPoint = "OpenServiceW")] static extern IntPtr OpenService(IntPtr manager, string name, uint access);
    [DllImport("advapi32.dll", EntryPoint = "StartServiceW")] static extern bool StartService(IntPtr service, int count, IntPtr args);
    [DllImport("advapi32.dll")] static extern bool CloseServiceHandle(IntPtr h);
}
