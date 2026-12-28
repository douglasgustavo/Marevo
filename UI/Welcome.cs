using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Marevo.Core;

namespace Marevo.UI;

/// <summary>Apresentação da primeira instalação: poucas escolhas, todas mudáveis depois em Ajustes.</summary>
public static class Welcome
{
    static Settings S => Data.Settings;

    public static void Show(Window owner)
    {
        var window = new Window
        {
            Title = "Boas-vindas ao Marevo", WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
            ResizeMode = ResizeMode.NoResize, SizeToContent = SizeToContent.WidthAndHeight, UseLayoutRounding = true,
            FontFamily = (FontFamily)Application.Current.FindResource("UiFont"), ShowInTaskbar = owner == null,
        };
        if (owner?.IsVisible == true) { window.Owner = owner; window.WindowStartupLocation = WindowStartupLocation.CenterOwner; }
        else window.WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var page = new StackPanel();
        var dots = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var step = 0;
        Button back = null, next = null, skip = null;
        back = Ui.Push("Voltar", () => Go(-1));
        next = Ui.Prominent("Continuar", () => Go(1));
        next.IsDefault = true;
        skip = Ui.Push("Pular", window.Close);
        skip.IsCancel = true;

        var footer = new Grid { Margin = new Thickness(0, 18, 0, 0) };
        var left = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, Children = { skip } };
        var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { back, next } };
        back.Margin = new Thickness(0, 0, 8, 0);
        footer.Children.Add(left);
        footer.Children.Add(dots);
        footer.Children.Add(right);

        var panel = new DockPanel { Width = 500, Height = 470 };
        DockPanel.SetDock(footer, Dock.Bottom);
        panel.Children.Add(footer);
        panel.Children.Add(page);
        var (root, _) = Ui.Floating(panel, 28, new Thickness(30, 28, 30, 22));
        window.Content = root;
        window.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) window.DragMove(); };
        window.Loaded += (_, _) => Ui.Grow(root, new Point(.5, .5), 1.04);
        window.Closed += (_, _) => { S.ShowWelcome = false; Data.Save(); };
        Fill();
        window.ShowDialog();

        void Go(int by)
        {
            if (step + by > 3) { window.Close(); return; }
            step = Math.Max(0, step + by);
            Fill();
        }

        void Fill()
        {
            page.Children.Clear();
            var (title, lead) = step switch
            {
                0 => ("Boas-vindas ao Marevo", "Navegue leve, com menos anúncios e mais privacidade."),
                1 => ("Do seu jeito", "Tudo aqui pode ser mudado depois em Ajustes."),
                2 => ("Sua privacidade", owner == null ? "Escolha o quanto quer se proteger." : "DNS e cookies valem depois de fechar e abrir o Marevo."),
                _ => ("Tudo pronto", "Traga seus favoritos e conheça quatro atalhos."),
            };
            var head = Ui.Text(title, 24, "Label", FontWeights.Bold);
            var sub = Ui.Text(lead, 13, "Label2");
            sub.TextWrapping = TextWrapping.Wrap;
            sub.Margin = new Thickness(0, 6, 0, 20);
            page.Children.Add(head);
            page.Children.Add(sub);

            if (step == 0)
            {
                Point_(Ui.Shield, "Anúncios e rastreadores bloqueados", "Inclusive os anúncios do YouTube.");
                Point_(Ui.Gauge, "Monitor de Atividade", "Processador, placa de vídeo, temperaturas e consumo, dentro do navegador.");
                Point_(Ui.Lock, "Sem conta", "Favoritos, histórico e senhas ficam neste computador.");
            }
            else if (step == 1)
            {
                Label("Aparência");
                Pick(S.Appearance, v => { S.Appearance = v; Theme.Apply(); }, ("auto", "Automática"), ("light", "Clara"), ("dark", "Escura"));
                Label("Cor de destaque");
                Pick(S.Accent, v => { S.Accent = v; Theme.Apply(); }, ("#00868B", "Turquesa"), ("#1F6FB2", "Azul"), ("#6667AB", "Peri"), ("#5E8F2E", "Verde"), ("#D9503F", "Coral"));
                Label("Buscador");
                Pick(S.SearchEngine, v => S.SearchEngine = v, Engine.SearchEngines.Keys.Select(k => (k, k)).ToArray());
            }
            else if (step == 2)
            {
                Switch("Bloquear anúncios e rastreadores", S.BlockAds, v => S.BlockAds = v);
                Switch("Enviar o sinal “não me rastreie”", S.DoNotTrack, v => S.DoNotTrack = v);
                Switch("Abrir sites somente com HTTPS", S.HttpsOnly, v => S.HttpsOnly = v);
                Switch("Bloquear cookies de terceiros", S.BlockThirdPartyCookies, v => S.BlockThirdPartyCookies = v);
                Label("DNS criptografado");
                Pick(S.Dns, v => S.Dns = v, Privacy.Resolvers.Select(r => (r.Key, r.Key.Length == 0 ? "Do sistema" : r.Name.Split(' ')[0])).ToArray());
            }
            else
            {
                var import = Ui.Push("Importar favoritos de um arquivo HTML…", () => SettingsView.ImportBookmarks(window, Data.Profile(S.CurrentProfile).Favorites));
                import.HorizontalAlignment = HorizontalAlignment.Left;
                import.Margin = new Thickness(0, 0, 0, 18);
                page.Children.Add(import);
                Point_(Ui.Shield, "Modo Privacidade numa aba", "Botão direito na aba: ela some de prints e gravações.");
                Point_(Ui.Lock, "Janela privada · Ctrl+Shift+N", "Não guarda histórico nem cookies.");
                Point_(Ui.Clock, "Histórico · Ctrl+H", "Tudo o que você visitou, guardado só aqui.");
                Point_(Ui.Gauge, "Monitor de Atividade · Shift+Esc", "O que está pesando no computador.");
            }

            back.Visibility = step == 0 ? Visibility.Hidden : Visibility.Visible;
            skip.Visibility = step == 3 ? Visibility.Hidden : Visibility.Visible;
            next.Content = step == 3 ? "Começar a Navegar" : "Continuar";
            dots.Children.Clear();
            for (var i = 0; i < 4; i++)
            {
                var dot = new Ellipse { Width = 7, Height = 7, Margin = new Thickness(4, 0, 4, 0), Opacity = i == step ? 1 : .35 };
                dot.SetResourceReference(Shape.FillProperty, i == step ? "Accent" : "Label2");
                dots.Children.Add(dot);
            }
        }

        void Point_(string glyph, string title, string text)
        {
            var icon = Ui.Icon(glyph, 20, "Accent");
            icon.VerticalAlignment = VerticalAlignment.Top;
            icon.Margin = new Thickness(0, 3, 14, 0);
            var about = Ui.Text(text, 12, "Label2");
            about.TextWrapping = TextWrapping.Wrap;
            var words = new StackPanel { Children = { Ui.Text(title, 13, "Label", FontWeights.SemiBold), about } };
            var line = new DockPanel { Margin = new Thickness(0, 0, 0, 16) };
            DockPanel.SetDock(icon, Dock.Left);
            line.Children.Add(icon);
            line.Children.Add(words);
            page.Children.Add(line);
        }

        void Label(string text)
        {
            var t = Ui.Text(text, 12, "Label2", FontWeights.SemiBold);
            t.Margin = new Thickness(0, 6, 0, 8);
            page.Children.Add(t);
        }

        void Pick(string value, Action<string> set, params (string Value, string Name)[] options)
        {
            var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            foreach (var (v, name) in options)
            {
                void Choose() { set(v); Data.Save(); Fill(); }
                var b = v == value ? Ui.Prominent(name, Choose) : Ui.Push(name, Choose);
                b.Margin = new Thickness(0, 0, 6, 6);
                row.Children.Add(b);
            }
            page.Children.Add(row);
        }

        void Switch(string label, bool value, Action<bool> set)
        {
            var sw = new CheckBox { Style = (Style)Application.Current.FindResource("Switch"), IsChecked = value };
            System.Windows.Automation.AutomationProperties.SetName(sw, label);
            sw.Click += (_, _) => { set(sw.IsChecked == true); Data.Save(); };
            var line = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            DockPanel.SetDock(sw, Dock.Right);
            line.Children.Add(sw);
            var t = Ui.Text(label);
            t.VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(t);
            page.Children.Add(line);
        }
    }
}
