using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Management;
using System.Text;

namespace Marevo.Sensors;

/// <summary>O que um computador informou agora. Nada: o fabricante não oferece aquela medida.</summary>
sealed class Found
{
    public double? Cpu, Board;
    public readonly List<(string Name, double Value)> Heats = new(), Volts = new();
    public readonly List<(string Name, int Rpm)> Fans = new();
    public bool Any => Cpu != null || Board != null || Heats.Count + Fans.Count > 0;

    public static bool Real(double v) => v is > 5 and < 125;
    public void Heat(string name, double v) { if (Real(v)) Heats.Add((name, v)); }
    public void Fan(string name, long rpm) { if (rpm is >= 0 and < 20000) Fans.Add((name, (int)rpm)); }

    public string Json(string source)
    {
        static string T(string s) => "\"" + new string(s.Where(c => c >= ' ' && c != '"' && c != '\\').ToArray()) + "\"";
        static string N(double? v) => v is { } x && Real(x) ? x.ToString("0.0", CultureInfo.InvariantCulture) : "null";
        var b = new StringBuilder("{\"chip\":" + T(source) + ",\"cpu\":" + N(Cpu) + ",\"board\":" + N(Board));
        b.Append(",\"heats\":[" + string.Join(",", Heats.Select(h => "[" + T(h.Name) + "," + N(h.Value) + "]")) + "]");
        b.Append(",\"volts\":[" + string.Join(",", Volts.Select(h => "[" + T(h.Name) + "," + h.Value.ToString("0.000", CultureInfo.InvariantCulture) + "]")) + "]");
        b.Append(",\"fans\":[" + string.Join(",", Fans.Select(f => "[" + T(f.Name) + "," + f.Rpm + "]")) + "]}");
        return b.ToString();
    }
}

/// <summary>
/// Uma interface que o fabricante publicou no firmware para o Windows (WMI). É encontrada pelo identificador dela,
/// e só os métodos de leitura listados neste arquivo são chamados.
/// </summary>
sealed class Firmware
{
    static Dictionary<string, string> classes;
    readonly ManagementClass type;
    readonly ManagementObject instance;
    Firmware(ManagementClass t, ManagementObject i) { type = t; instance = i; }
    public string Name => type.ClassPath.ClassName;

