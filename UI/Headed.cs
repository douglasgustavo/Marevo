using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Marevo.UI;

/// <summary>Tela do navegador que põe as próprias abas de texto no lugar dos favoritos, como o medidor.</summary>
public interface IHeaded { FrameworkElement Head { get; } }

static class Headed
{
    /// <summary>Fileira de abas centrada, com um botão opcional à direita. Devolve o que marca a escolhida.</summary>
    public static (FrameworkElement Head, Action<int> Mark) Bar(string[] names, Action<int> pick, Button side = null)
    {
        var buttons = new List<Button>();
        var tabs = new StackPanel { Orientation = Orientation.Horizontal };
        for (var i = 0; i < names.Length; i++)
        {
            var n = i;
            var b = Hue.Flat(new TextBlock { Text = names[i], FontSize = 12, Foreground = Hue.Text, Margin = new Thickness(7, 0, 7, 0) }, names[i], () => pick(n));
            buttons.Add(b);
            tabs.Children.Add(b);
        }
        var rail = new ScrollViewer { Content = tabs, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        rail.PreviewMouseWheel += (_, e) => { rail.ScrollToHorizontalOffset(rail.HorizontalOffset - e.Delta); e.Handled = true; };
        var head = new Grid { Children = { Ui.Hit(rail) } };
        if (side != null)
        {
            side.HorizontalAlignment = HorizontalAlignment.Right;
            head.Children.Add(Ui.Hit(side));
            head.SizeChanged += (_, e) => side.Visibility = e.NewSize.Width < 900 ? Visibility.Collapsed : Visibility.Visible;
        }
        return (head, i =>
        {
            for (var k = 0; k < buttons.Count; k++) buttons[k].Tag = k == i ? "on" : null;
            if (i >= 0 && i < buttons.Count) buttons[i].BringIntoView();
        });
    }

    /// <summary>Título solto, como o "Favoritos" da página inicial: sem caixa, borda ou fundo.</summary>
    public static (FrameworkElement Row, TextBlock Note) Title(string text)
    {
        var note = new TextBlock { FontSize = 12, Foreground = Hue.Soft, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 3) };
        var row = new DockPanel { Margin = new Thickness(0, 22, 0, 8) };
        DockPanel.SetDock(note, Dock.Right);
        row.Children.Add(note);
        row.Children.Add(new TextBlock { Text = Marevo.Core.Loc.T(text).ToUpper(), FontSize = 16, FontWeight = FontWeights.Bold, Foreground = Hue.Text });
        return (row, note);
    }

    /// <summary>Cantos quase retos nos botões, como nas caixas do medidor.</summary>
    public static void Square(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is Button b) Ui.SetRadius(b, new CornerRadius(6));
            Square(child);
        }
    }
}
