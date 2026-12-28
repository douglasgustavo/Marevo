# Gera instalador\Marevo.exe: navegador com o .NET incluído + desinstalador.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$work = Join-Path $root 'obj\installer'
$version = ([xml](Get-Content "$root\Marevo.csproj")).Project.PropertyGroup.Version
if (Test-Path $work) { Remove-Item $work -Recurse -Force }
$app = "$work\app"

function Invoke-Dotnet { & dotnet @args; if ($LASTEXITCODE) { throw "dotnet falhou: $args" } }

Invoke-Dotnet publish "$root\Marevo.csproj" -c Release -r win-x64 --self-contained true '-p:PublishReadyToRun=true' '-p:DebugType=none' -o $app -nologo -v q
Get-ChildItem $app -Filter 'Microsoft.Web.WebView2*.xml' | Remove-Item

# Leitor de sensores: usado só na instalação completa.
Invoke-Dotnet build "$PSScriptRoot\sensors\Sensors.csproj" -c Release "-p:Version=$version" -o "$work\sensors" -nologo -v q
New-Item -ItemType Directory -Force "$app\sensores" | Out-Null
Copy-Item "$work\sensors\XBrowser.Sensores.exe" "$app\sensores"

$setup = "$PSScriptRoot\installer\Installer.csproj"
Invoke-Dotnet build $setup -c Release "-p:Version=$version" '-p:AssemblyName=Desinstalar' -o "$work\remover" -nologo -v q
Copy-Item "$work\remover\Desinstalar.exe" $app

Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($app, "$work\payload.zip", [IO.Compression.CompressionLevel]::Optimal, $false)
Invoke-Dotnet build $setup -c Release "-p:Version=$version" '-p:AssemblyName=Instalar Marevo' "-p:Payload=$work\payload.zip" -o "$work\setup" -nologo -v q
New-Item -ItemType Directory -Force "$root\instalador" | Out-Null
Copy-Item "$work\setup\Instalar Marevo.exe" "$root\instalador\Marevo.exe" -Force
Get-ChildItem "$root\instalador" | ForEach-Object { '{0}  {1:N1} MB' -f $_.FullName, ($_.Length / 1MB) }
