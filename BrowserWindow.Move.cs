using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using Marevo.UI;

namespace Marevo;

/// <summary>Abas que saem para uma janela nova ou passam para outra janela, sem recarregar a página.</summary>
public partial class BrowserWindow
{
    Window ghost_;
    BrowserWindow dropTarget;
    int dropIndex;
    bool tornOff, dropped, emptied;
    readonly Rectangle dropMark = new() { Width = 3, RadiusX = 1.5, RadiusY = 1.5, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed, IsHitTestVisible = false };

    IEnumerable<BrowserWindow> Siblings => Application.Current.Windows.OfType<BrowserWindow>()
        .Where(w => w != this && w.IsVisible && w.ProfileName == ProfileName && w.IsPrivate == IsPrivate);

    /// <summary>Com mais de uma janela, até uma aba sozinha aparece, para poder ser arrastada.</summary>
    bool ShowTabs => tabs.Count > 1 || Siblings.Any();

    void BuildMove()
    {
        dropMark.SetResourceReference(Shape.FillProperty, "Accent");
        chromeHost.Children.Add(dropMark);
        Loaded += (_, _) => RefreshSiblings();
        Closed += (_, _) => RefreshSiblings();
        SourceInitialized += (_, _) => HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(OnTitleMenu);
        // No layout compacto a aba ativa é o próprio campo de endereço: arrastar move a aba, clicar edita.
        MakeDraggable(addressPill, () => current != null && tabElements.GetValueOrDefault(current) == addressPill && !address.IsKeyboardFocused ? current : null, 8, () => address.Focus());
    }

    void RefreshSiblings() => Dispatcher.BeginInvoke(() =>
    {
        foreach (var w in Application.Current.Windows.OfType<BrowserWindow>()) if (w.current != null) w.RenderTabs();
    }, DispatcherPriority.Background);

    void MakeDraggable(FrameworkElement e, Func<BrowserTab> tabOf, double threshold, Action click = null)
    {
        Point? down = null;
        BrowserTab tab = null;
        Point At(MouseEventArgs m) => m.GetPosition((IInputElement)e.Parent);
        e.PreviewMouseLeftButtonDown += (_, m) =>
        {
            down = null;
            // Botões dentro da aba não iniciam arrasto.
            for (var v = m.OriginalSource as DependencyObject; v != null && v != e; v = v is Visual ? VisualTreeHelper.GetParent(v) : LogicalTreeHelper.GetParent(v)) if (v is Button) return;
            tab = tabOf();
            if (tab == null) return;
            down = At(m);
            // Segura o mouse desde o clique: num puxão rápido ele sai da aba antes do primeiro movimento.
            e.CaptureMouse();
            if (click != null) m.Handled = true; // o clique só vale ao soltar
        };
        e.PreviewMouseMove += (_, m) =>
        {
            if (dragged != null && dragged == tab) { MoveTabDrag(At(m).X); TearOff(m); m.Handled = true; return; }
            if (down is not { } start || m.LeftButton != MouseButtonState.Pressed) { down = null; return; }
            if ((At(m) - start).Length <= threshold) return;
            down = null;
            if (tabElements.GetValueOrDefault(tab) != e) return;
            BeginTabDrag(tab, e, start.X);
            m.Handled = true;
        };
        e.PreviewMouseLeftButtonUp += (_, m) =>
        {
            var pressed = down != null;
            down = null;
            if (dragged == null)
            {
                if (e.IsMouseCaptured) e.ReleaseMouseCapture();
                if (pressed) click?.Invoke();
                return;
            }
            dropped = true;
            m.Handled = true;
            e.ReleaseMouseCapture();
        };
        e.LostMouseCapture += (_, m) => { if (dragged != null && dragged == tab && m.OriginalSource == e) EndTabDrag(); };
    }

