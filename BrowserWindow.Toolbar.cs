using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using Marevo.Core;
using Marevo.UI;

namespace Marevo;

/// <summary>Barra de ferramentas personalizável, como no Safari. O botão "Mais" é fixo.</summary>
public partial class BrowserWindow
{
    public static readonly Dictionary<string, (string Name, string Icon)> ToolbarItems = new()
    {
        ["sidebar"] = ("Barra Lateral", Ui.Sidebar),
        ["navigation"] = ("Voltar e Avançar", Ui.Back),
        ["home"] = ("Página Inicial", Ui.Home),
        ["history"] = ("Histórico", Ui.Clock),
        ["favorites"] = ("Favoritos", Ui.Star),
        ["private"] = ("Janela Privada", Ui.Hand),
        ["downloads"] = ("Downloads", Ui.Download),
        ["extensions"] = ("Extensões", Ui.Puzzle),
        ["share"] = ("Compartilhar", Ui.Share),
        ["newtab"] = ("Nova Aba", Ui.Plus),
        ["overview"] = ("Visão Geral das Abas", Ui.Grid),
        ["monitor"] = ("Monitor de Atividade", Ui.Activity),
        ["settings"] = ("Ajustes", Ui.Gear),
    };

    readonly Dictionary<string, FrameworkElement> toolbarButtons = new();
    CustomizeToolbarWindow customizer;

    FrameworkElement ToolbarElement(string id)
    {
        if (toolbarButtons.TryGetValue(id, out var existing)) return existing;
        FrameworkElement element = id switch
        {
            "sidebar" => sidebarButton,
            "navigation" => Group(backButton, forwardButton),
            "downloads" => downloadButton,
            "extensions" => extensionButton,
            "share" => shareButton,
            "home" => Ui.Tool(Ui.Home, "Página Inicial", () => Go(Data.Settings.HomePage)),
            "history" => Ui.Tool(Ui.Clock, "Histórico", () => ShowSidebar("history")),
            "favorites" => Ui.Tool(Ui.Star, "Favoritos", () => ShowSidebar("bookmarks")),
            "private" => Ui.Tool(Ui.Hand, "Nova janela privada", () => OpenWindow(true)),
            "newtab" => NewTabButton(),
            "overview" => Ui.Tool(Ui.Grid, "Visão geral das abas (Ctrl+\\)", ShowOverview),
            "monitor" => Ui.Tool(Ui.Activity, "Monitor de Atividade (Shift+Esc)", OpenMonitor),
            "settings" => Ui.Tool(Ui.Gear, "Ajustes (Ctrl+,)", () => OpenSettings()),
            _ => null,
        };
        if (element == null) return null;
        return toolbarButtons[id] = element;
    }

    void BuildToolbar()
    {
        foreach (var e in toolbarButtons.Values.Append(moreButton).Append(trafficLeft).Append(trafficRight))
            (e.Parent as Panel)?.Children.Remove(e);
        leading.Children.Clear();
        trailing.Children.Clear();
        corner.Children.Clear();

        var s = Data.Settings;
        var used = new HashSet<string>();
        // Botões vizinhos dividem uma cápsula de vidro, como nas barras do iOS e do macOS.
        void Add(Panel panel, IEnumerable<string> ids, params FrameworkElement[] last)
        {
            var run = new List<UIElement>();
            void Flush() { if (run.Count > 0) panel.Children.Add(Group(run.ToArray())); run.Clear(); }
            foreach (var id in ids)
            {
                if (!used.Add(id) || ToolbarElement(id) is not { } element) continue;
                if (element is Button) { run.Add(element); continue; }
                Flush();
                panel.Children.Add(element);
            }
            run.AddRange(last);
            Flush();
        }
        corner.Children.Add(trafficLeft);
        var first = s.ToolbarLeft.FirstOrDefault() == "sidebar" ? 1 : 0;
        Add(corner, s.ToolbarLeft.Take(first));
        Add(leading, s.ToolbarLeft.Skip(first));
        if (privateBadge != null) leading.Children.Add(privateBadge);
        if (Shield.On) trailing.Children.Add(ShieldBadge());
        Add(trailing, s.ToolbarRight, moreButton);
        trailing.Children.Add(trafficRight);
    }