    static string Tag(QualifierDataCollection all, string name) => all.Cast<QualifierData>().FirstOrDefault(q => q.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value?.ToString();

    public static Firmware ByGuid(string guid)
    {
        if (classes == null)
        {
            classes = new(StringComparer.OrdinalIgnoreCase);
            using var root = new ManagementClass(@"root\wmi", "", null);
            foreach (ManagementClass c in root.GetSubclasses(new EnumerationOptions { EnumerateDeep = true }))
                using (c) if (c.Methods.Count > 0 && Tag(c.Qualifiers, "guid") is { } g) classes[g.Trim('{', '}')] = c.ClassPath.ClassName;
        }
        return classes.TryGetValue(guid, out var name) ? ByName(name) : null;
    }

    public static Firmware ByName(string name)
    {
        try
        {
            var t = new ManagementClass(@"root\wmi", name, null);
            return t.GetInstances().Cast<ManagementObject>().FirstOrDefault() is { } i ? new(t, i) : null;
        }
        catch (ManagementException) { return null; }
    }

    public string Method(uint id) => type.Methods.Cast<MethodData>().FirstOrDefault(m => Tag(m.Qualifiers, "WmiMethodId") is { } v && long.TryParse(v, out var n) && (uint)n == id)?.Name;
    public bool Has(string method) => type.Methods.Cast<MethodData>().Any(m => m.Name == method);

    /// <summary>Chama um método de leitura. Os parâmetros entram na ordem em que o fabricante os numerou.</summary>
    public ManagementBaseObject Call(string method, params object[] args)
    {
        using var p = instance.GetMethodParameters(method);
        if (p != null)
        {
            var i = 0;
            foreach (var x in p.Properties.Cast<PropertyData>().OrderBy(x => int.TryParse(Tag(x.Qualifiers, "ID"), out var n) ? n : 0))
            {
                if (i >= args.Length) break;
                var v = args[i++];
                x.Value = v is ManagementBaseObject or Array ? v : x.Type switch
                {
                    CimType.UInt8 => Convert.ToByte(v), CimType.UInt16 => Convert.ToUInt16(v), CimType.UInt32 => Convert.ToUInt32(v), CimType.UInt64 => Convert.ToUInt64(v),
                    CimType.SInt32 => unchecked((int)Convert.ToUInt32(v)), CimType.SInt64 => Convert.ToInt64(v), CimType.String => Convert.ToString(v, CultureInfo.InvariantCulture), _ => v,
                };
            }
        }
        return instance.InvokeMethod(method, p, null);
    }

    /// <summary>Primeiro número devolvido.</summary>
    public long Number(string method, params object[] args)
    {
        using var r = Call(method, args);
        var x = r.Properties.Cast<PropertyData>().FirstOrDefault(x => x.Name != "ReturnValue" && x.Value is IConvertible and not string);
        return x == null ? 0 : x.Value is ulong u ? unchecked((long)u) : Convert.ToInt64(x.Value);
    }

    public static byte[] Bytes(ManagementBaseObject o)
    {
        foreach (var x in o.Properties)
        {
            if (x.Value is byte[] b) return b;
            if (x.Value is ManagementBaseObject inner && Bytes(inner) is { } found) return found;
        }
        return null;
    }
}

/// <summary>
/// Leituras de cada marca. Os números vêm da documentação e dos drivers abertos do Linux (gigabyte-wmi, msi-wmi-platform,
/// acer-wmi, hp-wmi, dell-wmi-ddv, alienware-wmi, asus-wmi, lenovo-wmi) e dos projetos G-Helper, OmenHwCtl e Lenovo Legion Toolkit.
/// </summary>
static class Makers
{
    static string maker;
    static string Maker => maker ??= string.Join(" ", new[] { ("Win32_ComputerSystem", "Manufacturer"), ("Win32_BaseBoard", "Manufacturer"), ("Win32_ComputerSystem", "Model") }.Select(q =>
    {
        try { using var s = new ManagementObjectSearcher($"SELECT {q.Item2} FROM {q.Item1}"); return s.Get().Cast<ManagementObject>().FirstOrDefault()?[q.Item2]?.ToString() ?? ""; } catch (ManagementException) { return ""; }
    })).ToUpperInvariant();
    static bool Is(params string[] names) => names.Any(Maker.Contains);

    /// <summary>Fontes que fazem sentido para a marca deste computador, da mais completa à mais simples.</summary>
    public static IEnumerable<(string Name, Func<Found> Read)> Sources()
    {
        if (Is("ASUS")) { yield return ("ASUS", Asus()); }
        if (Is("LENOVO")) { yield return ("Lenovo", Lenovo()); yield return ("Lenovo", LenovoFan()); }
        if (Is("DELL", "ALIENWARE")) { yield return ("Dell", Alienware()); yield return ("Dell", Dell()); }
        if (Is("HP", "HEWLETT")) { yield return ("HP", Hp()); yield return ("HP", Omen()); }
        if (Is("ACER", "PREDATOR", "NITRO")) yield return ("Acer", Acer());
        if (Is("MICRO-STAR", "MSI")) yield return ("MSI", Msi());
        if (Is("GIGABYTE", "AORUS")) { yield return ("Gigabyte", GigabyteBoard()); yield return ("Gigabyte", GigabyteLaptop()); }
    }

    // Notebooks ASUS: o mesmo comando de estado (DSTS) que os programas da marca usam.
    static Func<Found> Asus()
    {
        var f = Firmware.ByGuid("97845ED0-4E6D-11DE-8A39-0800200C9A66");
        var get = f?.Method(0x53545344);
        if (get == null) return null;
        long? State(uint device) { var v = f.Number(get, device); return (v & 0x10000) != 0 && v != 0xFFFFFFFE ? v & 0xFFFF : null; } // sem este sinal, a peça não existe
        return () =>
        {
            var r = new Found();
            if (State(0x00120094) is { } cpu && Found.Real(cpu)) r.Cpu = cpu;
            if (State(0x00120097) is { } gpu) r.Heat("Vídeo dedicado", gpu);
            foreach (var (id, name) in new[] { (0x00110013u, "Processador"), (0x00110014u, "Placa de vídeo"), (0x00110031u, "Central") })
                if (State(id) is { } v && v <= 120) r.Fan(name, v * 100);
            return r;
        };
    }

