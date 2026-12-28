using Marevo.Core;
using Windows.UI.Shell;

namespace Marevo;

public partial class BrowserWindow
{
    /// <summary>Pedido vindo do instalador. Só o próprio programa, à vista, pode pedir; quem decide é a pessoa.</summary>
    public async Task PinToTaskbarAsync()
    {
        await Task.Delay(1500);
        try
        {
            Activate();
            var bar = TaskbarManager.GetDefault();
            if (await bar.IsCurrentAppPinnedAsync()) return;
            if (bar.IsSupported && bar.IsPinningAllowed && await bar.RequestPinCurrentAppAsync()) return;
        }
        catch (Exception ex) { Data.Log(ex); }
        Toast("Para fixar: botão direito no ícone do Marevo na barra de tarefas › Fixar na barra de tarefas.");
    }
}
