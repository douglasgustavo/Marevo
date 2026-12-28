# Assina o instalador para a atualização automática. Uso: pwsh tools\sign.ps1
# A chave privada fica em %USERPROFILE%\.marevo, cifrada com a conta do Windows. Nunca vai para o repositório.
# Sem essa chave não há como publicar uma versão que os navegadores instalem sozinhos.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$file = Join-Path $env:USERPROFILE '.marevo\chave-de-assinatura.bin'
$key = [Security.Cryptography.ECDsa]::Create([Security.Cryptography.ECCurve+NamedCurves]::nistP256)
if (Test-Path $file) {
    $plain = [Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($file), $null, 'CurrentUser')
    $read = 0; $key.ImportPkcs8PrivateKey($plain, [ref]$read)
} else {
    New-Item -ItemType Directory -Force (Split-Path $file) | Out-Null
    [IO.File]::WriteAllBytes($file, [Security.Cryptography.ProtectedData]::Protect($key.ExportPkcs8PrivateKey(), $null, 'CurrentUser'))
    Write-Host "Chave nova criada em $file"
}
$public = [Convert]::ToBase64String($key.ExportSubjectPublicKeyInfo())
if (-not (Select-String -Path "$root\Core\Signature.cs" -SimpleMatch $public -Quiet)) {
    throw "A chave pública em Core\Signature.cs não é a desta chave privada. Chave pública: $public"
}
$version = ([xml](Get-Content "$root\Marevo.csproj")).Project.PropertyGroup.Version
$installer = "$root\instalador\Marevo.exe"
$hash = (Get-FileHash $installer -Algorithm SHA256).Hash.ToLowerInvariant()
$signature = $key.SignData([Text.Encoding]::UTF8.GetBytes("Marevo $version`n$hash`n"), [Security.Cryptography.HashAlgorithmName]::SHA256)
# O Marevo 1.22 ainda procura o nome com a versão: a Release leva também esta cópia, até todos passarem dele.
$old = New-Item -ItemType Directory -Force "$root\instalador\transicao"
Copy-Item $installer "$old\Instalar-Marevo-$version.exe" -Force
[IO.File]::WriteAllText("$installer.sig", [Convert]::ToBase64String($signature))
[IO.File]::WriteAllText("$old\Instalar-Marevo-$version.exe.sig", [Convert]::ToBase64String($signature))
Write-Host "Assinado: Marevo.exe (versão $version)"
