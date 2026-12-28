using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Microsoft.Win32;
using IOPath = System.IO.Path;

namespace Marevo.Setup;

class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        var silent = args.Contains("--silent");
        var self = Setup.Self;
        string After(string name) { var i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        var folder = After("--remove");

        if (Setup.IsPortable)
        {
            try
            {
                if (!Setup.PortableReady) { var w = new Wizard(null, true); new Application().Run(w); if (!w.Ready) return 1; }
                Setup.StartPortable(args);
                return 0;
            }
            catch (Exception ex) { MessageBox.Show("Não foi possível abrir o Marevo portátil nesta pasta. " + ex.Message, "Marevo"); return 1; }
        }
        if (args.Contains("--remove-all")) return RemoveElevated(self);

        var installing = folder == null && HasPayload();
        if (!installing && folder == null)
        {
            // Um programa aberto não apaga a si mesmo: quem remove é uma cópia temporária.
            var copy = IOPath.Combine(IOPath.GetTempPath(), $"Marevo-remover-{Guid.NewGuid():N}.exe");
            File.Copy(self, copy);
            Process.Start(new ProcessStartInfo(copy, $"--remove \"{IOPath.GetDirectoryName(self)}\"" + (silent ? " --silent" : "")) { UseShellExecute = false, WorkingDirectory = IOPath.GetTempPath() });
            return 0;
        }
        try
        {
            if (!silent) { new Application().Run(new Wizard(folder)); return 0; }
            var kind = args.Contains("--portable") ? Kind.Portable : args.Contains("--all") ? Kind.All : Kind.User;
            if (installing)
            {
                var to = After("--folder") ?? (kind == Kind.Portable ? null : Setup.Installed(kind == Kind.All)) ?? Setup.Default(kind);
                if (kind == Kind.Portable) { Setup.MakePortable(to, _ => { }); return 0; }
                if (!Setup.Close(to)) return 2;
                // Numa atualização, o atalho na área de trabalho fica como a pessoa deixou.
                var desktop = !args.Contains("--no-desktop") && (!args.Contains("--update") || Setup.HasDesktop(kind == Kind.All));
                var start = !args.Contains("--no-start") && (!args.Contains("--update") || Setup.HasStart(kind == Kind.All));
                try
                {
                    if (kind == Kind.All && !Setup.Admin) Setup.Elevated(self, $"--silent --all --folder \"{to}\"" + (desktop ? "" : " --no-desktop") + (start ? "" : " --no-start"));
                    else Setup.Install(kind, to, desktop, _ => { }, start);
                }
                // Reabre a versão que houver, mesmo se a permissão for negada. Quem reabre é o processo sem administrador.
                finally { if (args.Contains("--relaunch")) Process.Start(new ProcessStartInfo(IOPath.Combine(to, "Marevo.exe")) { UseShellExecute = true }); }
            }
            else
            {
                if (!Setup.Close(folder)) return 2;
                Remove(folder);
            }
            return 0;
        }
        catch (Exception ex) when (silent) { Console.Error.WriteLine(ex); return 1; }
        finally { if (folder != null) Vanish(self); }
    }

    /// <summary>A instalação para todos só sai com administrador; a do usuário, não.</summary>
    internal static void Remove(string folder)
    {
        if (Setup.Installed(true) is { } all && all.Equals(IOPath.GetFullPath(folder).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) Setup.Elevated(IOPath.Combine(all, Setup.Remover), "--remove-all");
        else Setup.Remove(folder, false);
    }

    /// <summary>Já como administrador: sai da própria pasta (o Windows deixa mover um programa aberto) e apaga o resto.</summary>
    static int RemoveElevated(string self)
    {
        var folder = IOPath.GetDirectoryName(self);
        if (!Setup.Admin || Setup.Installed(true) is not { } all || !all.Equals(folder, StringComparison.OrdinalIgnoreCase)) return 1;
        if (!Setup.Close(folder)) return 2;
        var away = IOPath.Combine(IOPath.GetDirectoryName(folder), $"Marevo-remover-{Guid.NewGuid():N}.exe");
        try { File.Move(self, away); Setup.Remove(folder, true); return 0; }
        catch (Exception) { return 1; }
        finally { Vanish(away); }
    }

    static void Vanish(string file)
    {
        if (!IOPath.GetFileName(file).StartsWith("Marevo-remover-") || !File.Exists(file)) return;
        Process.Start(new ProcessStartInfo(IOPath.Combine(Environment.SystemDirectory, "cmd.exe"), $"/c ping -n 3 127.0.0.1 >nul & del \"{file}\"") { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Environment.SystemDirectory });
    }

    static bool HasPayload() { using var p = Setup.Payload(); return p != null; }
}

