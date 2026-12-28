using System.Windows.Controls;
using Marevo.UI;

namespace Marevo;

/// <summary>Barra de cima. A página começa logo abaixo dela.</summary>
public partial class BrowserWindow
{
    readonly Grid chromeHost = new() { ClipToBounds = true };

    void BuildBar()
    {
        chromeHost.Children.Add(chrome);
        Theme.Changed += Repaint;
        Closed += (_, _) => Theme.Changed -= Repaint;
    }

    void Repaint()
    {
        if (current != null) { current.Paint(current.Url); Backing(); }
    }
}
