using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Microsoft.Web.WebView2.Wpf;
using Marevo.Core;
using Marevo.UI;

namespace Marevo;

public partial class BrowserWindow
{
    Popup passwordPrompt;

    public void OfferPassword(string origin, string user, string password)
    {
        if (IsPrivate || !Data.Settings.SavePasswords) return;
        var saved = Vault.Find(ProfileName, origin, user);
        if (saved != null && Vault.Reveal(saved) == password) return;

        if (passwordPrompt != null) passwordPrompt.IsOpen = false;
        var panel = new StackPanel();
        panel.Children.Add(Ui.Text(saved == null ? "Salvar esta senha?" : "Atualizar a senha salva?", 15, "Label", FontWeights.Bold));
        var detail = Ui.Text($"{(user.Length > 0 ? user + " em " : "")}{Engine.Host(origin)}", 12, "Label2");
        detail.Margin = new Thickness(0, 3, 0, 10);
        panel.Children.Add(detail);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var later = Ui.Push("Agora Não", () => passwordPrompt.IsOpen = false);
        later.Margin = new Thickness(0, 0, 8, 0);
        var save = Ui.Prominent(saved == null ? "Salvar" : "Atualizar", () =>
        {
            Vault.Set(ProfileName, origin, user, password);
            passwordPrompt.IsOpen = false;
        });
        buttons.Children.Add(later);
        buttons.Children.Add(save);
        panel.Children.Add(buttons);
        passwordPrompt = Ui.Popover(addressPill, panel, 300, persistent: true);
    }

    /// <summary>Oferece preencher a senha salva após o Windows Hello, só se a página pedir senha.</summary>
    public async void OfferFill(BrowserTab tab, string origin, string user, Func<Task> fill)
    {
        const string hasField = "[...document.querySelectorAll('input[type=password]')].some(e => e.offsetParent && !e.value && e.autocomplete !== 'new-password')";
        for (int i = 0; ; i++)
        {
            if (tab != current || tab.Core == null || Vault.Origin(tab.Core.Source) != origin) return;
            if (await tab.Core.ExecuteScriptAsync(hasField) == "true") break;
            if (i == 7) return;
            await Task.Delay(500);
        }
        if (passwordPrompt?.IsOpen == true) return;
        var panel = new StackPanel();
        panel.Children.Add(Ui.Text("Preencher a senha salva?", 15, "Label", FontWeights.Bold));
        var detail = Ui.Text($"{user} em {Engine.Host(origin)}", 12, "Label2");
        detail.Margin = new Thickness(0, 3, 0, 10);
        panel.Children.Add(detail);
        var button = Ui.Prominent("Preencher com Windows Hello", async () =>
        {
            passwordPrompt.IsOpen = false;
            if (await Hello.VerifyAsync(this, $"Preencher a senha de {Engine.Host(origin)}")) await fill();
        });
        panel.Children.Add(button);
        passwordPrompt = Ui.Popover(addressPill, panel, 300);
    }

    // ---------- Extensões ----------

    public async Task RefreshExtensionsAsync()
    {
        var profile = tabs.Where(t => !t.Shielded).Select(t => t.Core).FirstOrDefault(c => c != null)?.Profile;
        if (profile == null || IsPrivate) return;
        try
        {
            var list = await profile.GetBrowserExtensionsAsync();
            extensionButton.Visibility = list.Any(x => ChromeStore.Installed(x.Id) != null) ? Visibility.Visible : Visibility.Collapsed;
        }
        catch (Exception ex) { Data.Log(ex); }
    }

    async void ShowExtensions()
    {
        var profile = current?.Core?.Profile;
        if (profile == null) return;
        var items = new List<object>();
        foreach (var x in await profile.GetBrowserExtensionsAsync())
        {
            var info = ChromeStore.Installed(x.Id);
            if (info == null) continue;
            items.Add(Ui.Item(x.Name, () => OpenExtensionPage(x.Id, x.Name, info.Popup ?? info.Options),
                enabled: x.IsEnabled && (info.Popup ?? info.Options) != null));
        }
        // O motor não roda extensões no modo privado: elas não alcançam essas páginas.
        if (IsPrivate || current.Shielded) items.Add(Ui.Item("Extensões desligadas no modo privado", () => { }, enabled: false));
        items.Add(new Separator());
        items.Add(Ui.Item("Gerenciar Extensões…", () => OpenSettings(9), icon: Ui.Puzzle));
        Ui.Menu(Anchor(extensionButton), items.ToArray());
    }

