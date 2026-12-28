# Gera Assets\marevo.ico e marevo.png: um veleiro de duas velas sobre a onda, sem moldura.
# Uso: pwsh -STA -File tools\make_icon.ps1
Add-Type -AssemblyName PresentationCore, PresentationFramework, WindowsBase
$assets = Join-Path (Split-Path $PSScriptRoot) 'Assets'
# camada: caminho, cor inicial, cor final, direção x1,y1,x2,y2, opacidade (quadro de 256)
$layers=@(
 # duas velas curvas
  ,@('M120,16 C206,70 232,150 210,196 L118,196 C150,140 150,76 120,16 Z','#FFB37A','#EE4C74',0,0,1,1,1)
  ,@('M106,52 C62,96 34,150 30,196 L104,196 C122,152 124,100 106,52 Z','#3BE3CB','#0E7F95',0,0,1,1,1)
  ,@('M18,210 C60,196 90,226 128,214 C166,202 200,196 238,208 C214,244 164,244 128,238 C84,248 36,240 18,210 Z','#1FA9C9','#0B4A80',0,0,1,0,1)
 )
function Render($layers,[int]$n){
 $v=New-Object System.Windows.Media.DrawingVisual; $dc=$v.RenderOpen(); $dc.PushTransform((New-Object System.Windows.Media.ScaleTransform(($n/256),($n/256))))
 foreach($l in $layers){ $br=New-Object System.Windows.Media.LinearGradientBrush
  $br.StartPoint=New-Object System.Windows.Point($l[3],$l[4]); $br.EndPoint=New-Object System.Windows.Point($l[5],$l[6])
  $br.GradientStops.Add((New-Object System.Windows.Media.GradientStop(([System.Windows.Media.ColorConverter]::ConvertFromString($l[1])),0)))
  $br.GradientStops.Add((New-Object System.Windows.Media.GradientStop(([System.Windows.Media.ColorConverter]::ConvertFromString($l[2])),1)))
  $br.Opacity=$l[7]; $dc.DrawGeometry($br,$null,[System.Windows.Media.Geometry]::Parse($l[0])) }
 $dc.Close(); $b=New-Object System.Windows.Media.Imaging.RenderTargetBitmap($n,$n,96,96,[System.Windows.Media.PixelFormats]::Pbgra32); $b.Render($v)
 $e=New-Object System.Windows.Media.Imaging.PngBitmapEncoder; $e.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($b)); $m=New-Object IO.MemoryStream; $e.Save($m); ,$m.ToArray() }
$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$images = foreach ($s in $sizes) { , (Render $layers $s) }
$out = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter($out)
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $dim = [byte]($sizes[$i] % 256)
    $w.Write($dim); $w.Write($dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$images[$i].Length); $w.Write([uint32]$offset)
    $offset += $images[$i].Length
}
foreach ($image in $images) { $w.Write($image) }
[System.IO.File]::WriteAllBytes((Join-Path $assets 'marevo.ico'), $out.ToArray())
[System.IO.File]::WriteAllBytes((Join-Path $assets 'marevo.png'), (Render $layers 256))
'ok'