class Wizard : Window
{
    readonly string removing;
    readonly bool dark = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0;
    readonly StackPanel body = new() { Margin = new Thickness(36, 8, 36, 28) };
    bool busy;

    Brush Paint(string light, string night) => (Brush)new BrushConverter().ConvertFromString(dark ? night : light);
    Brush Label => Paint("#12212A", "#F1F6F6");
    Brush Label2 => Paint("#4A5A63", "#B9C6CB");
    Brush Fill => Paint("#006E72", "#006E72"); // branco sobre este turquesa: 6,1:1

    public bool Ready { get; private set; }

    public Wizard(string folder, bool portable = false)
    {
        removing = folder;
        Title = folder == null ? "Instalar o Marevo" : "Desinstalar o Marevo";
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.CanMinimize;
        Width = 540; SizeToContent = SizeToContent.Height; WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); FontSize = 13; UseLayoutRounding = true;
        Icon = Picture();

        var red = new Button { Width = 34, Height = 26, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 12, 0), IsCancel = true, ToolTip = "Fechar", Template = Dot() };
        AutomationProperties.SetName(red, "Fechar");
        red.Click += (_, _) => Close();
        var card = new Border
        {
            Background = Paint("#FFFFFF", "#16212A"), BorderBrush = Paint("#22000000", "#33FFFFFF"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(20), Margin = new Thickness(20),
            Effect = new DropShadowEffect { BlurRadius = 20, ShadowDepth = 4, Direction = 270, Opacity = .28 },
            Child = new StackPanel { Children = { red, body } },
        };
        card.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
        Content = card;
        Closing += (_, e) => e.Cancel = busy; // não interrompe no meio da cópia
        if (portable) Loaded += (_, _) => _ = Work("Preparando o Marevo…", Setup.PreparePortable, () => { Ready = true; Close(); }, Close);
        else if (folder == null) AskInstall(); else AskRemove();
    }

    static BitmapImage Picture() => new(new Uri("pack://application:,,,/marevo.png"));

    void Page(string title, string text, params UIElement[] rest)
    {
        body.Children.Clear();
        var image = new Image { Source = Picture(), Width = 84, Height = 84, Margin = new Thickness(0, 0, 0, 12) };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        body.Children.Add(image);
        body.Children.Add(new TextBlock { Text = title, FontSize = 22, FontWeight = FontWeights.SemiBold, Foreground = Label, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap });
        body.Children.Add(new TextBlock { Text = text, Foreground = Label2, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 20), LineHeight = 19 });
        foreach (var r in rest) body.Children.Add(r);
    }

    Kind kind = Setup.Installed(true) != null || Setup.Installed(false) == null ? Kind.All : Kind.User;
    readonly Dictionary<Kind, string> folders = new();
    bool desktopLink = true, startLink = true, pinTaskbar;

    void AskInstall()
    {
        string Current(Kind k) => k == Kind.Portable ? null : Setup.Installed(k == Kind.All);
        foreach (Kind k in Enum.GetValues(typeof(Kind))) if (!folders.ContainsKey(k)) folders[k] = Current(k) ?? Setup.Default(k);
        var updating = Setup.Installed(true) != null || Setup.Installed(false) != null;
        var desktop = Check("Criar atalho na Área de Trabalho", desktopLink);
        desktop.Click += (_, _) => desktopLink = desktop.IsChecked == true;
        var start = Check("Adicionar ao menu Iniciar", startLink);
        var pin = Check("Fixar na barra de tarefas (o Windows pede sua confirmação)", pinTaskbar);
        start.Click += (_, _) => startLink = start.IsChecked == true;
        // Só dá para fixar um programa que está no menu Iniciar.
        pin.Click += (_, _) => { pinTaskbar = pin.IsChecked == true; if (pinTaskbar) { start.IsChecked = startLink = true; } start.IsEnabled = !pinTaskbar; };
        start.IsEnabled = !pinTaskbar;
        var shortcuts = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Children = { desktop, start, pin } };
        foreach (CheckBox box in shortcuts.Children) { box.Margin = new Thickness(0, 0, 0, 6); box.HorizontalAlignment = HorizontalAlignment.Left; }
        var path = new TextBlock { Foreground = Label, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        var go = Push("", true, () => InstallAsync());
        var cards = new Dictionary<Kind, RadioButton>();
        void Show()
        {
            path.Text = folders[kind]; path.ToolTip = folders[kind];
            shortcuts.Visibility = kind == Kind.Portable ? Visibility.Collapsed : Visibility.Visible;
            go.Content = kind == Kind.Portable ? "Criar Portátil" : Current(kind) != null ? "Atualizar" : "Instalar";
        }
        RadioButton Option(Kind k, string title, string text)
        {
            var r = new RadioButton { Tag = k, IsChecked = k == kind, GroupName = "tipo", Template = Card(), Margin = new Thickness(0, 0, 0, 8), Foreground = Label, Background = Paint("#0A000000", "#0FFFFFFF"), BorderBrush = Paint("#22000000", "#2EFFFFFF"), FocusVisualStyle = null,
                Content = new StackPanel { Children = { new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, FontSize = 14 }, new TextBlock { Text = text, Foreground = Label2, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0), LineHeight = 18 } } } };
            AutomationProperties.SetName(r, title); AutomationProperties.SetHelpText(r, text);
            r.Checked += (_, _) => { kind = k; Show(); };
            cards[k] = r;
            return r;
        }
        var choose = Push("Escolher…", false, () => { if (Picker.Folder(this, folders[kind]) is { } f) { try { folders[kind] = Setup.Choose(f, kind); Show(); } catch (Exception ex) { path.Text = ex.Message; } } });
        choose.Height = 30; choose.Width = 104; choose.Margin = new Thickness(0);
        AutomationProperties.SetName(choose, "Escolher a pasta");
        DockPanel.SetDock(choose, Dock.Right);
        Page(updating ? "Atualizar o Marevo" : "Instalar o Marevo", updating ? "Seus favoritos, senhas e ajustes serão mantidos." : "Um navegador leve, com bloqueador de anúncios. Não precisa de conta.",
            Option(Kind.All, "Para todos, com leitura completa", "O monitor mostra também a temperatura do processador, da placa-mãe e as ventoinhas. Pede administrador."),
            Option(Kind.User, "Só para mim", "Não pede administrador. O monitor mostra o que o Windows informa."),
            Option(Kind.Portable, "Portátil", "Um único arquivo na pasta que você escolher. Não aparece no menu Iniciar nem como navegador padrão."),
            new DockPanel { Margin = new Thickness(2, 6, 0, 12), Children = { choose, path } }, shortcuts, Buttons(Push("Cancelar", false, Close), go));
        Show();
    }

    async void InstallAsync()
    {
        string folder;
        var all = kind == Kind.All;
        var other = kind == Kind.Portable ? null : Setup.Installed(!all);
        try
        {
            folder = Setup.Choose(folders[kind], kind);
            if (other != null && other.Equals(folder, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Essa pasta é a da instalação atual. Para mudar o tipo, escolha outra pasta.");
        }
        catch (Exception ex) { Page("Escolha outra pasta", ex.Message, Buttons(Push("Voltar", true, AskInstall))); return; }
        if (kind == Kind.Portable)
        {
            string made = null;
            await Work("Criando o portátil…", p => made = Setup.MakePortable(folder, p), () =>
                Page("O portátil está pronto", "Na primeira abertura ele cria ao lado uma pasta com seus favoritos e ajustes. Em outro computador, senhas e logins salvos precisam ser informados de novo, porque o Windows os protege por computador.",
                    Buttons(Push("Mostrar na Pasta", false, () => { Process.Start("explorer.exe", $"/select,\"{made}\""); Close(); }), Push("Abrir Agora", true, () => { Start(made); Close(); }))), AskInstall);
            return;
        }
        foreach (var f in new[] { folder, other }) if (f != null && !await CloseBrowser(f, InstallAsync, AskInstall)) return;
        await Work("Instalando…", p =>
        {
            if (all && !Setup.Admin) Setup.Elevated(Setup.Self, $"--silent --all --folder \"{folder}\"" + (desktopLink ? "" : " --no-desktop") + (startLink ? "" : " --no-start"));
            else Setup.Install(kind, folder, desktopLink, p, startLink);
            if (other != null) Program.Remove(other); // troca de tipo: sai a instalação anterior, ficam os dados
        }, () =>
        {
            var exe = IOPath.Combine(folder, "Marevo.exe");
            if (Setup.HasEngine())
                Page("O Marevo está pronto", pinTaskbar ? "Ao abrir, o Windows pergunta se o Marevo pode ser fixado na barra de tarefas." : startLink ? "Você também o encontra no menu Iniciar." : "Abra pelo botão abaixo quando quiser começar.",
                    Buttons(Push("Concluir", false, Close), Push(pinTaskbar ? "Abrir e Fixar" : "Abrir o Marevo", true, () => { Start(exe, pinTaskbar ? "--pin" : ""); Close(); })));
            else
                Page("Falta um componente", "Para exibir páginas, o Marevo usa o WebView2 da Microsoft, que não está neste computador. Baixe o “Instalador do Evergreen” no site da Microsoft.",
                    Buttons(Push("Concluir", false, Close), Push("Abrir o Site da Microsoft", true, () => { Start("https://developer.microsoft.com/microsoft-edge/webview2/"); Close(); })));
        }, AskInstall, all && !Setup.Admin);
    }

    void AskRemove()
    {
        var data = Check("Apagar também favoritos, senhas e histórico", false);
        Page("Desinstalar o Marevo?", "O programa e os atalhos serão removidos. Sem marcar a opção abaixo, seus dados ficam guardados para uma próxima instalação. Marcada, ela não pode ser desfeita.",
            data, Buttons(Push("Cancelar", false, Close), Push("Desinstalar", true, () => RemoveAsync(data.IsChecked == true))));
    }

    async void RemoveAsync(bool data)
    {
        if (!await CloseBrowser(removing, () => RemoveAsync(data), AskRemove)) return;
        await Work("Desinstalando…", _ => { Program.Remove(removing); if (data) Setup.RemoveData(); }, () =>
            Page("O Marevo foi desinstalado", data ? "Seus dados também foram apagados." : "Seus favoritos, senhas e ajustes continuam guardados.", Buttons(Push("Concluir", true, Close))), AskRemove);
    }

    /// <summary>Com o navegador aberto, pede licença antes de fechá-lo.</summary>
    async Task<bool> CloseBrowser(string folder, Action again, Action back)
    {
        if (Setup.Running(folder).Count == 0) return true;
        Page("O Marevo está aberto", "Ele precisa ser fechado para continuar.", Buttons(Push("Voltar", false, back), Push("Fechar e Continuar", true, async () =>
        {
            body.IsEnabled = false;
            var ok = await Task.Run(() => Setup.Close(folder));
            body.IsEnabled = true;
            if (ok) again(); // senão a página continua aqui, para tentar de novo
        })));
        await Task.CompletedTask;
        return false;
    }

    async Task Work(string title, Action<Action<double>> job, Action done, Action again, bool elevated = false)
    {
        var bar = new Border { Background = Fill, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
        var track = new Border { Background = Paint("#1A000000", "#33FFFFFF"), CornerRadius = new CornerRadius(3), Height = 6, Margin = new Thickness(0, 4, 0, 24), Child = bar };
        Page(title, elevated ? "Confirme a permissão que o Windows vai pedir. Depois, leva alguns segundos." : "Isso leva alguns segundos.", track);
        if (elevated)
        {
            // O trabalho acontece no processo com permissão: aqui só se mostra que está em andamento.
            var slide = new TranslateTransform();
            bar.Width = 110; bar.RenderTransform = slide; track.ClipToBounds = true;
            if (SystemParameters.ClientAreaAnimation) slide.BeginAnimation(TranslateTransform.XProperty, new System.Windows.Media.Animation.DoubleAnimation(-110, 430, TimeSpan.FromSeconds(1.4)) { RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever });
        }
        busy = true;
        try
        {
            var last = 0.0;
            await Task.Run(() => job(p => { if (p - last < .01 && p < 1) return; last = p; Dispatcher.BeginInvoke(new Action(() => bar.Width = track.ActualWidth * p)); }));
            busy = false;
            done();
        }
        catch (Exception ex)
        {
            busy = false;
            Page("Não foi possível concluir", ex.Message, Buttons(Push("Fechar", false, Close), Push("Tentar de Novo", true, again)));
        }
    }

    /// <summary>O navegador nunca é aberto como administrador, mesmo que o instalador esteja assim.</summary>
    static void Start(string what, string arguments = "") { try { if (Setup.Admin) Process.Start("explorer.exe", "\"" + what + "\""); else Process.Start(new ProcessStartInfo(what, arguments) { UseShellExecute = true }); } catch { } }

    static Grid Buttons(params Button[] buttons)
    {
        var g = new Grid { Margin = new Thickness(-5, 20, -5, 0) };
        for (var i = 0; i < buttons.Length; i++) { g.ColumnDefinitions.Add(new ColumnDefinition()); Grid.SetColumn(buttons[i], i); g.Children.Add(buttons[i]); }
        return g;
    }

    Button Push(string text, bool main, Action click)
    {
        var b = new Button { Content = text, IsDefault = main, Height = 38, Margin = new Thickness(5, 0, 5, 0), FontWeight = FontWeights.SemiBold, Foreground = main ? Brushes.White : Label, Background = main ? Fill : Paint("#14000000", "#26FFFFFF"), Template = Capsule(), FocusVisualStyle = null };
        b.Click += (_, _) => click();
        return b;
    }

    CheckBox Check(string text, bool on) => new() { Content = text, IsChecked = on, Foreground = Label, HorizontalAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };

    const string Ns = "xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'";
    static ControlTemplate Capsule() => (ControlTemplate)XamlReader.Parse($@"<ControlTemplate {Ns} TargetType='Button'><Grid>
<Border x:Name='f' Margin='-3' CornerRadius='22' BorderThickness='2' BorderBrush='#3FC1B4' Visibility='Hidden'/>
<Border x:Name='b' CornerRadius='19' Background='{{TemplateBinding Background}}'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border></Grid>
<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Opacity' Value='.9'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='b' Property='Opacity' Value='.75'/></Trigger>
<Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='f' Property='Visibility' Value='Visible'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
    static ControlTemplate Card() => (ControlTemplate)XamlReader.Parse($@"<ControlTemplate {Ns} TargetType='RadioButton'><Border x:Name='b' CornerRadius='12' Padding='14,10' Background='{{TemplateBinding Background}}' BorderThickness='1.5' BorderBrush='{{TemplateBinding BorderBrush}}'>
<DockPanel><Grid Width='18' Height='18' Margin='0,1,12,0' VerticalAlignment='Top'><Ellipse x:Name='o' Stroke='#7F8F97' StrokeThickness='1.5'/><Ellipse x:Name='i' Margin='4.5' Fill='#00868B' Visibility='Hidden'/></Grid><ContentPresenter/></DockPanel></Border>
<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#7F8F97'/></Trigger>
<Trigger Property='IsChecked' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#00868B'/><Setter TargetName='o' Property='Stroke' Value='#00868B'/><Setter TargetName='i' Property='Visibility' Value='Visible'/></Trigger>
<Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#3FC1B4'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
    static ControlTemplate Dot() => (ControlTemplate)XamlReader.Parse($@"<ControlTemplate {Ns} TargetType='Button'><Border x:Name='b' Background='Transparent' CornerRadius='8'><Path x:Name='x' Width='16' Height='16' Data='M3,3 L8,7 L13,3 L9,8 L13,13 L8,9 L3,13 L7,8 Z' Fill='#7F8F97' HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>
<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='#FF7F6E'/><Setter TargetName='x' Property='Fill' Value='#102028'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='Background' Value='#FF7F6E'/><Setter TargetName='x' Property='Fill' Value='#102028'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
}

/// <summary>Seletor de pastas atual do Windows, que o .NET Framework não oferece pronto.</summary>
static class Picker
{
    public static string Folder(Window owner, string start)
    {
        var d = (IFileDialog)new FileOpenDialog();
        d.GetOptions(out var o);
        d.SetOptions(o | 0x20 | 0x40); // só pastas do sistema de arquivos
        d.SetTitle("Escolha a pasta");
        while (start != null && !Directory.Exists(start)) start = IOPath.GetDirectoryName(start);
        var id = typeof(IShellItem).GUID;
        if (start != null && SHCreateItemFromParsingName(start, IntPtr.Zero, ref id, out var at) == 0) d.SetFolder(at);
        if (d.Show(new System.Windows.Interop.WindowInteropHelper(owner).Handle) != 0) return null;
        d.GetResult(out var item);
        item.GetDisplayName(0x80058000, out var path);
        return path;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string path, IntPtr ctx, ref Guid id, out IShellItem item);
    [ComImport, Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")] class FileOpenDialog { }
    [ComImport, Guid("42F85136-DB7E-439C-85F1-E4075D135FC8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFileDialog
    {
        [PreserveSig] int Show(IntPtr owner);
        void SetFileTypes(uint n, IntPtr types); void SetFileTypeIndex(uint i); void GetFileTypeIndex(out uint i); void Advise(IntPtr e, out uint cookie); void Unadvise(uint cookie);
        void SetOptions(uint o); void GetOptions(out uint o); void SetDefaultFolder(IShellItem i); void SetFolder(IShellItem i); void GetFolder(out IShellItem i); void GetCurrentSelection(out IShellItem i);
        void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string n); void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string n); void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string t);
        void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string t); void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string t); void GetResult(out IShellItem i);
    }
    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem { void BindToHandler(IntPtr a, ref Guid b, ref Guid c, out IntPtr d); void GetParent(out IShellItem i); void GetDisplayName(uint kind, [MarshalAs(UnmanagedType.LPWStr)] out string name); }
}
