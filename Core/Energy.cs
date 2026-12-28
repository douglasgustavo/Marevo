using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Marevo.Core;

/// <summary>Quanto uma parte do computador está gastando, e se o número foi medido ou calculado.</summary>
public sealed record Draw(string Key, double Watts, bool Measured, string How);

/// <summary>
/// Gasto de energia por peça. Só o processador (e o notebook na bateria) tem medidor; o resto é calculado
/// a partir do que cada peça informa. A tela sempre diz qual é qual.
/// </summary>
static class Energy
{
    public static readonly (string Key, string Name)[] Parts =
    {
        ("cpu", "Processador"), ("gpu", "Placa de vídeo"), ("board", "Placa-mãe e ventoinhas"), ("memory", "Memória"), ("disks", "Discos"),
        ("rest", "Tela, placa-mãe e demais peças"), ("loss", "Perda na fonte"), ("screens", "Monitor"), ("other", "Outros aparelhos"),
    };

    /// <summary>Energia somada desde que o monitor começou a medir, em joules.</summary>
    public static readonly Dictionary<string, double> Session = new();
    public static double SessionSeconds { get; private set; }

    static int modules;
    static double moduleWatts = 3;
    static string gpu;
    static bool asked;

    // Limite de fábrica das placas mais comuns, em watts. A pessoa pode corrigir na tela.
    static readonly (string Model, int Watts)[] cards =
    {
        ("RTX 5090", 575), ("RTX 5080", 360), ("RTX 5070 TI", 300), ("RTX 5070", 250), ("RTX 5060 TI", 180), ("RTX 5060", 145), ("RTX 4090", 450), ("RTX 4080", 320), ("RTX 4070 TI", 285), ("RTX 4070 SUPER", 220), ("RTX 4070", 200),
        ("RTX 4060 TI", 160), ("RTX 4060", 115), ("RTX 3090", 350), ("RTX 3080", 320), ("RTX 3070 TI", 290), ("RTX 3070", 220), ("RTX 3060 TI", 200), ("RTX 3060", 170), ("RTX 3050", 130), ("RTX 2080", 215), ("RTX 2070", 175), ("RTX 2060", 160),
        ("GTX 1660", 120), ("GTX 1650", 75), ("GTX 1080", 180), ("GTX 1070", 150), ("GTX 1060", 120), ("GTX 1050", 75), ("RX 9070 XT", 304), ("RX 9070", 220), ("RX 9060 XT", 160), ("RX 7900", 315), ("RX 7800", 263), ("RX 7700", 245), ("RX 7600", 165),
        ("RX 6900", 300), ("RX 6800", 250), ("RX 6750", 250), ("RX 6700", 230), ("RX 6650", 180), ("RX 6600", 132), ("RX 6500", 107), ("RX 5700", 225), ("RX 5600", 150), ("RX 5500", 130), ("RX 590", 225), ("RX 580", 185), ("RX 570", 150), ("RX 560", 75), ("RX 550", 50),
    };

    /// <summary>Eficiência mínima que cada selo 80 Plus exige com 20%, 50% e 100% da carga (tabela de 115 V).</summary>
    public static readonly (string Key, string Name, double Low, double Half, double Full)[] Seals =
    {
        ("none", "Sem selo", .72, .75, .70), // sem garantia nenhuma: valor comum em fontes simples
        ("white", "White", .80, .80, .80), ("bronze", "Bronze", .82, .85, .82), ("silver", "Silver", .85, .88, .85),
        ("gold", "Gold", .87, .90, .87), ("platinum", "Platinum", .90, .92, .89), ("titanium", "Titanium", .92, .94, .90),
    };

    /// <summary>Quanto da energia da tomada chega às peças. Abaixo de 20% da carga o selo não garante nada (só o Titanium): ali a queda é estimada.</summary>
    static double Efficiency(double parts)
    {
        var s = Seals.FirstOrDefault(x => x.Key == Data.Settings.SupplySeal);
        if (s.Key == null) s = ("", "", .82, .85, .82);
        var load = Math.Clamp(parts / (Data.Settings.SupplyWatts > 0 ? Data.Settings.SupplyWatts : 500), .02, 1);
        if (load >= .5) return s.Half + (s.Full - s.Half) * (load - .5) / .5;
        if (load >= .2) return s.Low + (s.Half - s.Low) * (load - .2) / .3;
        return s.Low - (s.Key == "titanium" ? .2 : .5) * (.2 - load);
    }

    public static double GpuLimit
    {
        get
        {
            if (Data.Settings.GpuWatts > 0) return Data.Settings.GpuWatts;
            if (string.IsNullOrEmpty(gpu)) return 0;
            var name = Regex.Replace(gpu.ToUpperInvariant(), @"\((TM|R)\)", "");
            foreach (var (model, watts) in cards) if (name.Contains(model)) return Battery.Notebook ? watts * .6 : watts;
            return name.Contains("GEFORCE") || name.Contains("RX ") || name.Contains("ARC") ? 120 : 0; // integrada: já está na conta do processador
        }
    }