    async void OpenExtensionPage(string id, string name, string page)
    {
        var view = new WebView2();
        var window = new Window
        {
            Title = name, Owner = this, Width = 420, Height = 560, Content = view, ShowInTaskbar = false,
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.Manual,
        };
        System.Windows.Shell.WindowChrome.SetWindowChrome(window, new System.Windows.Shell.WindowChrome { CaptionHeight = 0, GlassFrameThickness = new Thickness(-1), UseAeroCaptionButtons = false });
        window.SetResourceReference(BackgroundProperty, "Surface");
        window.SourceInitialized += (_, _) => Theme.Backdrop(window);
        // Sob o botão das extensões, e fecha ao clicar fora, como um painel do Safari.
        var anchor = Anchor(extensionButton);
        var at = anchor.TranslatePoint(new Point(anchor.ActualWidth / 2, anchor.ActualHeight + 6), this);
        var origin = PointToScreen(at);
        if (PresentationSource.FromVisual(this)?.CompositionTarget is { } target) origin = target.TransformFromDevice.Transform(origin);
        var right = origin.X + Math.Max(8, ActualWidth - at.X - 8);
        void Position() => (window.Left, window.Top) = (Math.Min(origin.X - window.Width / 2, right - window.Width), origin.Y);
        Position();
        var closing = false;
        window.Closing += (_, _) => closing = true;
        window.Deactivated += (_, _) => { if (!closing) window.Close(); };
        window.PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) window.Close(); };
        window.Closed += (_, _) => view.Dispose();
        window.Show();
        try
        {
            var options = Engine.Environment.CreateCoreWebView2ControllerOptions();
            options.ProfileName = ProfileId;
            await view.EnsureCoreWebView2Async(Engine.Environment, options);
            view.CoreWebView2.NavigationCompleted += async (_, _) =>
            {
                // O painel assume o tamanho que a extensão desenhou.
                await Task.Delay(150);
                if (closing || view.CoreWebView2 == null) return;
                using var size = System.Text.Json.JsonDocument.Parse(await view.CoreWebView2.ExecuteScriptAsync(
                    "(()=>{const b=document.body.getBoundingClientRect();return [b.width,Math.max(b.height,document.body.scrollHeight)]})()"));
                if (closing || size.RootElement.ValueKind != System.Text.Json.JsonValueKind.Array) return;
                window.Width = Math.Clamp(size.RootElement[0].GetDouble(), 200, 800);
                window.Height = Math.Clamp(size.RootElement[1].GetDouble(), 120, 600);
                Position();
            };
            view.CoreWebView2.Navigate($"chrome-extension://{id}/{page.TrimStart('/')}");
        }
        catch (Exception ex) { Data.Log(ex); window.Close(); }
    }

    bool installing;

    /// <summary>Baixa, confere a assinatura, pede confirmação e carrega uma extensão da loja.</summary>
    public async Task InstallExtensionAsync(string link)
    {
        var id = ChromeStore.ParseId(link);
        var profile = current?.Core?.Profile;
        if (id == null) { Alert.Show(this, "Link não reconhecido", "Cole o link da página da extensão na Chrome Web Store ou o ID dela."); return; }
        if (IsPrivate || current.Shielded || profile == null) { Alert.Show(this, "Indisponível na navegação privada", "Abra uma janela comum para instalar extensões."); return; }
        if (installing) return;
        installing = true;
        try
        {
            Toast("Baixando extensão…");
            using var package = await ChromeStore.DownloadAsync(id);
            if (!Alert.Show(this, $"Adicionar “{package.Info.Name}”?",
                    $"Ela pede acesso a:\n{package.Info.Permissions}\n\nInstale apenas extensões em que você confia.", "Adicionar", "Cancelar")) return;
            var folder = package.Commit();
            await profile.AddBrowserExtensionAsync(folder);
            await RefreshExtensionsAsync();
            Toast("Extensão adicionada.");
        }
        catch (Exception ex)
        {
            Data.Log(ex);
            Alert.Show(this, "Não foi possível instalar a extensão", ex.Message);
        }
        finally { installing = false; }
    }
}