    /// <summary>Longe da barra, a aba se solta: vira um cartão que segue o mouse.</summary>
    void TearOff(MouseEventArgs m)
    {
        if ((GetAsyncKeyState(0x1B) & 0x8000) != 0) { Mouse.Capture(null); return; } // Esc desiste
        var p = m.GetPosition(chromeHost);
        const double slack = 18;
        tornOff = p.Y < -slack || p.Y > chromeHost.ActualHeight + slack || p.X < -slack || p.X > chromeHost.ActualWidth + slack;
        if (tabElements.TryGetValue(dragged, out var element)) element.Opacity = tornOff ? 0 : 1;
        GetCursorPos(out var cursor);
        var target = tornOff ? WindowAt(cursor) : null;
        if (dropTarget != null && dropTarget != target) dropTarget.dropMark.Visibility = Visibility.Collapsed;
        dropTarget = target;
        if (target != null) dropIndex = target.ShowDropMark(new Point(cursor.X, cursor.Y), dragged.Pinned);
        if (!tornOff || target != null) { ghost_?.Hide(); return; }
        ghost_ ??= Ghost(dragged);
        var at = ToUnits(cursor);
        ghost_.Left = at.X - 8;
        ghost_.Top = at.Y + 6;
        if (!ghost_.IsVisible) ghost_.Show();
    }

    BrowserWindow WindowAt(NativePoint cursor)
    {
        var hwnd = GetAncestor(WindowFromPoint(cursor), 2);
        foreach (var w in Siblings)
        {
            if (new WindowInteropHelper(w).Handle != hwnd || w.pageFull) continue;
            var p = w.chromeHost.PointFromScreen(new Point(cursor.X, cursor.Y));
            if (p.X >= 0 && p.Y >= 0 && p.X <= w.chromeHost.ActualWidth && p.Y <= w.chromeHost.ActualHeight + 12) return w;
        }
        return null;
    }

    /// <summary>Marca onde a aba vai entrar e devolve a posição.</summary>
    int ShowDropMark(Point screen, bool pinned)
    {
        var p = chromeHost.PointFromScreen(screen);
        var boxes = tabs.Where(t => tabElements.TryGetValue(t, out var e) && e.IsVisible && chromeHost.IsAncestorOf(e))
            .Select(t => tabElements[t].TransformToAncestor(chromeHost).TransformBounds(new Rect(tabElements[t].RenderSize))).ToList();
        if (boxes.Count != tabs.Count) return tabs.Count;
        var pins = tabs.Count(t => t.Pinned);
        var index = boxes.Count(b => b.X + b.Width / 2 < p.X);
        index = pinned ? Math.Min(index, pins) : Math.Max(index, pins);
        var box = boxes[Math.Min(index, boxes.Count - 1)];
        dropMark.Height = box.Height;
        dropMark.Margin = new Thickness(Math.Max(1, (index < boxes.Count ? box.X : box.Right) - 1.5), box.Y, 0, 0);
        dropMark.Visibility = Visibility.Visible;
        return index;
    }

    /// <summary>Conclui o arrasto fora da barra. Falso: a aba volta para o lugar de sempre.</summary>
    bool FinishTearOff(BrowserTab tab)
    {
        var (torn, drop, target) = (tornOff, dropped, dropTarget);
        (tornOff, dropped, dropTarget) = (false, false, null);
        ghost_?.Close();
        ghost_ = null;
        if (target != null) target.dropMark.Visibility = Visibility.Collapsed;
        if (tabElements.TryGetValue(tab, out var element)) element.Opacity = tab.Sleeping ? .6 : 1;
        if (!torn || !drop || !tabs.Contains(tab)) return false;
        GetCursorPos(out var cursor);
        var at = ToUnits(cursor);
        if (target != null) { MoveTab(tab, target, dropIndex); return true; }
        if (tabs.Count == 1 && group == null)
        {
            // Única aba: a própria janela vai para onde ela foi solta.
            if (WindowState == WindowState.Normal) (Left, Top) = (at.X - 120, at.Y - 20);
            return false;
        }
        DetachTab(tab, new Point(at.X - 120, at.Y - 20));
        return true;
    }

