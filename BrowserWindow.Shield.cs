using System.Windows.Interop;
using System.Windows.Threading;
using Marevo.Core;

namespace Marevo;

/// <summary>Modo Privacidade de uma aba só: a janela some das capturas enquanto a aba protegida está à vista.</summary>
public partial class BrowserWindow
{
    bool tabHidden;
    IntPtr hiddenHandle;

    /// <summary>Vai junto de “Personalizar Barra de Ferramentas” em todo menu que o mostra.</summary>
    System.Windows.Controls.MenuItem ShieldTabItem() =>
        UI.Ui.Item("Modo Privacidade Nesta Aba", () => SetShield(current, !current.Shielded), check: current?.Shielded == true, enabled: current != null, icon: UI.Ui.Shield);

    public void SetShield(BrowserTab tab, bool on)
    {
        if (tab.Shielded != on)
        {
            tab.Shielded = on;
            // A página é recarregada no outro perfil.
            tab.Recreate();
            if (tab == current) Select(tab, true);
        }
        ApplyTabShield();
        RenderTabs();
        UpdateChrome(false);
    }

    void ApplyTabShield()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        var hide = current?.Shielded == true;
        if (hwnd == IntPtr.Zero || hide == tabHidden) return;
        tabHidden = hide;
        hiddenHandle = hwnd;
        if (hide) Shield.Window(hwnd, true);
        else
        {
            // Só devolve a janela depois que a página protegida já saiu da tela.
            var wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            wait.Tick += (_, _) => { wait.Stop(); if (!tabHidden) Shield.Window(hwnd, false); };
            wait.Start();
        }
    }
}
