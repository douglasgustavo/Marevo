# Pôster (2:3), arte de caixa e ícones de bloco (1:1) da Microsoft Store, em instalador\loja. Uso: pwsh -STA -File tools\make_store_art.ps1
Add-Type -AssemblyName PresentationCore, WindowsBase
$folder = Join-Path (Split-Path $PSScriptRoot) 'instalador\loja'
New-Item -ItemType Directory -Force $folder | Out-Null
function Color($c) { [Windows.Media.ColorConverter]::ConvertFromString($c) }
function Fill($from, $to, $x2, $y2) { [Windows.Media.LinearGradientBrush]::new((Color $from), (Color $to), [Windows.Point]::new(0, 0), [Windows.Point]::new($x2, $y2)) }
function Shape($dc, $path, $brush) { $dc.DrawGeometry($brush, $null, [Windows.Media.Geometry]::Parse($path)) }

function Art([string]$file, [int]$w, [int]$h, [double]$icon, [double]$top, [double]$name) {
    $v = [Windows.Media.DrawingVisual]::new(); $dc = $v.RenderOpen()
    $dc.DrawRectangle((Fill '#1B2429' '#0B5F66' 0.4 1), $null, [Windows.Rect]::new(0, 0, $w, $h))
    # o mar ao pé da arte, desenhado numa faixa de 1000 x 200
    $dc.PushTransform([Windows.Media.MatrixTransform]::new(($w / 1000), 0, 0, ($w / 1000), 0, ($h - $w / 5)))
    $dc.PushOpacity(0.30); Shape $dc 'M0,90 C160,40 320,140 500,100 S840,50 1000,100 L1000,200 0,200 Z' (Fill '#1FA9C9' '#1FA9C9' 1 0); $dc.Pop()
    $dc.PushOpacity(0.55); Shape $dc 'M0,135 C200,95 360,180 600,140 S880,120 1000,150 L1000,200 0,200 Z' (Fill '#1FA9C9' '#0B4A80' 1 0); $dc.Pop()
    $dc.Pop()
    # o veleiro do ícone (quadro de 256)
    $k = $icon / 256
    $dc.PushTransform([Windows.Media.MatrixTransform]::new($k, 0, 0, $k, (($w - $icon) / 2), $top))
    Shape $dc 'M120,16 C206,70 232,150 210,196 L118,196 C150,140 150,76 120,16 Z' (Fill '#FFB37A' '#EE4C74' 1 1)
    Shape $dc 'M106,52 C62,96 34,150 30,196 L104,196 C122,152 124,100 106,52 Z' (Fill '#3BE3CB' '#0E7F95' 1 1)
    Shape $dc 'M18,210 C60,196 90,226 128,214 C166,202 200,196 238,208 C214,244 164,244 128,238 C84,248 36,240 18,210 Z' (Fill '#1FA9C9' '#0B4A80' 1 0)
    $dc.Pop()
    if ($name -gt 0) {   # a arte de super-herói e o quadrado em destaque vão sem o nome
    $face = [Windows.Media.Typeface]::new([Windows.Media.FontFamily]::new('Segoe UI'), [Windows.FontStyles]::Normal, [Windows.FontWeights]::Bold, [Windows.FontStretches]::Normal)
    $text = [Windows.Media.FormattedText]::new('Marevo', [Globalization.CultureInfo]::InvariantCulture, 'LeftToRight', $face, $name, [Windows.Media.Brushes]::White, 1.0)
    $dc.DrawText($text, [Windows.Point]::new((($w - $text.Width) / 2), ($top + $icon + $name * 0.15)))
    }
    $dc.Close()
    $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new($w, $h, 96, 96, [Windows.Media.PixelFormats]::Pbgra32); $bitmap.Render($v)
    $png = [Windows.Media.Imaging.PngBitmapEncoder]::new(); $png.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $stream = [IO.File]::Create((Join-Path $folder $file)); $png.Save($stream); $stream.Dispose()
}
Art 'poster-1440x2160.png' 1440 2160 960 420 250
Art 'caixa-2160x2160.png' 2160 2160 1100 330 330
Art 'superheroi-3840x2160.png' 3840 2160 1200 360 0
Art 'hero-com-titulo-1920x1080.png' 1920 1080 420 70 140
Art 'chave-marcada-584x800.png' 584 800 380 130 110
Art 'destaque-1080x1080.png' 1080 1080 660 170 0
# ícones de bloco: só o veleiro, fundo transparente, centrado e com uma folga
foreach ($n in 300, 150, 71) {
    $v = [Windows.Media.DrawingVisual]::new(); $dc = $v.RenderOpen()
    $k = $n * 0.92 / 230
    $dc.PushTransform([Windows.Media.MatrixTransform]::new($k, 0, 0, $k, ($n / 2 - 128 * $k), ($n / 2 - 128 * $k)))
    Shape $dc 'M120,16 C206,70 232,150 210,196 L118,196 C150,140 150,76 120,16 Z' (Fill '#FFB37A' '#EE4C74' 1 1)
    Shape $dc 'M106,52 C62,96 34,150 30,196 L104,196 C122,152 124,100 106,52 Z' (Fill '#3BE3CB' '#0E7F95' 1 1)
    Shape $dc 'M18,210 C60,196 90,226 128,214 C166,202 200,196 238,208 C214,244 164,244 128,238 C84,248 36,240 18,210 Z' (Fill '#1FA9C9' '#0B4A80' 1 0)
    $dc.Close()
    $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new($n, $n, 96, 96, [Windows.Media.PixelFormats]::Pbgra32); $bitmap.Render($v)
    $png = [Windows.Media.Imaging.PngBitmapEncoder]::new(); $png.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $stream = [IO.File]::Create((Join-Path $folder "icone-${n}x$n.png")); $png.Save($stream); $stream.Dispose()
}
Get-ChildItem $folder -Filter '*x*.png' | ForEach-Object { '{0}  {1:N0} KB' -f $_.Name, ($_.Length / 1KB) }
