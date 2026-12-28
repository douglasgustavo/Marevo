global using Page = Marevo.Core.Page;
using System.Windows;
using Microsoft.Web.WebView2.Core;
using Marevo.Core;
using Marevo.UI;
using System.IO;

namespace Marevo;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, a) => { Data.Log(a.Exception); a.Handled = true; };

        // Uma única instância: duas dividiriam o mesmo perfil e sobrescreveriam os dados.
        if (!SingleInstance.Acquire(e.Args)) { Shutdown(); return; }

        Data.Load();
        Loc.Start(Data.Settings.Language, Loc.Table(Path.Combine(Engine.AssetsFolder, "idiomas.tsv")));
        Theme.Start();
        Shield.Apply();
        AdBlocker.Start();

        // Antes do motor: o que for escolhido (DNS, cookies) já vale na primeira página.
        if (Data.Settings.ShowWelcome)
        {
            var mode = ShutdownMode;
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Welcome.Show(null);
            ShutdownMode = mode;
        }

        try { await Engine.StartAsync(); }
        catch (WebView2RuntimeNotFoundException)
        {
            Alert.Show(null, "Falta um componente", "O Microsoft Edge WebView2 Runtime não está instalado. Ele é necessário para exibir páginas.");
            Shutdown();
            return;
        }

        var url = e.Args.FirstOrDefault(a => !a.StartsWith('-'));
        var window = new BrowserWindow(Data.Settings.CurrentProfile, false);
        window.Show();
        window.Restore(url);
        if (e.Args.Contains("--pin")) _ = window.PinToTaskbarAsync();
        Recorder.Start();
        if (Data.Settings.CheckUpdates && !Core.Package.Store) _ = Core.NewVersion.CheckAsync();
        SingleInstance.Listen(u => Dispatcher.Invoke(() =>
        {
            var w = Windows.OfType<BrowserWindow>().FirstOrDefault(x => !x.IsPrivate);
            if (w == null) { w = new BrowserWindow(Data.Settings.CurrentProfile, false); w.Show(); }
            if (u.Length > 0) w.NewTab(u);
            if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
            w.Activate();
        }));
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Recorder.Flush();
        Data.SaveNow();
        NewVersion.InstallOnExit();
        base.OnExit(e);
    }
}
