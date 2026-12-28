# Cópia de segurança da chave de assinatura, protegida por senha. Quem digita a senha é você.
#   pwsh tools\key_backup.ps1              cria a cópia em Documentos
#   pwsh tools\key_backup.ps1 -Restore     traz a cópia de volta (outro computador ou Windows formatado)
param([switch]$Restore, [string]$Backup = (Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'Marevo - chave de assinatura.p8'), [securestring]$Password)
$ErrorActionPreference = 'Stop'
$file = Join-Path $env:USERPROFILE '.marevo\chave-de-assinatura.bin'
$key = [Security.Cryptography.ECDsa]::Create([Security.Cryptography.ECCurve+NamedCurves]::nistP256)
function Bytes([securestring]$s) { [Text.Encoding]::UTF8.GetBytes([Net.NetworkCredential]::new('', $s).Password) }
$read = 0

if ($Restore) {
    if (Test-Path $file) { throw "Já existe uma chave em $file. Nada foi alterado." }
    if (-not $Password) { $Password = Read-Host 'Senha da cópia' -AsSecureString }
    $key.ImportEncryptedPkcs8PrivateKey([byte[]](Bytes $Password), [IO.File]::ReadAllBytes($Backup), [ref]$read)
    New-Item -ItemType Directory -Force (Split-Path $file) | Out-Null
    [IO.File]::WriteAllBytes($file, [Security.Cryptography.ProtectedData]::Protect($key.ExportPkcs8PrivateKey(), $null, 'CurrentUser'))
    Write-Host "Chave restaurada em $file"
    return
}

if (-not (Test-Path $file)) { throw "Não há chave em $file." }
if (Test-Path $Backup) { throw "Já existe um arquivo em $Backup. Mova-o ou apague antes. Nada foi alterado." }
if (-not $Password) {
    $Password = Read-Host 'Escolha uma senha (10 caracteres ou mais)' -AsSecureString
    $again = Read-Host 'Digite a senha de novo' -AsSecureString
    if ([Net.NetworkCredential]::new('', $Password).Password -cne [Net.NetworkCredential]::new('', $again).Password) { throw 'As senhas não são iguais. Nada foi criado.' }
}
if ($Password.Length -lt 10) { throw 'A senha precisa ter 10 caracteres ou mais. Nada foi criado.' }
$plain = [Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($file), $null, 'CurrentUser')
$key.ImportPkcs8PrivateKey($plain, [ref]$read)
$how = [Security.Cryptography.PbeParameters]::new('Aes256Cbc', 'SHA256', 600000)
[IO.File]::WriteAllBytes($Backup, $key.ExportEncryptedPkcs8PrivateKey([byte[]](Bytes $Password), $how))
Write-Host "Cópia criada em $Backup"
Write-Host 'Guarde esse arquivo também fora deste computador (um pendrive, por exemplo) e não esqueça a senha.'
