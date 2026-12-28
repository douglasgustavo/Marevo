using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Marevo.UI;

namespace Marevo;

/// <summary>Movimento das abas: deslizam ao abrir, fechar e mudar de lugar, e seguem o ponteiro no arrasto.</summary>
public partial class BrowserWindow
{
    readonly Dictionary<BrowserTab, FrameworkElement> tabElements = new();
    List<BrowserTab> shownTabs = new();
    BrowserTab shownCurrent;
    DateTime settleUntil;

    BrowserTab dragged;
    double dragStart, dragShift;
    int dragTo;
    List<(BrowserTab Tab, FrameworkElement Element, double X, double Width)> slots;
    readonly Dictionary<FrameworkElement, double> shifts = new();

    /// <summary>Posição visual de cada aba antes de redesenhar, inclusive no meio de uma animação.</summary>
    Dictionary<BrowserTab, double> TabPositions()
    {
        var result = new Dictionary<BrowserTab, double>();
        if (!Theme.Motion) return result;
        var moved = !tabs.SequenceEqual(shownTabs) || (shownCurrent != current && Core.Data.Settings.TabLayout == "compact");
        if (!moved && DateTime.Now > settleUntil) return result;
        foreach (var (tab, e) in tabElements)
            if (e.IsVisible && chrome.IsAncestorOf(e)) result[tab] = e.TranslatePoint(new Point(), chrome).X;
        if (moved) settleUntil = DateTime.Now.AddMilliseconds(280);
        return result;
    }

    void SettleTabs(Dictionary<BrowserTab, double> before)
    {
        var known = shownTabs;
        shownTabs = tabs.ToList();
        shownCurrent = current;
        if (before.Count == 0) return;
        chrome.UpdateLayout();
        foreach (var (tab, e) in tabElements)
        {
            if (!e.IsVisible || !chrome.IsAncestorOf(e)) continue;
            if (before.TryGetValue(tab, out var x))
            {
                var d = x - e.TranslatePoint(new Point(), chrome).X;
                if (Math.Abs(d) > 1) Ui.Slide(e, d);
            }
            else if (!known.Contains(tab))
            {
                Ui.Grow(e, new Point(.5, .5), .8);
                e.BeginAnimation(OpacityProperty, new DoubleAnimation(0, e.Opacity, TimeSpan.FromMilliseconds(180)) { FillBehavior = FillBehavior.Stop });
            }
        }
    }

    void BeginTabDrag(BrowserTab tab, FrameworkElement element, double start)
    {
        dragged = tab;
        (tornOff, dropped, dropTarget) = (false, false, null);
        dragStart = start;
        dragShift = 0;
        dragTo = tabs.IndexOf(tab);
        shifts.Clear();
        slots = tabs.Select(t => (t, tabElements[t], VisualTreeHelper.GetOffset(tabElements[t]).X, tabElements[t].ActualWidth)).ToList();
        foreach (var s in slots) s.Element.RenderTransform = new TranslateTransform();
        Panel.SetZIndex(element, 5);
        if (element is Border b && b != addressPill) { b.SetResourceReference(Border.BackgroundProperty, "Menu"); b.SetResourceReference(Border.BorderBrushProperty, "Highlight"); }
        element.CaptureMouse();
    }

    void MoveTabDrag(double x)
    {
        var from = tabs.IndexOf(dragged);
        var me = slots[from];
        var last = slots[^1];
        dragShift = Math.Clamp(x - dragStart, slots[0].X - me.X, last.X + last.Width - me.Width - me.X);
        ((TranslateTransform)me.Element.RenderTransform).X = dragShift;

        var center = me.X + me.Width / 2 + dragShift;
        var to = slots.Where(s => s.Tab != dragged).Count(s => s.X + s.Width / 2 < center);
        // Fixadas ficam sempre antes das demais.
        var pinned = tabs.Count(t => t.Pinned);
        dragTo = dragged.Pinned ? Math.Clamp(to, 0, pinned - 1) : Math.Clamp(to, pinned, tabs.Count - 1);
        for (int i = 0; i < slots.Count; i++)
        {
            if (i == from) continue;
            var shift = i > from && i <= dragTo ? -(me.Width + 4) : i < from && i >= dragTo ? me.Width + 4 : 0;
            if (shifts.GetValueOrDefault(slots[i].Element) == shift) continue;
            shifts[slots[i].Element] = shift;
            slots[i].Element.RenderTransform.BeginAnimation(TranslateTransform.XProperty,
                new DoubleAnimation(shift, TimeSpan.FromMilliseconds(Theme.Motion ? 220 : 0)) { EasingFunction = Ui.Ease });
        }
    }

    void EndTabDrag()
    {
        if (dragged is not { } tab) return;
        dragged = null;
        if (tabElements.TryGetValue(tab, out var element)) Panel.SetZIndex(element, 0);
        if (FinishTearOff(tab)) return;
        if (!tabs.Contains(tab)) { RenderTabs(); return; }
        tabs.Remove(tab);
        tabs.Insert(Math.Min(dragTo, tabs.Count), tab);
        settleUntil = DateTime.Now.AddMilliseconds(280);
        Select(tab);
    }
}
