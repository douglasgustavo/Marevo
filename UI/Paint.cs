using System.Windows;
using System.Windows.Media;
using Marevo.Core;
using static Marevo.UI.Hue;

namespace Marevo.UI;

/// <summary>O mesmo desenho para todos os gráficos de linha do tempo, no tipo escolhido em Ajustes, Desempenho.</summary>
static class Paint
{
    public static readonly (string Key, string Name)[] Styles = { ("area", "Área com degradê"), ("line", "Linha"), ("bars", "Barras"), ("dots", "Pontos") };
    public static string Style => Data.Settings.ChartStyle;

    /// <param name="values">De 0 a 1; NaN é trecho sem leitura.</param>
    /// <param name="height">Negativa: o gráfico desce a partir da base.</param>
    public static void Series(DrawingContext d, double[] values, double x0, double step, double baseY, double height, Brush color, string style)
    {
        double Y(int i) => baseY - Math.Clamp(values[i], 0, 1) * height;
        if (style is "bars" or "dots")
        {
            var brush = style == "dots" ? Texture.Of(color, 6, 6, 2) : Shade(color);
            var wide = style == "dots" ? step : Math.Max(2, step * .66);
            for (var i = 0; i < values.Length; i++)
            {
                if (double.IsNaN(values[i])) continue;
                var tall = Math.Max(2, Math.Abs(baseY - Y(i)));
                if (style == "dots") tall = Math.Max(1, Math.Round(tall / 6)) * 6;
                var box = new Rect(x0 + i * step - wide / 2, height < 0 ? baseY : baseY - tall, wide, tall);
                var round = style == "dots" ? 0 : Math.Min(2.5, wide / 2);
                d.DrawRoundedRectangle(brush, null, box, round, round);
            }
            return;
        }
        var stroke = new StreamGeometry();
        var fill = new StreamGeometry();
        using (var s = stroke.Open())
        using (var f = fill.Open())
            for (var i = 0; i < values.Length; i++)
            {
                if (double.IsNaN(values[i])) continue;
                var start = i;
                s.BeginFigure(new Point(x0 + i * step, Y(i)), false, false);
                f.BeginFigure(new Point(x0 + i * step, baseY), true, true);
                for (; i < values.Length && !double.IsNaN(values[i]); i++)
                {
                    var p = new Point(x0 + i * step, Y(i));
                    if (i > start) s.LineTo(p, true, true);
                    f.LineTo(p, false, false);
                }
                f.LineTo(new Point(x0 + (i - 1) * step, baseY), false, false);
            }
        if (style == "area") d.DrawGeometry(height < 0 ? Fade(color, .02, .55) : Fade(color, .55, .02), null, fill);
        d.DrawGeometry(null, new Pen(color, 2) { LineJoin = PenLineJoin.Round }, stroke);
    }
}
