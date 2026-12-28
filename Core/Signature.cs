using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Marevo.Core;

/// <summary>Só é instalado sozinho o que foi assinado com a chave do projeto (tools\sign.ps1), para a versão anunciada.</summary>
public static class Signature
{
    const string PublicKey = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAErD/T7srYuH67AbyS9MlZnGZfe4bBFmgjX/ZBrILa++Wcx1l+0yVhXTsbm+l7IZwYqnWdCkYRUJXgMYTM8mud1Q==";

    public static bool Verify(Stream installer, string version, string signature)
    {
        try
        {
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(PublicKey), out _);
            var hash = Convert.ToHexString(SHA256.HashData(installer)).ToLowerInvariant();
            // A versão entra na assinatura: um instalador antigo não passa por novo.
            return key.VerifyData(Encoding.UTF8.GetBytes($"Marevo {version}\n{hash}\n"), Convert.FromBase64String(signature.Trim()), HashAlgorithmName.SHA256);
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException) { return false; }
    }
}