    /// <summary>Selo que fica à vista enquanto a janela está fora das capturas de tela.</summary>
    Button ShieldBadge()
    {
        if (shieldBadge == null)
        {
            var icon = Ui.Icon(Ui.Shield, 14);
            var text = Ui.Text("Modo Privacidade", 12, "Label", FontWeights.SemiBold);
            text.Margin = new Thickness(5, 0, 0, 1);
            shieldBadge = Ui.Push("", () => Ui.Menu(shieldBadge,
                Ui.Item("Fora de prints e gravações de tela", () => { }, enabled: false),
                new Separator(),
                Ui.Item("Desativar", () => Shield.Set(false), icon: Ui.Close),
                Ui.Item("Ajustes de Privacidade…", () => OpenSettings(6), icon: Ui.Gear)));
            shieldBadge.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { icon, text } };
            shieldBadge.ToolTip = "Prints e gravações de tela não mostram o Marevo";
            shieldBadge.Margin = new Thickness(0, 0, 8, 0);
            shieldBadge.VerticalAlignment = VerticalAlignment.Center;
            System.Windows.Automation.AutomationProperties.SetName(shieldBadge, "Modo Privacidade ativado");
            // Em janela muito estreita fica só o escudo.
            void Fit() => text.Visibility = ActualWidth is > 0 and < 740 ? Visibility.Collapsed : Visibility.Visible;
            SizeChanged += (_, _) => Fit();
            Fit();
        }
        (shieldBadge.Parent as Panel)?.Children.Remove(shieldBadge);
        return shieldBadge;
    }

    Button NewTabButton()
    {
        var b = Ui.Tool(Ui.Plus, "Nova aba (Ctrl+T)", () => NewTab());
        AcceptDrop(b);
        // Como no Safari, o botão direito lista as abas fechadas recentemente.
        b.ContextMenuOpening += (_, e) =>
        {
            e.Handled = true;
            var items = closed.Distinct().Take(12).Select(u => (object)Ui.Item(u.Shielded ? "Aba privada" : Short(u.Url), () => Restore(u), icon: Ui.Undo)).ToArray();
            Ui.Menu(b, items.Length > 0 ? items : new object[] { Ui.Item("Nenhuma aba fechada", () => { }, enabled: false) });
        };
        return b;
    }

    /// <summary>Botão que ancora um painel: o próprio, se estiver na barra; senão, o "Mais".</summary>
    FrameworkElement Anchor(FrameworkElement button) =>
        button.Parent != null && button.Visibility == Visibility.Visible ? button : moreButton;

    void CustomizeToolbar()
    {
        if (customizer == null)
        {
            customizer = new CustomizeToolbarWindow(this);
            customizer.Closed += (_, _) => customizer = null;
            customizer.Show();
        }
        customizer.Activate();
    }
}

/// <summary>Folha de personalização: arraste os itens entre os lados ou clique para ver as opções.</summary>
public class CustomizeToolbarWindow : Window
{
    readonly StackPanel body = new() { Margin = new Thickness(20, 4, 20, 18) };
    static Settings S => Data.Settings;

