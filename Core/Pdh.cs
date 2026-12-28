using System.Runtime.InteropServices;

namespace Marevo.Core;

/// <summary>Contadores de desempenho do Windows, pelos nomes em inglês (valem em qualquer idioma). Não exige administrador.</summary>
sealed class Pdh : IDisposable
{
    IntPtr query;
    readonly Dictionary<string, IntPtr> counters = new();

    public Pdh() => PdhOpenQuery(null, IntPtr.Zero, out query);

    /// <summary>Falso quando o computador não tem o contador.</summary>
    public bool Add(string key, string path)
    {
        if (query == IntPtr.Zero || PdhAddEnglishCounter(query, path, IntPtr.Zero, out var c) != 0) return false;
        counters[key] = c;
        return true;
    }

    public void Collect() { if (query != IntPtr.Zero) PdhCollectQueryData(query); }

    public List<(string Name, double Value)> Read(string key)
    {
        var list = new List<(string, double)>();
        if (!counters.TryGetValue(key, out var c)) return list;
        uint size = 0;
        if (PdhGetFormattedCounterArray(c, 0x8200, ref size, out _, IntPtr.Zero) != 0x800007D2 || size == 0) return list; // double, sem teto de 100
        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (PdhGetFormattedCounterArray(c, 0x8200, ref size, out var count, buffer) != 0) return list;
            for (int i = 0; i < count; i++)
            {
                var item = buffer + i * 24;
                // Uma leitura recusada (núcleo totalmente parado dá valor negativo) conta como zero, para nenhum item sumir da lista.
                var valid = Marshal.ReadInt32(item, 8) is 0 or 1;
                list.Add((Marshal.PtrToStringUni(Marshal.ReadIntPtr(item)), valid ? BitConverter.Int64BitsToDouble(Marshal.ReadInt64(item, 16)) : 0));
            }
        }
        finally { Marshal.FreeHGlobal(buffer); }
        return list;
    }

    public void Dispose() { if (query != IntPtr.Zero) PdhCloseQuery(query); query = IntPtr.Zero; }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode, EntryPoint = "PdhOpenQueryW")] static extern uint PdhOpenQuery(string source, IntPtr data, out IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode, EntryPoint = "PdhAddEnglishCounterW")] static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr data, out IntPtr counter);
    [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll")] static extern uint PdhCloseQuery(IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode, EntryPoint = "PdhGetFormattedCounterArrayW")] static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint size, out uint count, IntPtr items);
}
