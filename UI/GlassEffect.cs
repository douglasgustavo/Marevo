using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace Marevo.UI;

/// <summary>Lente do vidro líquido (fonte em tools/glass.hlsl): refração na borda, saturação e brilho no contorno.</summary>
public sealed class GlassEffect : ShaderEffect
{
    static PixelShader shader;
    public static bool Supported { get; } = RenderCapability.IsPixelShaderVersionSupported(3, 0) && Load();

    static bool Load()
    {
        try
        {
            using var file = File.OpenRead(Path.Combine(Core.Engine.AssetsFolder, "glass.ps"));
            shader = new PixelShader();
            shader.SetStreamSource(file);
            shader.Freeze();
            return true;
        }
        catch (Exception ex) { Core.Data.Log(ex); return false; }
    }

    public GlassEffect(double radius, double depth, double strength)
    {
        PixelShader = shader;
        SetValue(RadiusProperty, radius);
        SetValue(DepthProperty, depth);
        SetValue(StrengthProperty, strength);
        SetValue(SaturationProperty, 1.6);
        SetValue(ShineProperty, Theme.Dark ? .34 : .6);
        foreach (var p in new[] { InputProperty, SizeProperty, RadiusProperty, DepthProperty, StrengthProperty, SaturationProperty, ShineProperty }) UpdateShaderValue(p);
    }

    public Point Size { set => SetValue(SizeProperty, value); }

    static readonly DependencyProperty InputProperty = RegisterPixelShaderSamplerProperty("Input", typeof(GlassEffect), 0, SamplingMode.Bilinear);
    static readonly DependencyProperty SizeProperty = Constant("Size", new Point(1, 1), 0);
    static readonly DependencyProperty RadiusProperty = Constant("Radius", 0d, 1);
    static readonly DependencyProperty DepthProperty = Constant("Depth", 1d, 2);
    static readonly DependencyProperty StrengthProperty = Constant("Strength", 0d, 3);
    static readonly DependencyProperty SaturationProperty = Constant("Saturation", 1d, 4);
    static readonly DependencyProperty ShineProperty = Constant("Shine", 0d, 5);

    static DependencyProperty Constant(string name, object value, int register) =>
        DependencyProperty.Register(name, value.GetType(), typeof(GlassEffect), new UIPropertyMetadata(value, PixelShaderConstantCallback(register)));
}