    public static List<Draw> Of(Reading r)
    {
        if (!asked) { asked = true; _ = AskAsync(); Displays.Start(); }
        var list = new List<Draw>();
        var cpu = double.IsNaN(r.Watts) ? (Battery.Notebook ? 4 + r.Cpu * .24 : 15 + r.Cpu * .6) : r.Watts;
        list.Add(new("cpu", cpu, !double.IsNaN(r.Watts), double.IsNaN(r.Watts) ? "pelo uso; este processador não tem medidor" : "pelo medidor do próprio processador"));
        if (GpuLimit is > 0 and var limit)
        {
            var known = !double.IsNaN(r.GpuPower);
            list.Add(new("gpu", known ? limit * r.GpuPower / 100 : limit * (.1 + .8 * (double.IsNaN(r.Gpu) ? 0 : r.Gpu) / 100), false,
                known ? $"a placa informa {r.GpuPower:0}% de um limite de {limit:0} W" : $"pelo uso, com limite de {limit:0} W"));
        }
        // Notebook fora da tomada: a bateria diz o total de verdade.
        if (r.Battery is { Discharging: true, Watts: > 0 and var total })
        {
            var rest = total - list.Sum(d => d.Watts);
            if (rest > 0) list.Add(new("rest", rest, true, "o que a bateria entrega, menos as peças acima"));
            return Outside(list);
        }
        var fans = r.Fans.Count(f => f.Rpm > 0);
        list.Add(Battery.Notebook ? new("rest", 9, false, "valor típico de um notebook") : new("board", 22 + 1.8 * Math.Max(1, fans), false, fans > 0 ? Marevo.Core.Loc.F("valor típico, com {0} ventoinhas girando", fans) : "valor típico de um computador de mesa"));
        var sticks = modules > 0 ? modules : Math.Max(1, (int)Math.Ceiling(r.MemoryTotal / (16.0 * (1L << 30))));
        list.Add(new("memory", sticks * moduleWatts, false, UI.Ui.Count(sticks, "pente", "pentes") + Marevo.Core.Loc.F(", cerca de {0} W cada", moduleWatts.ToString("0.#", Marevo.Core.Loc.Culture))));
        var disks = Sensors.Disks().Sum(d => d.Asleep ? .5 : (d.Ssd ? 1.2 : 5) + (d.Ssd ? 4 : 2.5) * r.Disks.GetValueOrDefault(d.Number).Busy / 100);
        if (disks > 0) list.Add(new("disks", disks, false, "pelo tipo e pelo uso de cada disco"));
        if (!Battery.Notebook)
        {
            var parts = list.Sum(d => d.Watts);
            var good = Efficiency(parts);
            var seal = Seals.FirstOrDefault(s => s.Key == Data.Settings.SupplySeal).Name;
            var size = Data.Settings.SupplyWatts > 0 ? $"{Data.Settings.SupplyWatts:0} W" : Marevo.Core.Loc.T("supondo 500 W");
            list.Add(new("loss", parts / good - parts, false, (Data.Settings.SupplySeal switch { "" => Marevo.Core.Loc.T("aproximado, selo não informado"), "none" => Marevo.Core.Loc.T("aproximado, fonte sem selo"), _ => Marevo.Core.Loc.F("fonte 80 Plus {0}", seal) }) + Marevo.Core.Loc.F(", {0}: aproveita {1}% nesta carga", size, (good * 100).ToString("0"))));
        }
        return Outside(list);
        // Ligados direto na tomada: não passam pela fonte nem pela bateria.
        static List<Draw> Outside(List<Draw> l)
        {
            if (Displays.Draw() is { } screens) l.Add(screens);
            if (Data.Settings.OtherWatts > 0) l.Add(new("other", Data.Settings.OtherWatts, false, "valor que você informou"));
            return l;
        }
    }

    public static void Add(List<Draw> now, double seconds)
    {
        if (seconds is <= 0 or > 15) return;
        lock (Session)
        {
            SessionSeconds += seconds;
            foreach (var d in now) Session[d.Key] = Session.GetValueOrDefault(d.Key) + d.Watts * seconds;
        }
    }

    static async Task AskAsync()
    {
        try
        {
            gpu = (await Machine.ReadAsync()).Gpu ?? "";
            var ram = await WindowsInfo.MemoryAsync();
            (modules, moduleWatts) = (ram.Count, ram.Any(m => m.Kind == "DDR5") ? 4 : ram.Any(m => m.Kind == "LPDDR") ? 1.5 : 3);
        }
        catch (Exception ex) { Data.Log(ex); }
    }
}

/// <summary>Bateria do notebook. Nulo em computador de mesa.</summary>
public sealed record Battery(double Percent, double Watts, bool Charging, bool Discharging, double Full, double Design)
{
    public static bool Notebook { get; private set; }
    static DateTime at;
    static Battery last;

    /// <summary>Capacidade atual em relação à de fábrica.</summary>
    public double Health => Design > 0 && Full > 0 ? Math.Min(100, Full / Design * 100) : double.NaN;

    public static Battery Read()
    {
        if (at != default && (last == null || DateTime.Now - at < TimeSpan.FromSeconds(4))) return last;
        at = DateTime.Now;
        try
        {
            var r = Windows.Devices.Power.Battery.AggregateBattery.GetReport();
            if (r.Status == Windows.System.Power.BatteryStatus.NotPresent || r.FullChargeCapacityInMilliwattHours is not > 0) return last = null;
            Notebook = true;
            double full = r.FullChargeCapacityInMilliwattHours.Value, rate = (r.ChargeRateInMilliwatts ?? 0) / 1000.0;
            return last = new(Math.Clamp((r.RemainingCapacityInMilliwattHours ?? 0) / full * 100, 0, 100), Math.Abs(rate), rate > 0, rate < 0, full / 1000, (r.DesignCapacityInMilliwattHours ?? 0) / 1000.0);
        }
        catch (COMException) { return last = null; }
    }
}
