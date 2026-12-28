using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO.Pipes;
using System.Linq;
using System.Management;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Marevo.Sensors;

/// <summary>
/// A única parte do Marevo que roda como administrador. Só lê temperaturas e rotações e as entrega por um canal de
/// mão única: não recebe nenhum comando nem altera nada. Liga quando o monitor pede e se encerra após 1 minuto sem uso.
/// </summary>
sealed class Service : ServiceBase
{
    public const string Name = "XBrowserSensores";
    Service() => ServiceName = Name;

    static void Main(string[] args)
    {
        if (args.Contains("--console")) { Serve(new ManualResetEvent(false)); return; }
        Run(new Service());
    }

    readonly ManualResetEvent stop = new(false);
    protected override void OnStart(string[] args) => new Thread(() =>
    {
        try { Serve(stop); } catch (Exception ex) { EventLog.WriteEntry(ex.ToString(), EventLogEntryType.Error); }
        Stop();
    }) { IsBackground = true }.Start();
    protected override void OnStop() => stop.Set();

    static void Serve(WaitHandle stop)
    {
        var rules = new PipeSecurity();
        rules.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
        rules.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.InteractiveSid, null), PipeAccessRights.Read, AccessControlType.Allow));
        rules.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User, PipeAccessRights.FullControl, AccessControlType.Allow));
        using var pipe = new NamedPipeServerStream(Name, PipeDirection.Out, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 4096, rules);
        var source = new Source();
        var text = "";
        var read = Stopwatch.StartNew();
        while (true)
        {
            var wait = pipe.BeginWaitForConnection(null, null);
            if (WaitHandle.WaitAny(new[] { stop, wait.AsyncWaitHandle }, 60000) != 1) return;
            try
            {
                pipe.EndWaitForConnection(wait);
                if (text == "" || read.ElapsedMilliseconds > 1800) { text = source.Read(); read.Restart(); }
                var bytes = Encoding.UTF8.GetBytes(text);
                pipe.Write(bytes, 0, bytes.Length);
                if (!Task.Run(() => { try { pipe.WaitForPipeDrain(); } catch (Exception) { } }).Wait(1000)) return; // quem pediu não leu: recomeça limpo no próximo pedido
            }
            catch (System.IO.IOException) { }
            if (pipe.IsConnected) pipe.Disconnect();
        }
    }
}

/// <summary>Escolhe, na primeira leitura, de onde este computador responde: chip da placa ou firmware do fabricante.</summary>
sealed class Source
{
    readonly Zones zones = new();
    readonly List<(string Name, Func<Found> Read)> left = new();
    (string Name, Func<Found> Read) chosen;
    string problem = "";
    bool started;

    static bool Refused(Exception ex) => ex is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException or InvalidCastException or FormatException or OverflowException or IndexOutOfRangeException or NullReferenceException;

    public string Read()
    {
        var r = new Found();
        if (!started)
        {
            started = true;
            try { if (new Chip() is { Name: not null } chip) left.Add((chip.Name, chip.Read)); } catch (Exception ex) when (Refused(ex)) { problem = ex.Message; }
            try { foreach (var s in Makers.Sources()) if (s.Read != null) left.Add(s); } catch (Exception ex) when (Refused(ex)) { problem = ex.Message; }
        }
        if (chosen.Read != null) { try { r = chosen.Read(); } catch (Exception ex) when (Refused(ex)) { problem = ex.Message; } }
        else
            while (left.Count > 0 && chosen.Read == null)
            {
                try { var got = left[0].Read(); if (got.Any) (chosen, r) = (left[0], got); } catch (Exception ex) when (Refused(ex)) { problem = ex.Message; }
                left.RemoveAt(0);
            }
        if (r.Cpu == null) zones.Read(r);
        var json = r.Json(chosen.Name ?? "ACPI");
        return r.Any ? json : "{\"why\":\"" + new string(problem.Where(c => c >= ' ' && c != '"' && c != '\\').ToArray()) + "\"," + json.Substring(1);
    }
}

/// <summary>
/// Chip Nuvoton das placas ASUS, lido pelo canal que a própria placa oferece ao Windows (WMI "ASUSHW"), sem driver.
/// Os endereços são os documentados no driver nct6775 do Linux.
/// </summary>
sealed class Chip
{
    const string ReadSio = "1381189967", ReadHardware = "1380472653"; // "RSIO" e "RHWM"
    static readonly Dictionary<int, string> known = new()
    {
        [0xC560] = "NCT6779D", [0xC800] = "NCT6791D", [0xC910] = "NCT6792D", [0xD120] = "NCT6793D", [0xD350] = "NCT6795D",
        [0xD420] = "NCT6796D", [0xD428] = "NCT6798D", [0xD450] = "NCT6797D", [0xD800] = "NCT6799D",
    };
    static readonly int[] fans = { 0x4C0, 0x4C2, 0x4C4, 0x4C6, 0x4C8, 0x4CA, 0x4CE };
    readonly ManagementObject board;
    readonly string method;
    public readonly string Name;
    readonly bool talks; // o processador AMD envia a própria temperatura ao chip

    public Chip()
    {
        try
        {
            var type = new ManagementClass(@"root\wmi", "ASUSHW", null);
            string Find(string id) => type.Methods.Cast<MethodData>().FirstOrDefault(m => m.Qualifiers.Cast<QualifierData>().Any(q => q.Name == "WmiMethodId" && q.Value.ToString() == id))?.Name;
            var sio = Find(ReadSio);
            method = Find(ReadHardware);
            board = type.GetInstances().Cast<ManagementObject>().FirstOrDefault();
            if (sio == null || method == null || board == null) return;
            int Sio(int index)
            {
                using var p = board.GetMethodParameters(sio);
                p["Index"] = (byte)index; p["LDN"] = (byte)0x0B;
                using var r = board.InvokeMethod(sio, p, null);
                return Convert.ToInt32(r["Data"]) & 0xFF;
            }
            var id = Sio(0x20) << 8 | Sio(0x21);
            known.TryGetValue(id & 0xFFF8, out Name);
            talks = id >= 0xD400;
        }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { Name = null; }
    }

    int Byte(int register)
    {
        using var p = board.GetMethodParameters(method);
        p["Bank"] = (byte)(register >> 8); p["Index"] = (byte)register;
        using var r = board.InvokeMethod(method, p, null);
        return Convert.ToInt32(r["Data"]) & 0xFF;
    }
    int Word(int register) => Byte(register) << 8 | Byte(register + 1);

    public Found Read()
    {
        var r = new Found();
        var cpu = talks ? (Word(0x409) >> 5) * .125 : 0;
        if (Found.Real(cpu)) r.Cpu = cpu; else if ((sbyte)Byte(0x491) is var socket) r.Heat("Soquete do processador", socket);
        r.Board = (sbyte)Byte(0x490);
        for (var i = 0; i < fans.Length; i++) { var v = Word(fans[i]); r.Fan(i == 1 ? "Processador" : $"Ventoinha {i + 1}", v == 0xFFFF ? 0 : v); }
        // Só as tensões cujo significado não depende de como a placa foi montada.
        foreach (var (name, register, step) in new[] { ("Processador", 0x480, .008), ("Linha de 3,3 V", 0x483, .016), ("3,3 V em espera", 0x487, .016), ("Bateria da placa", 0x488, .016) })
            if (Byte(register) * step is > .1 and var volts) r.Volts.Add((name, volts));
        return r;
    }
}
