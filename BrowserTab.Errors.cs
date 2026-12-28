using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Marevo.Core;
using Marevo.UI;

namespace Marevo;

/// <summary>Telas de erro próprias, no lugar das que o Edge desenharia.</summary>
public partial class BrowserTab
{
    // Certificados aceitos pela pessoa, só até o navegador fechar e só para aquele site e aquele certificado.
    static readonly HashSet<string> trusted = new();
    readonly string errorKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
    string refusedCertificate, refusedUrl;

    // Modo “só HTTPS”: endereços sem proteção são tentados com ela; sem sucesso, a pessoa decide.
    static readonly HashSet<string> allowedHttp = new();
    string upgradedFrom;
    bool insecure;

    bool UpgradeToHttps(CoreWebView2NavigationStartingEventArgs e)
    {
        if (e.Uri.StartsWith("https:")) return false;
        if (!Data.Settings.HttpsOnly || !Uri.TryCreate(e.Uri, UriKind.Absolute, out var u) || u.Scheme != "http" || Privacy.IsLocal(u) || allowedHttp.Contains(u.Host))
        {
            if (e.Uri != Engine.ErrorUrl) (upgradedFrom, insecure) = (null, false);
            return false;
        }
        e.Cancel = true;
        var secure = "https" + u.AbsoluteUri[4..];
        // O próprio site mandou de volta para o endereço sem proteção: tentar de novo não teria fim.
        var loop = e.IsRedirected && upgradedFrom != null && new Uri(upgradedFrom).Host == u.Host;
        upgradedFrom = u.AbsoluteUri;
        Face.Dispatcher.BeginInvoke(() => { if (loop) RefuseHttp(); else Core?.Navigate(secure); });
        return true;
    }

    void RefuseHttp()
    {
        (refusedCertificate, refusedUrl, insecure, upgradedFrom) = (null, upgradedFrom, true, null);
        Core?.Navigate(Engine.ErrorUrl);
    }

    void OnCertificateError(object sender, CoreWebView2ServerCertificateErrorDetectedEventArgs e)
    {
        var id = Engine.Host(e.RequestUri) + "|" + e.ServerCertificate.DerEncodedSerialNumber + "|" + e.ServerCertificate.ToX509Certificate2().Thumbprint;
        if (trusted.Contains(id)) { e.Action = CoreWebView2ServerCertificateErrorAction.AlwaysAllow; return; }
        e.Action = CoreWebView2ServerCertificateErrorAction.Cancel;
        if (e.RequestUri.TrimEnd('/') != pendingDocument?.TrimEnd('/')) return;
        // Cancelar deixaria a página anterior no lugar; o aviso abre numa página local, fora do alcance dela.
        (refusedCertificate, refusedUrl) = (id, e.RequestUri);
        Face.Dispatcher.BeginInvoke(() => Core?.Navigate(Engine.ErrorUrl));
    }

    bool IsRefusedPage => Core?.Source == Engine.ErrorUrl;
    /// <summary>Na página local do aviso, o campo de endereço mostra o site recusado.</summary>
    string Shown(string url) => url == Engine.ErrorUrl && refusedUrl != null ? refusedUrl : url;

    /// <summary>Recarregar sobre o aviso tenta o site de novo.</summary>
    public bool RetryRefused()
    {
        if (!IsRefusedPage || refusedUrl == null) return false;
        Core.Navigate(refusedUrl);
        return true;
    }

    /// <summary>Desenha a tela de erro quando a navegação falhou. Devolve falso se a página tem conteúdo próprio.</summary>
    async Task<bool> ShowErrorAsync(CoreWebView2NavigationCompletedEventArgs e)
    {
        // Só a página local que abriu de fato; uma navegação cancelada também termina com ela ainda à mostra.
        var unsafeSite = IsRefusedPage && e.IsSuccess;
        if (!unsafeSite && refusedUrl != null) return false; // o aviso de certificado já está a caminho
        if (unsafeSite && refusedUrl == null) { Core.Navigate(Engine.StartUrl); return false; }
        if (!unsafeSite && !e.IsSuccess && upgradedFrom != null && e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled) { RefuseHttp(); return false; }
        if (!unsafeSite && (e.IsSuccess || e.WebErrorStatus is CoreWebView2WebErrorStatus.OperationCanceled or CoreWebView2WebErrorStatus.ConnectionAborted)) return false;
        var status = e.WebErrorStatus;
        try
        {
            // Muitos sites têm a própria página de erro 404 ou 500: ela fica.
            if (e.HttpStatusCode >= 400 && await Core.ExecuteScriptAsync("!location.href.startsWith('chrome-error:')&&!!document.body&&(document.body.innerText.trim().length>0||document.images.length>0)") == "true") return false;
            var (title, text, icon) = Describe(status, e.HttpStatusCode);
            if (unsafeSite) (title, text, icon) = ("Esta Conexão Não É Privada", $"O certificado de “{Host}” não é confiável. Alguém pode estar se passando pelo site para roubar suas informações.", Ui.Lock);
            if (unsafeSite && insecure) (title, text, icon) = ("Este Site Não Oferece Conexão Segura", $"“{Engine.Host(refusedUrl)}” só abriu sem HTTPS. O que você enviar pode ser lido no caminho.", Ui.Lock);
            var accent = ((SolidColorBrush)System.Windows.Application.Current.Resources["AccentFill"]).Color;
            var data = JsonSerializer.Serialize(new
            {
                title = Loc.T(title), text = Loc.T(text), icon, unsafeSite,
                lang = Loc.Current,
                labels = new { back = Loc.T("Voltar"), retry = Loc.T("Tentar Novamente"), more = Loc.T("Detalhes"), proceed = Loc.T("Visitar Este Site Mesmo Assim") },
                dark = Theme.Dark,
                accent = $"#{accent.R:X2}{accent.G:X2}{accent.B:X2}",
                back = Core.CanGoBack,
                key = errorKey,
                details = Loc.T(unsafeSite && insecure ? "O modo só HTTPS está ligado em Ajustes, Privacidade. Continue apenas se não for digitar senhas nem dados pessoais." : unsafeSite ? "Só continue se você conhece este site e sabe por que o certificado dele não é válido, como em um roteador ou servidor da sua rede." : Url),
                code = Loc.T(unsafeSite && insecure ? "Sem HTTPS" : unsafeSite ? "Certificado inválido" : e.HttpStatusCode >= 400 ? "HTTP " + e.HttpStatusCode : status.ToString()),
            }).Replace("\"unsafeSite\":", "\"unsafe\":");
            await Core.ExecuteScriptAsync(Engine.ErrorScript + "(" + data + ")");
            return true;
        }
        catch (Exception ex) { Data.Log(ex); return false; }
    }