    static Func<Found> Lenovo()
    {
        var f = Firmware.ByGuid("DC2A8805-3A8C-41BA-A6F7-092E0089CD3B");
        var get = f?.Method(17);
        if (get == null) return null;
        long Of(uint id) { try { return f.Number(get, id); } catch (ManagementException) { return 0; } }
        return () =>
        {
            var r = new Found();
            if (Of(0x05040000) is var cpu && Found.Real(cpu)) r.Cpu = cpu;
            r.Heat("Vídeo dedicado", Of(0x05050000));
            long one = Of(0x04030001), two = Of(0x04030002), three = Of(0x04030004);
            if (one + two > 0 || r.Cpu != null) { r.Fan("Processador", one); r.Fan("Placa de vídeo", two); }
            if (three > 0) r.Fan("Sistema", three);
            return r;
        };
    }

    static Func<Found> LenovoFan()
    {
        var f = Firmware.ByName("LENOVO_FAN_METHOD");
        const string heat = "Fan_GetCurrentSensorTemperature", speed = "Fan_GetCurrentFanSpeed";
        if (f == null || !f.Has(heat) || !f.Has(speed)) return null;
        long Of(string m, int id) { try { return f.Number(m, id); } catch (ManagementException) { return 0; } }
        // Conforme a geração, os sensores são 3 e 4 ou 4 e 5.
        var shift = Found.Real(Of(heat, 3)) ? 0 : 1;
        return () =>
        {
            var r = new Found();
            if (Of(heat, 3 + shift) is var cpu && Found.Real(cpu)) r.Cpu = cpu;
            r.Heat("Vídeo dedicado", Of(heat, 4 + shift));
            if (r.Cpu != null) { r.Fan("Processador", Of(speed, shift)); r.Fan("Placa de vídeo", Of(speed, 1 + shift)); }
            return r;
        };
    }

    static Func<Found> Alienware()
    {
        var f = Firmware.ByGuid("A70591CE-A997-11DA-B012-B622A1EF5492");
        var get = f?.Name == "AWCCWmiMethodFunction" ? f.Method(0x14) : null;
        if (get == null) return null;
        long Of(int op, int arg = 0) { var v = f.Number(get, (uint)(op | arg << 8)) & 0xFFFFFFFF; return v >= 0xFFFFFFFE ? -1 : v; }
        var about = Of(2);
        if (about <= 0) return null;
        int fans = (int)(about & 0xFF), heats = (int)(about >> 8 & 0xFF);
        if (fans > 8 || heats > 16) return null;
        var ids = Enumerable.Range(0, fans + heats).Select(i => (int)(Of(3, i) & 0xFF)).ToArray();
        return () =>
        {
            var r = new Found();
            for (var i = 0; i < fans; i++) if (Of(5, ids[i]) is >= 0 and var rpm) r.Fan(i == 0 ? "Processador" : i == 1 ? "Placa de vídeo" : $"Ventoinha {i + 1}", rpm);
            for (var i = 0; i < heats; i++)
            {
                var v = Of(4, ids[fans + i]);
                if (i == 0 && Found.Real(v)) r.Cpu = v; else r.Heat(i == 1 ? "Vídeo dedicado" : $"Sensor {i + 1}", v);
            }
            return r;
        };
    }

