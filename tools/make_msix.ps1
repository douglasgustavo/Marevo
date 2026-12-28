# Pacote para a Microsoft Store: instalador\Marevo-N.NN.msix. A Store assina o pacote depois da análise.
#   pwsh tools\make_msix.ps1 -Name "..." -Publisher "CN=..." -PublisherName "..."
# Os três valores estão no Partner Center, em Identidade do produto. Ficam guardados em tools\store\identidade.json.
# Sem eles sai um pacote de ensaio, que a Store não aceita.
param([string]$Name, [string]$Publisher, [string]$PublisherName)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$saved = "$PSScriptRoot\store\identidade.json"
if ($Name -and $Publisher -and $PublisherName) { @{ Name = $Name; Publisher = $Publisher; PublisherName = $PublisherName } | ConvertTo-Json | Set-Content $saved }
$id = if (Test-Path $saved) { Get-Content $saved -Raw | ConvertFrom-Json } else { $null }
$version = ([xml](Get-Content "$root\Marevo.csproj")).Project.PropertyGroup.Version
$work = "$root\obj\msix"
if (Test-Path $work) { Remove-Item $work -Recurse -Force }

& dotnet publish "$root\Marevo.csproj" -c Release -r win-x64 --self-contained true '-p:PublishReadyToRun=true' '-p:DebugType=none' -o "$work\app" -nologo -v q
if ($LASTEXITCODE) { throw 'dotnet publish falhou.' }
Get-ChildItem "$work\app" -Filter 'Microsoft.Web.WebView2*.xml' | Remove-Item

Add-Type -AssemblyName System.Drawing
New-Item -ItemType Directory -Force "$work\app\Assets" | Out-Null
$icon = [Drawing.Image]::FromFile("$root\Assets\marevo.png")
foreach ($logo in @{ N = 'StoreLogo'; W = 50; H = 50 }, @{ N = 'Square44x44Logo'; W = 44; H = 44 }, @{ N = 'Square150x150Logo'; W = 150; H = 150 }, @{ N = 'Wide310x150Logo'; W = 310; H = 150 }) {
    $image = [Drawing.Bitmap]::new($logo.W, $logo.H)
    $g = [Drawing.Graphics]::FromImage($image)
    $g.InterpolationMode = 'HighQualityBicubic'
    $side = [Math]::Min($logo.W, $logo.H) * $(if ($logo.W -ge 150) { 0.66 } else { 1 })
    $g.DrawImage($icon, [single](($logo.W - $side) / 2), [single](($logo.H - $side) / 2), [single]$side, [single]$side)
    $image.Save("$work\app\Assets\$($logo.N).png", [Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $image.Dispose()
}
$icon.Dispose()

$escape = { param($s) [Security.SecurityElement]::Escape($s) }
$manifest = (Get-Content "$PSScriptRoot\store\AppxManifest.xml" -Raw -Encoding utf8).
    Replace('{NAME}', $(if ($id) { & $escape $id.Name } else { 'Marevo.Ensaio' })).
    Replace('{PUBLISHER}', $(if ($id) { & $escape $id.Publisher } else { 'CN=Ensaio' })).
    Replace('{PUBLISHERNAME}', $(if ($id) { & $escape $id.PublisherName } else { 'Ensaio' })).
    Replace('{VERSION}', "$([int]$version.Split('.')[0]).$([int]$version.Split('.')[1]).0.0")
Set-Content "$work\app\AppxManifest.xml" $manifest -Encoding utf8

$tool = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\makeappx.exe" | Sort-Object FullName | Select-Object -Last 1
if (-not $tool) { throw 'Falta o makeappx.exe (Windows SDK).' }
New-Item -ItemType Directory -Force "$root\instalador" | Out-Null
$package = "$root\instalador\Marevo-$version$(if (-not $id) { '-ensaio' }).msix"
$log = & $tool.FullName pack /d "$work\app" /p $package /o
if ($LASTEXITCODE) { throw ($log -join "`n") }
Write-Host "Pacote: $package"