    public CustomizeToolbarWindow(Window owner)
    {
        Owner = owner;
        Title = "Personalizar Barra de Ferramentas";
        Width = 660;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FontFamily = (FontFamily)FindResource("UiFont");
        SetResourceReference(BackgroundProperty, "Window");
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 30, GlassFrameThickness = new Thickness(-1), UseAeroCaptionButtons = false });
        SourceInitialized += (_, _) => Theme.Backdrop(this);
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        Content = body;
        Render();
    }

    void Render()
    {
        body.Children.Clear();
        var title = Ui.Text("Personalizar Barra de Ferramentas", 15, "Label", FontWeights.Bold);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        title.Margin = new Thickness(0, 4, 0, 8);
        body.Children.Add(title);
        var hint = Ui.Text("Arraste os itens ou clique neles. O endereço fica no centro e o botão Mais é fixo.", 12, "Label2");
        hint.TextWrapping = TextWrapping.Wrap;
        body.Children.Add(hint);

        Zone("À esquerda do endereço", S.ToolbarLeft);
        Zone("À direita do endereço", S.ToolbarRight);
        Zone("Disponíveis", null);

        var buttons = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
        var done = Ui.Prominent("Concluído", Close);
        DockPanel.SetDock(done, Dock.Right);
        buttons.Children.Add(done);
        var reset = Ui.Push("Restaurar Padrão", () =>
        {
            var defaults = new Settings();
            S.ToolbarLeft = defaults.ToolbarLeft;
            S.ToolbarRight = defaults.ToolbarRight;
            Commit();
        });
        reset.HorizontalAlignment = HorizontalAlignment.Left;
        buttons.Children.Add(reset);
        body.Children.Add(buttons);
    }

    void Zone(string name, List<string> list)
    {
        var label = Ui.Text(name, 12, "Label", FontWeights.SemiBold);
        label.Margin = new Thickness(2, 12, 0, 5);
        body.Children.Add(label);
        var items = list?.Where(BrowserWindow.ToolbarItems.ContainsKey)
            ?? BrowserWindow.ToolbarItems.Keys.Where(k => !S.ToolbarLeft.Contains(k) && !S.ToolbarRight.Contains(k));
        var wrap = new WrapPanel { MinHeight = 40 };
        foreach (var id in items.ToList()) wrap.Children.Add(Chip(id, list));
        var box = Ui.Box(wrap, "Control", 14, new Thickness(6));
        box.AllowDrop = true;
        box.Drop += (_, e) =>
        {
            if (e.Data.GetData(DataFormats.StringFormat) is string id && BrowserWindow.ToolbarItems.ContainsKey(id)) Move(id, list, null);
        };
        body.Children.Add(box);
    }

    Button Chip(string id, List<string> list)
    {
        var (name, icon) = BrowserWindow.ToolbarItems[id];
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        var glyph = Ui.Icon(icon, 14);
        glyph.Margin = new Thickness(0, 0, 6, 0);
        content.Children.Add(glyph);
        content.Children.Add(Ui.Text(name, 12));
        Button chip = null;
        chip = Ui.Push("", () => Menu(chip, id, list));
        chip.Content = content;
        chip.Margin = new Thickness(3);
        chip.Padding = new Thickness(10, 6, 10, 6);
        AutomationProperties.SetName(chip, "Item " + name);

        Point? down = null;
        chip.PreviewMouseLeftButtonDown += (_, e) => down = e.GetPosition(chip);
        chip.PreviewMouseMove += (_, e) =>
        {
            if (down is not { } start || e.LeftButton != MouseButtonState.Pressed) return;
            if ((e.GetPosition(chip) - start).Length < 8) return;
            down = null;
            DragDrop.DoDragDrop(chip, id, DragDropEffects.Move);
        };
        chip.AllowDrop = true;
        chip.Drop += (_, e) =>
        {
            if (e.Data.GetData(DataFormats.StringFormat) is not string moved || !BrowserWindow.ToolbarItems.ContainsKey(moved)) return;
            e.Handled = true;
            if (moved != id) Move(moved, list, id);
        };
        return chip;
    }

    void Menu(Button chip, string id, List<string> list)
    {
        if (list == null)
        {
            Ui.Menu(chip,
                Ui.Item("Adicionar à Esquerda", () => Move(id, S.ToolbarLeft, null)),
                Ui.Item("Adicionar à Direita", () => Move(id, S.ToolbarRight, null)));
            return;
        }
        var i = list.IndexOf(id);
        var other = list == S.ToolbarLeft ? S.ToolbarRight : S.ToolbarLeft;
        Ui.Menu(chip,
            Ui.Item("Mover para Antes", () => Move(id, list, list[i - 1]), enabled: i > 0),
            Ui.Item("Mover para Depois", () => { list.RemoveAt(i); list.Insert(i + 1, id); Commit(); }, enabled: i < list.Count - 1),
            Ui.Item("Mover para o Outro Lado", () => Move(id, other, null)),
            Ui.Item("Remover da Barra", () => Move(id, null, null)));
    }

    /// <summary>Coloca o item na lista (antes de outro, se indicado); lista nula remove da barra.</summary>
    void Move(string id, List<string> target, string before)
    {
        S.ToolbarLeft.Remove(id);
        S.ToolbarRight.Remove(id);
        if (target != null)
        {
            var at = before == null ? -1 : target.IndexOf(before);
            if (at < 0) target.Add(id); else target.Insert(at, id);
        }
        Commit();
    }

    void Commit()
    {
        Data.Save();
        Render();
    }
}
