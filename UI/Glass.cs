using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Marevo.UI;

/// <summary>
/// Vidro dos painéis flutuantes. O WPF não desfoca o que está em outra janela (a página),
/// então uma cópia reduzida da tela, só em memória, é desfocada sob o painel.
/// </summary>
public sealed class Glass
{
    readonly BitmapSource picture;
    readonly NativeRect area;

    Glass(BitmapSource picture, NativeRect area) { this.picture = picture; this.area = area; }

    /// <summary>Copia o monitor da janela. Chame antes de abrir o painel.</summary>
    public static Glass Capture(Window window)
    {
        if (!Theme.Glass || window == null) return null; // no Modo Privacidade a própria janela não sai na cópia
        var hwnd = new WindowInteropHelper(window).Handle;
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (hwnd == IntPtr.Zero || Core.Shield.Covers(hwnd) || !GetMonitorInfo(MonitorFromWindow(hwnd, 2), ref info)) return null;
        var r = info.Monitor;
        var copy = Copy(new Point(r.Left, r.Top), new Point(r.Right, r.Bottom), 3);
        return copy == null ? null : new Glass(copy, r);
    }

    /// <summary>Cópia reduzida de um pedaço da tela, em pixels. Fica só na memória.</summary>
    public static BitmapSource Copy(Point from, Point to, int reduce)
    {
        int x = (int)from.X, y = (int)from.Y, width = (int)(to.X - from.X), height = (int)(to.Y - from.Y);
        int w = Math.Max(1, width / reduce), h = Math.Max(1, height / reduce);
        if (width <= 0 || height <= 0) return null;
        var screen = GetDC(IntPtr.Zero);
        var memory = CreateCompatibleDC(screen);
        var bitmap = CreateCompatibleBitmap(screen, w, h);
        var old = SelectObject(memory, bitmap);
        try
        {
            SetStretchBltMode(memory, 4);
            var ok = StretchBlt(memory, 0, 0, w, h, screen, x, y, width, height, 0x00CC0020);
            SelectObject(memory, old);
            if (!ok) return null;
            var source = Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            // A cópia da tela vem com o canal alfa zerado: só as cores interessam.
            var opaque = new WriteableBitmap(new FormatConvertedBitmap(source, PixelFormats.Bgr32, null, 0));
            opaque.Freeze();
            return opaque;
        }
        catch (COMException) { return null; }
        finally
        {
            DeleteDC(memory);
            DeleteObject(bitmap);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }

    /// <summary>Claridade média, de 0 a 1.</summary>
    public static double Luminance(BitmapSource image)
    {
        var small = new FormatConvertedBitmap(new TransformedBitmap(image, new ScaleTransform(Math.Min(1, 24.0 / image.PixelWidth), Math.Min(1, 12.0 / image.PixelHeight))), PixelFormats.Gray8, null, 0);
        var data = new byte[small.PixelWidth * small.PixelHeight];
        small.CopyPixels(data, small.PixelWidth, 0);
        return data.Average(v => v / 255.0);
    }

    /// <summary>Quanto mais o fundo briga com a cor do texto, mais denso fica o vidro.</summary>
    public static Color Tint(double luminance, double clear, double dense, Color color)
    {
        var conflict = color.R < 128 ? luminance : 1 - luminance;
        color.A = (byte)(255 * (clear + (dense - clear) * Math.Clamp(conflict, 0, 1)));
        return color;
    }

    /// <summary>Preenche o painel, já posicionado na tela, com o fundo visto através do vidro.</summary>
    public void Fill(Panel host, double radius)
    {
        if (host.ActualWidth == 0 || PresentationSource.FromVisual(host) == null) return;
        const double bleed = 24; // sobra que evita bordas claras no desfoque
        var a = host.PointToScreen(new Point(-bleed, -bleed));
        var b = host.PointToScreen(new Point(host.ActualWidth + bleed, host.ActualHeight + bleed));
        double w = area.Right - area.Left, h = area.Bottom - area.Top;
        var view = new Rect((a.X - area.Left) / w, (a.Y - area.Top) / h, (b.X - a.X) / w, (b.Y - a.Y) / h);
        var brush = new ImageBrush(picture) { Stretch = Stretch.Fill, Viewbox = view };
        var crop = Rect.Intersect(view, new Rect(0, 0, 1, 1));
        // Vale a cor do texto deste painel: sobre o Monitor de Atividade ele é escuro em qualquer tema.
        var dark = (host.TryFindResource("Label") as SolidColorBrush)?.Color.R > 128;
        var light = dark ? 0d : 1d;
        if (!crop.IsEmpty)
            light = Luminance(new CroppedBitmap(picture, new Int32Rect((int)(crop.X * picture.PixelWidth), (int)(crop.Y * picture.PixelHeight),
                Math.Max(1, (int)(crop.Width * picture.PixelWidth) - 1), Math.Max(1, (int)(crop.Height * picture.PixelHeight) - 1))));
        var tint = Tint(light, .6, .84, dark ? Color.FromRgb(30, 40, 47) : Color.FromRgb(248, 251, 251));
        var lens = new Grid
        {
            ClipToBounds = true,
            Children =
            {
                new Rectangle { Fill = brush, Margin = new Thickness(-bleed), Effect = new BlurEffect { Radius = 14, RenderingBias = RenderingBias.Performance } },
                new Rectangle { Fill = new SolidColorBrush(tint) },
            },
        };
        host.Children.Clear();
        host.Children.Add(lens);
        if (GlassEffect.Supported) host.Effect = new GlassEffect(radius, 20, 22) { Size = new Point(host.ActualWidth, host.ActualHeight) };
        else host.Clip = new RectangleGeometry(new Rect(0, 0, host.ActualWidth, host.ActualHeight), radius, radius);
    }

    [StructLayout(LayoutKind.Sequential)] struct NativeRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct MonitorInfo { public int Size; public NativeRect Monitor, Work; public int Flags; }
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, int flags);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc, int mode);
    [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr dc, int x, int y, int w, int h, IntPtr from, int fx, int fy, int fw, int fh, int op);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
}
