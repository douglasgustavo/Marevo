# Lança uma versão nova: confere o histórico, publica em dist e refaz o instalador.
# Uso:  pwsh tools\release.ps1          sobe 0.01 na versão e compila
#       pwsh tools\release.ps1 -Same    compila de novo sem mudar o número
param([switch]$Same)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$project = Join-Path $root 'Marevo.csproj'
$text = [IO.File]::ReadAllText($project)
$current = [regex]::Match($text, '<Version>(\d+)\.(\d+)</Version>')
if (-not $current.Success) { throw 'Versão não encontrada no Marevo.csproj.' }
$major = [int]$current.Groups[1].Value; $minor = [int]$current.Groups[2].Value
if (-not $Same) { $minor++; if ($minor -gt 99) { $major++; $minor = 0 } }
$version = '{0}.{1:00}' -f $major, $minor

if (-not (Select-String -Path "$root\CHANGELOG.md" -Pattern "^## $([regex]::Escape($version))\b" -Quiet)) {
    throw "Escreva primeiro a entrada '## $version' no CHANGELOG.md."
}
[IO.File]::WriteAllText($project, $text.Replace($current.Value, "<Version>$version</Version>"))

& dotnet publish $project -c Release -o "$root\dist" -nologo -v q
if ($LASTEXITCODE) { throw 'dotnet publish falhou.' }
& "$PSScriptRoot\make_installer.ps1"
& "$PSScriptRoot\sign.ps1"
Write-Host "Marevo $version pronto."
