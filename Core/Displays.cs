using System.Runtime.InteropServices;

namespace Marevo.Core;

/// <summary>Um monitor ligado ao computador, com o tamanho que ele informa em centímetros.</summary>
public sealed record Display(string Id, string Name, double Width, double Height, bool Internal)
{
    public double Inches => Math.Sqrt(Width * Width + Height * Height) / 2.54;
}

/// <summary>O que a pessoa informou de um monitor. Tamanho zero usa o que ele declara.</summary>
public sealed class DisplayChoice { public string Kind { get; set; } = "led"; public double Inches { get; set; } public double Watts { get; set; } }

/// <summary>Monitores e quanto cada um gasta, pelo tipo de tela e pela área.</summary>
static class Displays
{
    // Watts fixos da eletrônica e watts por decímetro quadrado de tela, com brilho comum de uso.
    public static readonly (string Key, string Name, double Base, double Area)[] Kinds =
    {
        ("led", "LED", 5, 1.0), ("lcdled", "LCD", 5, 1.0), ("lcd", "LCD antigo", 8, 2.3), ("oled", "OLED", 10, 1.3), ("off", "Não contar", 0, 0),
    };

    public static List<Display> Now { get; private set; } = new();
    public static event Action Changed;
    /// <summary>Falso quando o Windows apagou a tela por inatividade.</summary>
    public static bool Lit { get; private set; } = true;
    static bool started;
    static Callback callback; // guardado: o Windows chama este ponteiro enquanto o programa vive

    public static void Start()
    {
        if (started) return;
        started = true;
        _ = ReadAsync();
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, _) => _ = ReadAsync();
        try
        {
            callback = (_, type, setting) => { if (type == 0x8013 && setting != IntPtr.Zero) Lit = Marshal.ReadInt32(setting, 20) != 0; return 0; };
            var p = new Subscribe { Call = Marshal.GetFunctionPointerForDelegate(callback) };
            var state = new Guid("6fe69556-704a-47a0-8f24-c28d936fda47"); // estado da tela: 0 apagada, 1 acesa, 2 escurecida
            PowerSettingRegisterNotification(ref state, 2, ref p, out _);
        }
        catch (Exception ex) { Data.Log(ex); }
    }

    static async Task ReadAsync()
    {
        try { Now = await WindowsInfo.DisplaysAsync(); Changed?.Invoke(); }
        catch (Exception ex) { Data.Log(ex); }
    }

    public static DisplayChoice Choice(Display d) => Data.Settings.Displays.GetValueOrDefault(d.Id) ?? new();
    public static double Size(Display d) => Choice(d) is { Inches: > 0 } c ? c.Inches : d.Inches > 5 ? d.Inches : 24;

    public static double Watts(Display d)
    {
        var kind = Kinds.FirstOrDefault(k => k.Key == Choice(d).Kind);
        if (kind.Key is null or "off") return 0;
        if (!Lit) return .5; // em espera
        if (Choice(d).Watts is > 0 and var typed) return typed; // o número da pessoa vale mais que a estimativa
        var inches = Size(d);
        // A proporção da tela vem do próprio monitor; sem ela, vale 16:9.
        var ratio = d.Width > 0 && d.Height > 0 ? d.Width / d.Height : 16.0 / 9;
        var area = Math.Pow(inches * .254, 2) * ratio / (1 + ratio * ratio); // em decímetros quadrados
        return kind.Base + kind.Area * area;
    }

    /// <summary>A tela do notebook já está na conta dele.</summary>
    public static Draw Draw()
    {
        var on = Now.Where(d => !d.Internal && Choice(d).Kind != "off").ToList();
        if (on.Count == 0) return null;
        return new("screens", on.Sum(Watts), false, string.Join(", ", on.Select(d => Marevo.Core.Loc.F("{0} de {1} polegadas", Marevo.Core.Loc.T(Kinds.First(k => k.Key == Choice(d).Kind).Name), Size(d).ToString("0.#", Marevo.Core.Loc.Culture)) + (Choice(d).Watts > 0 ? Marevo.Core.Loc.T(", com os watts que você informou") : ""))) + Marevo.Core.Loc.T(!Lit ? ", apagado" : on.All(d => Choice(d).Watts > 0) ? "" : ", com brilho comum"));
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int Callback(IntPtr context, int type, IntPtr setting);
    [StructLayout(LayoutKind.Sequential)] struct Subscribe { public IntPtr Call, Context; }
    [DllImport("powrprof.dll")] static extern int PowerSettingRegisterNotification(ref Guid setting, int flags, ref Subscribe recipient, out IntPtr handle);
}
