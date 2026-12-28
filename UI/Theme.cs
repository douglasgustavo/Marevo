using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using Marevo.Core;

namespace Marevo.UI;

public static class Theme
{
    public static bool Dark { get; private set; }
    public static bool Glass { get; private set; }
    public static bool Motion => SystemParameters.ClientAreaAnimation;
    public static event Action Changed;

    public static void Start()
    {
        SystemEvents.UserPreferenceChanged += (_, _) => Application.Current.Dispatcher.BeginInvoke(Apply);
        Apply();
    }

    static int Personalize(string name, int fallback) =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", name, fallback) as int? ?? fallback;

    /// <summary>Cores escuras para um trecho da janela, seja qual for o tema (barra sobre o Monitor de Atividade).</summary>
    public static readonly ResourceDictionary Night = MakeNight();
    static ResourceDictionary MakeNight()
    {
        var d = new ResourceDictionary();
        foreach (var (key, hex) in new[] { ("Label", "#FFF1F6F6"), ("Label2", "#FFB9C6CB"), ("Control", "#1FFFFFFF"), ("Capsule", "#1AFFFFFF"), ("Stroke", "#26FFFFFF"), ("Hover", "#1FFFFFFF"),
            ("Selected", "#3DFFFFFF"), ("TabGlass", "#14FFFFFF"), ("Track", "#47000000"), ("Segment", "#38FFFFFF"), ("LightOff", "#FFA9B7BD"), ("Highlight", "#26FFFFFF"), ("Danger", "#FFFF8578"), ("Surface", "#FF121A20"), ("Panel", "#FF222D35") })
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            d[key] = b;
        }
        return d;
    }

    public static void Apply()
    {
        var s = Data.Settings;
        Dark = s.Appearance == "dark" || (s.Appearance == "auto" && Personalize("AppsUseLightTheme", 1) == 0);
        Glass = s.Transparency && Personalize("EnableTransparency", 1) == 1 && !SystemParameters.HighContrast
                && Environment.OSVersion.Version.Build >= 22621;

        Color accent;
        try { accent = (Color)ColorConverter.ConvertFromString(s.Accent); }
        catch { accent = Color.FromRgb(0, 134, 139); }

        Set("Window", Glass ? (Dark ? "#B3131C22" : "#A6EEF4F4") : (Dark ? "#FF1B242B" : "#FFE6ECEC"));
        Set("Surface", Dark ? "#FF121A20" : "#FFFFFFFF");
        // Fundo dos Ajustes: fino, para as janelas de trás aparecerem desfocadas.
        Set("Sheet", Glass ? (Dark ? "#40131C22" : "#59EEF4F4") : (Dark ? "#FF1B242B" : "#FFE6ECEC"));
        Set("Panel", Glass ? (Dark ? "#801E282F" : "#A6FFFFFF") : (Dark ? "#FF222D35" : "#FFF4F8F8"));
        Set("Menu", Dark ? "#FF1E282F" : "#FFF8FBFB");
        // Com vidro, o tom dos menus e painéis é calculado pelo fundo (Glass.Tint).
        Set("MenuTint", Glass ? "#00FFFFFF" : (Dark ? "#FF1E282F" : "#FFF8FBFB"));
        Set("GlassTint", Glass ? (Dark ? "#CC1E282F" : "#CCFFFFFF") : (Dark ? "#FF1E282F" : "#FFF8FBFB"));
        Set("Track", Dark ? "#47000000" : "#12000000");
        Set("Segment", Dark ? "#38FFFFFF" : "#1A000000");
        Set("Danger", Dark ? "#FFFF8578" : "#FFC2362B");
        Set("LightOff", Dark ? "#FFA9B7BD" : "#FF5B6A73");
        Application.Current.Resources[SystemParameters.MenuPopupAnimationKey] =
            Motion ? System.Windows.Controls.Primitives.PopupAnimation.Fade : System.Windows.Controls.Primitives.PopupAnimation.None;
        Set("Control", Dark ? "#1FFFFFFF" : "#8CFFFFFF");
        Set("Capsule", Dark ? "#1AFFFFFF" : "#73FFFFFF");
        Set("Selected", Dark ? "#3DFFFFFF" : "#D9FFFFFF");
        Set("TabGlass", Dark ? "#14FFFFFF" : "#52FFFFFF");
        var shine = new LinearGradientBrush((Color)ColorConverter.ConvertFromString(Dark ? "#4DFFFFFF" : "#FFFFFFFF"),
            (Color)ColorConverter.ConvertFromString(Dark ? "#14FFFFFF" : "#1F000000"), 90);
        shine.Freeze();
        Application.Current.Resources["Highlight"] = shine;
        Set("Hover", Dark ? "#1FFFFFFF" : "#14000000");
        Hue.Apply(Dark);
        // Sob o mouse, só um realce liso: sem brilho nem borda acesa.
        Set("GlassFill", Dark ? "#17FFFFFF" : "#0D000000");
        Set("GlassRim", "#00FFFFFF");
        Set("Stroke", Dark ? "#26FFFFFF" : "#1F000000");
        Set("Label", Dark ? "#FFF1F6F6" : "#FF12212A");
        Set("Label2", Dark ? "#FFB9C6CB" : "#FF4A5A63");
        Set("SwitchOff", Dark ? "#FF3C4A53" : "#FFD3DDDD");
        Set("SwitchOn", Dark ? "#FF1FA39A" : "#FF00868B");
        Application.Current.Resources["Accent"] = Frozen(Dark ? Color.FromRgb((byte)(accent.R + (255 - accent.R) * .3), (byte)(accent.G + (255 - accent.G) * .3), (byte)(accent.B + (255 - accent.B) * .3)) : accent);
        // Preenchimento mais escuro para o texto branco continuar legível.
        Application.Current.Resources["AccentFill"] = Frozen(Color.FromRgb((byte)(accent.R * .82), (byte)(accent.G * .82), (byte)(accent.B * .82)));

        Night["Menu"] = Frozen(Color.FromRgb(30, 40, 47));
        Night["MenuTint"] = Frozen(Color.FromArgb((byte)(Glass ? 0 : 255), 30, 40, 47));
        foreach (Window w in Application.Current.Windows) Backdrop(w);
        Changed?.Invoke();

        Night["GlassFill"] = Frozen(Color.FromArgb(0x17, 255, 255, 255));
        Night["GlassRim"] = Brushes.Transparent;
        static void Set(string key, string hex) =>
            Application.Current.Resources[key] = Frozen((Color)ColorConverter.ConvertFromString(hex));
        static SolidColorBrush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

    /// <summary>Aplica o material translúcido do Windows 11 atrás da janela.</summary>
    public static void Backdrop(Window w)
    {
        var hwnd = new WindowInteropHelper(w).Handle;
        if (hwnd == IntPtr.Zero) return;
        if (Shield.Covers(hwnd)) Shield.Guard(hwnd);
        if (HwndSource.FromHwnd(hwnd) is { CompositionTarget: { } target }) target.BackgroundColor = Colors.Transparent;
        // Sem o menu de sistema o Windows não desenha os próprios botões sobre os nossos.
        SetWindowLongPtr(hwnd, -16, GetWindowLongPtr(hwnd, -16) & ~0x80000);
        var full = w is BrowserWindow { FullScreen: true };
        int dark = Dark ? 1 : 0, round = full ? 1 : 2, border = full ? -2 : -1, backdrop = Glass ? 3 : 1;
        DwmSetWindowAttribute(hwnd, 20, ref dark, 4);      // modo escuro
        DwmSetWindowAttribute(hwnd, 33, ref round, 4);     // cantos arredondados, retos em tela cheia
        DwmSetWindowAttribute(hwnd, 34, ref border, 4);    // linha de 1 px em volta: nenhuma em tela cheia
        DwmSetWindowAttribute(hwnd, 38, ref backdrop, 4);  // acrílico
    }
}