    (string Title, string Text, string Icon) Describe(CoreWebView2WebErrorStatus status, int http)
    {
        const string offline = "M4,4 L20,20 M8.5,14.5 A5,5 0 0 1 14,13.6 M5.5,11.5 A9,9 0 0 1 9,9.3 M13,8.6 A9,9 0 0 1 18.5,11.5 M2.5,8.5 A13,13 0 0 1 6,6.2 M10.5,4.6 A13,13 0 0 1 21.5,8.5 M12,18 V18.1";
        if (!System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable())
            return ("Você Não Está Conectado à Internet", "O Marevo não pode abrir a página porque o computador está sem conexão.", offline);
        if (http == 404) return ("Página Não Encontrada", $"“{Host}” não tem uma página neste endereço.", Ui.Search);
        if (http >= 500) return ("O Site Está com Problemas", $"O servidor de “{Host}” não conseguiu responder. Tente novamente em alguns minutos.", Ui.Globe);
        if (http >= 400) return ("Acesso Recusado", $"“{Host}” não permitiu abrir esta página.", Ui.Lock);
        return status switch
        {
            CoreWebView2WebErrorStatus.HostNameNotResolved => ("Servidor Não Encontrado", $"O Marevo não encontrou “{Host}”. Verifique se o endereço está certo.", Ui.Search),
            CoreWebView2WebErrorStatus.CannotConnect or CoreWebView2WebErrorStatus.ServerUnreachable =>
                ("Não Foi Possível Conectar", $"“{Host}” recusou a conexão ou está fora do ar.", Ui.Globe),
            CoreWebView2WebErrorStatus.Timeout => ("O Site Demorou a Responder", $"“{Host}” não respondeu a tempo. Tente novamente em alguns minutos.", Ui.Clock),
            CoreWebView2WebErrorStatus.Disconnected => ("Você Não Está Conectado à Internet", "O Marevo não pode abrir a página porque a conexão caiu.", offline),
            CoreWebView2WebErrorStatus.ConnectionReset => ("A Conexão Foi Interrompida", $"“{Host}” encerrou a conexão antes de a página abrir.", Ui.Globe),
            CoreWebView2WebErrorStatus.RedirectFailed => ("A Página Não Abre", $"“{Host}” redireciona sem parar. Remover os cookies deste site pode resolver.", Ui.Reload),
            _ => ("Não É Possível Abrir a Página", $"Ocorreu um erro ao abrir “{Host}”.", Ui.Globe),
        };
    }

    void OnErrorAction(JsonElement m)
    {
        // A chave sorteada impede que um site finja ser a tela de erro.
        if (!m.TryGetProperty("key", out var key) || key.ToString() != errorKey) return;
        switch (m.GetProperty("action").GetString())
        {
            case "back": Core.GoBack(); break;
            case "retry": Core.Reload(); break;
            case "proceed" when insecure && refusedUrl != null:
                var plain = refusedUrl;
                allowedHttp.Add(new Uri(plain).Host);
                (refusedUrl, insecure) = (null, false);
                Core.Navigate(plain);
                break;
            case "proceed" when refusedCertificate != null && refusedUrl != null:
                trusted.Add(refusedCertificate);
                var url = refusedUrl;
                (refusedCertificate, refusedUrl) = (null, null);
                Core.Navigate(url);
                break;
        }
    }

    /// <summary>O processo da página parou: recarrega uma vez e, se repetir, avisa.</summary>
    DateTime lastCrash;
    void OnProcessFailed(object sender, CoreWebView2ProcessFailedEventArgs e)
    {
        Data.Log(new Exception("Processo da página falhou: " + e.ProcessFailedKind));
        if (e.ProcessFailedKind is not (CoreWebView2ProcessFailedKind.RenderProcessExited or CoreWebView2ProcessFailedKind.RenderProcessUnresponsive)) return;
        if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessUnresponsive) return; // pode voltar sozinha
        var again = DateTime.Now - lastCrash < TimeSpan.FromSeconds(30);
        lastCrash = DateTime.Now;
        Face.Dispatcher.BeginInvoke(() =>
        {
            if (Core == null) return;
            if (!again || Alert.Show(window, "Esta página parou de funcionar", $"Ocorreu um problema repetido em “{Host}”.", "Recarregar", "Cancelar")) Core.Reload();
        });
    }
}