    static Func<Found> Dell()
    {
        var f = Firmware.ByGuid("8A42EA14-4F2A-FD45-6422-0087F7A7E608");
        string fan = f?.Method(0x20), heat = f?.Method(0x22);
        if (fan == null || heat == null) return null;
        byte[] Of(string m) { try { using var r = f.Call(m, 0u); return Firmware.Bytes(r) ?? new byte[0]; } catch (ManagementException) { return new byte[0]; } }
        return () =>
        {
            var r = new Found();
            var a = Of(heat);
            for (var i = 0; i + 5 <= a.Length && a[i] != 0xFF; i += 5)
            {
                var v = (sbyte)a[i + 1];
                if (a[i] == 0 && Found.Real(v)) r.Cpu = v;
                else r.Heat(a[i] switch { 0x11 => "Vídeo dedicado", 0x22 or 0x52 or 0x62 or 0xBB => "Memória", 0x44 => "Gabinete", 0x55 => "Armazenamento", 0x73 => "Placa-mãe", 0x83 => "Carregador", _ => "Outro sensor" }, v);
            }
            a = Of(fan);
            for (var i = 0; i + 3 <= a.Length && a[i] != 0xFF; i += 3) r.Fan(a[i] switch { 0 => "Processador", 1 => "Placa de vídeo", _ => $"Ventoinha {i / 3 + 1}" }, a[i + 1] | a[i + 2] << 8);
            return r;
        };
    }

    // Linha profissional da HP: os sensores já vêm com nome e unidade.
    static Func<Found> Hp()
    {
        var search = new ManagementObjectSearcher(@"root\HP\InstrumentedBIOS", "SELECT * FROM HPBIOS_BIOSNumericSensor");
        return () =>
        {
            var r = new Found();
            foreach (ManagementObject o in search.Get())
                using (o)
                {
                    var name = o["Name"]?.ToString() ?? "";
                    var v = Convert.ToDouble(o["CurrentReading"]) * Math.Pow(10, Convert.ToInt32(o["UnitModifier"]));
                    switch (Convert.ToInt32(o["BaseUnits"]))
                    {
                        case 19: r.Fan(name.Contains("CPU") ? "Processador" : name, (long)v); break;
                        case 3: v = (v - 32) / 1.8; goto case 2;
                        case 4: v -= 273.15; goto case 2;
                        case 2: if (name.Contains("CPU") && r.Cpu == null && Found.Real(v)) r.Cpu = v; else r.Heat(name, v); break;
                    }
                }
            return r;
        };
    }

    // OMEN e Victus.
    static Func<Found> Omen()
    {
        var f = Firmware.ByGuid("5FB7F034-2C63-45E9-BE91-3D44E2C707E4");
        if (f == null || !f.Has("hpqBIOSInt128") || !f.Has("hpqBIOSInt4")) return null;
        var kind = new ManagementClass(@"root\wmi", "hpqBDataIn", null);
        byte[] Ask(string method, uint query, byte first)
        {
            using var q = kind.CreateInstance();
            q["Sign"] = new byte[] { 0x53, 0x45, 0x43, 0x55 }; q["Command"] = 0x20008u; q["CommandType"] = query; q["Size"] = 4u; q["hpqBData"] = new byte[] { first, 0, 0, 0 };
            using var r = f.Call(method, q);
            return r["OutData"] is ManagementBaseObject o && Convert.ToInt32(o["rwReturnCode"]) == 0 ? o["Data"] as byte[] : null;
        }
        return () =>
        {
            var r = new Found();
            if (Ask("hpqBIOSInt4", 0x23, 1) is { Length: > 0 } heat && Found.Real(heat[0])) r.Cpu = heat[0];
            if (Ask("hpqBIOSInt128", 0x2D, 0) is { Length: > 1 } level) { r.Fan("Processador", level[0] * 100); r.Fan("Placa de vídeo", level[1] * 100); }
            return r;
        };
    }

    static Func<Found> Acer()
    {
        var f = Firmware.ByGuid("7A4DDFE7-5B5D-40B4-8595-4408E0CC7F56");
        var get = f?.Method(5);
        if (get == null) return null;
        long? Of(int sensor) { var v = f.Number(get, (uint)(1 | sensor << 8)); return (v & 0xFF) == 0 ? v >> 8 & 0xFFFF : null; }
        return () =>
        {
            var r = new Found();
            if (Of(1) is { } cpu && Found.Real(cpu)) r.Cpu = cpu;
            if (Of(0x0A) is { } gpu) r.Heat("Vídeo dedicado", gpu);
            if (Of(3) is { } outside) r.Heat("Gabinete", outside);
            if (Of(2) is { } one) r.Fan("Processador", one);
            if (Of(6) is { } two) r.Fan("Placa de vídeo", two);
            return r;
        };
    }

