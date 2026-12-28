using System.Runtime.InteropServices;

namespace Marevo.Core;

/// <summary>
/// Modo Privacidade: pede ao Windows para deixar as janelas do navegador fora de capturas e gravações de tela.
/// Vale para tudo (On) ou só para as janelas que estão mostrando uma aba protegida (Window).
/// Menus e avisos são janelas próprias, por isso cada uma que nasce também é protegida.
/// </summary>
public static class Shield
{
    const uint Hidden = 0x11, Black = 1; // some da captura; em Windows mais antigo, aparece preta
    delegate void Hook(IntPtr hook, uint what, IntPtr hwnd, int id, int child, uint thread, uint time);
    static readonly Hook born = (_, _, hwnd, id, _, _, _) => { if (id == 0 && hwnd != IntPtr.Zero) Guard(hwnd); };
    static IntPtr created, shown;

    public static bool On => Data.Settings.PrivacyMode;

    static readonly HashSet<IntPtr> windows = new();

    public static bool Covers(IntPtr hwnd) => On || windows.Contains(hwnd) || windows.Contains(GetAncestor(hwnd, 3));

    /// <summary>Esconde ou devolve uma janela só, e os menus que são dela.</summary>
    public static void Window(IntPtr hwnd, bool hide)
    {
        if (hwnd != IntPtr.Zero && (hide ? windows.Add(hwnd) : windows.Remove(hwnd))) Apply();
    }

    public static void Set(bool on)
    {
        Data.Settings.PrivacyMode = on;
        Apply();
        Data.Save();
    }

    public static void Apply()
    {
        var pid = Environment.ProcessId;
        var watch = On || windows.Count > 0;
        if (watch && created == IntPtr.Zero)
        {
            created = SetWinEventHook(0x8000, 0x8000, IntPtr.Zero, born, pid, 0, 0);
            shown = SetWinEventHook(0x8002, 0x8002, IntPtr.Zero, born, pid, 0, 0);
        }
        else if (!watch && created != IntPtr.Zero)
        {
            UnhookWinEvent(created); UnhookWinEvent(shown);
            created = shown = IntPtr.Zero;
        }
        EnumWindows((h, _) => { GetWindowThreadProcessId(h, out var owner); if (owner == pid) Guard(h); return true; }, IntPtr.Zero);
    }

    /// <summary>Protege uma janela, ou a devolve ao normal quando o modo está desligado.</summary>
    public static void Guard(IntPtr hwnd)
    {
        if (GetAncestor(hwnd, 2) != hwnd) return; // só janelas principais aceitam
        GetWindowDisplayAffinity(hwnd, out var now);
        if (!Covers(hwnd)) { if (now != 0) SetWindowDisplayAffinity(hwnd, 0); return; }
        if (now == 0 && !SetWindowDisplayAffinity(hwnd, Hidden)) SetWindowDisplayAffinity(hwnd, Black);
    }

    delegate bool Each(IntPtr h, IntPtr p);
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint affinity);
    [DllImport("user32.dll")] static extern bool GetWindowDisplayAffinity(IntPtr h, out uint affinity);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern bool EnumWindows(Each each, IntPtr p);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, Hook hook, int pid, uint thread, uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
}
