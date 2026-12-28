using System.Windows;
using System.Windows.Interop;
using Windows.Security.Credentials.UI;

namespace Marevo.Core;

/// <summary>Confirmação de identidade pelo Windows Hello (rosto, digital ou PIN).</summary>
public static class Hello
{
    static DateTime unlockedUntil;
    static bool asking;

    public static async Task<bool> AvailableAsync()
    {
        try { return await UserConsentVerifier.CheckAvailabilityAsync() == UserConsentVerifierAvailability.Available; }
        catch (Exception ex) { Data.Log(ex); return false; }
    }

    /// <summary>
    /// Pede a confirmação. Sem Windows Hello configurado não há o que verificar e o acesso é liberado.
    /// Com <paramref name="reuse"/>, uma confirmação recente (5 minutos) continua valendo.
    /// </summary>
    public static async Task<bool> VerifyAsync(Window owner, string reason, bool reuse = false)
    {
        if (reuse && DateTime.Now < unlockedUntil) return true;
        if (asking) return false;
        asking = true;
        try
        {
            var availability = await UserConsentVerifier.CheckAvailabilityAsync();
            if (availability is UserConsentVerifierAvailability.DeviceNotPresent or
                UserConsentVerifierAvailability.NotConfiguredForUser or
                UserConsentVerifierAvailability.DisabledByPolicy) return true;
            var hwnd = new WindowInteropHelper(owner).Handle;
            var result = await UserConsentVerifierInterop.RequestVerificationForWindowAsync(hwnd, reason);
            if (result != UserConsentVerificationResult.Verified) return false;
            unlockedUntil = DateTime.Now.AddMinutes(5);
            return true;
        }
        catch (Exception ex)
        {
            Data.Log(ex);
            return false; // em caso de falha, as senhas continuam protegidas
        }
        finally { asking = false; }
    }

    public static void Lock() => unlockedUntil = default;
}