    // Notebooks MSI: só a rotação é documentada. O identificador é um exemplo da Microsoft usado por várias marcas.
    static Func<Found> Msi()
    {
        var f = Firmware.ByGuid("ABBC0F6E-8EA1-11D1-00A0-C90629100000");
        if (f == null || f.Method(17) != "Get_Fan" || f.Method(29) != "Get_WMI") return null;
        var kind = new ManagementClass(@"root\wmi", "Package_32", null);
        byte[] Ask(string method)
        {
            using var q = kind.CreateInstance();
            q["Bytes"] = new byte[32];
            using var r = f.Call(method, q);
            return Firmware.Bytes(r) is { Length: >= 9 } b && b[0] != 0 ? b : null;
        }
        if (Ask("Get_WMI") is not { } version || version[1] <= 2) return null;
        return () =>
        {
            var r = new Found();
            if (Ask("Get_Fan") is { } b)
                for (var i = 0; i < 4; i++) { var v = b[1 + i * 2] << 8 | b[2 + i * 2]; if (v > 0 || i < 2) r.Fan(i == 0 ? "Processador" : i == 1 ? "Placa de vídeo" : $"Ventoinha {i + 1}", v == 0 ? 0 : 480000 / v); }
            return r;
        };
    }

    // Placas Gigabyte: seis temperaturas numeradas, sem dizer de qual peça são.
    static Func<Found> GigabyteBoard()
    {
        var f = Firmware.ByGuid("DEADBEEF-2001-0000-00A0-C90629100000");
        var get = f?.Method(0x125);
        if (get == null) return null;
        return () =>
        {
            var r = new Found();
            for (var i = 0; i < 6; i++) if ((sbyte)f.Number(get, i) is var v && v != 0) r.Heat($"Placa-mãe {i + 1}", v);
            return r;
        };
    }

    static Func<Found> GigabyteLaptop()
    {
        var f = Firmware.ByName("GB_WMIACPI_Get");
        if (f == null || !f.Has("getCpuTemp")) return null;
        long Of(string m) { if (!f.Has(m)) return 0; try { return f.Number(m); } catch (ManagementException) { return 0; } }
        static long Turn(long v) => (v & 0xFF) << 8 | v >> 8 & 0xFF; // a rotação vem com os bytes trocados
        return () =>
        {
            var r = new Found();
            if (Of("getCpuTemp") is var cpu && Found.Real(cpu)) r.Cpu = cpu;
            r.Heat("Vídeo dedicado", Of("getGpuTemp1"));
            r.Fan("Processador", Turn(Of("getRpm1"))); r.Fan("Placa de vídeo", Turn(Of("getRpm2")));
            return r;
        };
    }
}

/// <summary>Zonas térmicas do padrão ACPI, que muitos notebooks e alguns computadores de mesa informam.</summary>
sealed class Zones
{
    readonly Dictionary<string, double> first = new();
    readonly HashSet<string> alive = new();
    bool off;

    public void Read(Found r)
    {
        if (off) return;
        try
        {
            using var s = new ManagementObjectSearcher(@"root\wmi", "SELECT InstanceName, CurrentTemperature FROM MSAcpi_ThermalZoneTemperature");
            var n = 0;
            foreach (ManagementObject o in s.Get())
                using (o)
                {
                    var name = o["InstanceName"]?.ToString() ?? "";
                    var v = Convert.ToDouble(o["CurrentTemperature"]) / 10 - 273.15;
                    n++;
                    // Há placas que respondem sempre o mesmo número: só vale depois de mudar.
                    if (!first.TryGetValue(name, out var f)) first[name] = v; else if (Math.Abs(f - v) > .05) alive.Add(name);
                    if (alive.Contains(name)) r.Heat(n == 1 ? "Zona térmica" : $"Zona térmica {n}", v);
                }
            off = n == 0;
        }
        catch (ManagementException) { off = true; }
    }
}
