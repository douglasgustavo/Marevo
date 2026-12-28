using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Marevo.UI;

/// <summary>Alerta no estilo da Apple: título curto, explicação e botões em cápsula.</summary>
public static class Alert
{
    /// <summary>Mostra o alerta. Devolve verdadeiro se a pessoa escolheu a ação.</summary>
    public static bool Show(Window owner, string title, string text, string action = "OK", string cancel = null, bool destructive = false)
    {
        var window = new Window
        {
            Title = title, WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
            ResizeMode = ResizeMode.NoResize, SizeToContent = SizeToContent.WidthAndHeight, ShowInTaskbar = false,
            FontFamily = (FontFamily)Application.Current.FindResource("UiFont"), UseLayoutRounding = true,
        };
        if (owner?.IsVisible == true) { window.Owner = owner; window.WindowStartupLocation = WindowStartupLocation.CenterOwner; }
        else window.WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var heading = Ui.Text(title, 15, "Label", FontWeights.Bold);
        heading.TextWrapping = TextWrapping.Wrap;
        var body = Ui.Text(text, 13, "Label2");
        body.TextWrapping = TextWrapping.Wrap;
        body.Margin = new Thickness(0, 6, 0, 18);

        var result = false;
        var buttons = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
        if (cancel != null)
        {
            var no = Ui.Push(cancel, window.Close);
            no.IsCancel = true;
            no.IsDefault = destructive; // uma ação sem volta nunca é a resposta do Enter
            no.Margin = new Thickness(0, 0, 4, 0);
            buttons.Children.Add(no);
        }
        var yes = destructive ? Ui.Push(action, Accept) : Ui.Prominent(action, Accept);
        if (destructive) yes.SetResourceReference(Control.ForegroundProperty, "Danger");
        yes.IsDefault = !destructive;
        yes.IsCancel = cancel == null;
        yes.Margin = new Thickness(cancel == null ? 0 : 4, 0, 0, 0);
        buttons.Children.Add(yes);
        foreach (Button b in buttons.Children) { b.Height = 34; Ui.SetRadius(b, new CornerRadius(17)); }

        var panel = new StackPanel { Width = 300, Children = { heading, body, buttons } };
        var glass = Glass.Capture(window.Owner);
        var (root, backdrop) = Ui.Floating(panel, 26, new Thickness(20, 18, 20, 16));
        window.Content = root;
        window.Loaded += (_, _) => { glass?.Fill(backdrop, 26); Ui.Grow(root, new Point(.5, .5), 1.06); };
        window.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) window.DragMove(); };
        window.LocationChanged += (_, _) => { if (window.IsLoaded) glass?.Fill(backdrop, 26); };
        window.ShowDialog();
        return result;

        void Accept() { result = true; window.Close(); }
    }
}