    void DetachTab(BrowserTab tab, Point at)
    {
        var size = WindowState == WindowState.Normal ? new Size(ActualWidth, ActualHeight) : RestoreBounds.Size;
        var next = new BrowserWindow(ProfileName, IsPrivate) { WindowStartupLocation = WindowStartupLocation.Manual, Left = at.X, Top = at.Y, Width = size.Width, Height = size.Height };
        next.Show();
        MoveTab(tab, next, 0);
    }

    /// <summary>Passa a aba viva para outra janela: rolagem, formulários e vídeo continuam.</summary>
    void MoveTab(BrowserTab tab, BrowserWindow target, int index)
    {
        var i = tabs.IndexOf(tab);
        if (i < 0 || target == this) return;
        tabs.RemoveAt(i);
        tab.MoveTo(target);
        var pins = target.tabs.Count(t => t.Pinned);
        target.tabs.Insert(tab.Pinned ? Math.Clamp(index, 0, pins) : Math.Clamp(index, pins, target.tabs.Count), tab);
        if (current == tab) current = null;
        if (tabs.Count > 0) { if (current == null) Select(tabs[Math.Min(i, tabs.Count - 1)]); else RenderTabs(); }
        else if (group != null) NewTab();
        else { emptied = true; Close(); }
        if (target.WindowState == WindowState.Minimized) target.WindowState = WindowState.Normal;
        target.Activate();
        target.Select(tab);
    }

    void MergeWindows()
    {
        foreach (var w in Siblings.ToList())
            foreach (var t in w.tabs.ToList()) w.MoveTab(t, this, tabs.Count);
    }

    static Window Ghost(BrowserTab tab)
    {
        var title = Ui.Text(tab.Shielded ? "Aba privada" : tab.Title, 12, "Label", FontWeights.SemiBold);
        title.Margin = new Thickness(12, 8, 12, 8);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        var picture = new Border { Height = 130, CornerRadius = new CornerRadius(0, 0, 14, 14) };
        if (tab.Thumbnail != null && !tab.Shielded) picture.Background = new ImageBrush(tab.Thumbnail) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Top };
        else picture.SetResourceReference(Border.BackgroundProperty, "Surface");
        var card = Ui.Box(new StackPanel { Children = { title, picture } }, "Menu", 14);
        card.Margin = new Thickness(18);
        card.Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Direction = 270, Opacity = .3 };
        return new Window
        {
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ShowActivated = false, ShowInTaskbar = false,
            Topmost = true, IsHitTestVisible = false, Focusable = false, Width = 246, SizeToContent = SizeToContent.Height, Content = card,
            WindowStartupLocation = WindowStartupLocation.Manual, Title = "Aba", FontFamily = (FontFamily)Application.Current.FindResource("UiFont"),
        };
    }

    Point ToUnits(NativePoint p) => PresentationSource.FromVisual(this)?.CompositionTarget is { } t ? t.TransformFromDevice.Transform(new Point(p.X, p.Y)) : new Point(p.X, p.Y);

    /// <summary>Na área vazia da barra o Windows mostraria o menu de sistema: ali abre o da barra de ferramentas.</summary>
    IntPtr OnTitleMenu(IntPtr hwnd, int message, IntPtr w, IntPtr l, ref bool handled)
    {
        if (message is not (0xA4 or 0xA5) || w != 2) return IntPtr.Zero; // botão direito na barra de título
        handled = true;
        if (message == 0xA5) Dispatcher.BeginInvoke(() =>
        {
            GetCursorPos(out var cursor);
            Ui.MenuAt(root, root.PointFromScreen(new Point(cursor.X, cursor.Y)), ShieldTabItem(), Ui.Item("Personalizar Barra de Ferramentas…", CustomizeToolbar, icon: Ui.Sliders));
        });
        return IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)] struct NativePoint { public int X, Y; }
    [DllImport("user32.dll")] static extern bool GetCursorPos(out NativePoint p);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(NativePoint p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd, int flags);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
}
