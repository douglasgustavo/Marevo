using System.IO;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Marevo.Core;

/// <summary>Opções de Ajustes, Privacidade, que dependem do motor de páginas.</summary>
public static class Privacy
{
    public static readonly (string Key, string Name, string Template)[] Resolvers =
    {
        ("", "O do sistema", null),
        ("cloudflare", "Cloudflare (1.1.1.1)", "https://cloudflare-dns.com/dns-query"),
        ("google", "Google (8.8.8.8)", "https://dns.google/dns-query"),
        ("quad9", "Quad9 (bloqueia sites perigosos)", "https://dns.quad9.net/dns-query"),
        ("adguard", "AdGuard (bloqueia anúncios)", "https://dns.adguard-dns.com/dns-query"),
    };

    /// <summary>O DNS criptografado fica nas preferências do próprio motor, lidas quando ele começa.</summary>
    public static void SetDns(string userData)
    {
        var template = Resolvers.FirstOrDefault(r => r.Key == Data.Settings.Dns).Template;
        var file = Path.Combine(userData, "EBWebView", "Local State");
        try
        {
            var root = File.Exists(file) ? JsonNode.Parse(File.ReadAllText(file)) as JsonObject : null;
            if (template == null && root?.ContainsKey("dns_over_https") != true) return;
            root ??= new JsonObject();
            // “secure”: sem volta para o DNS comum, nada é perguntado em texto aberto.
            if (template == null) root.Remove("dns_over_https");
            else root["dns_over_https"] = new JsonObject { ["mode"] = "secure", ["templates"] = template };
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file, root.ToJsonString());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { Data.Log(ex); }
    }

    /// <summary>Argumentos lidos pelo motor só quando ele começa.</summary>
    public static string EngineArguments()
    {
        var s = Data.Settings;
        var args = new List<string>();
        if (s.BlockThirdPartyCookies) args.Add("--test-third-party-cookie-phaseout");
        if (s.HideWebRtcAddress) args.Add("--webrtc-ip-handling-policy=disable_non_proxied_udp");
        return string.Join(' ', args);
    }

    /// <summary>Roteadores, aparelhos da rede local e o próprio computador raramente têm HTTPS.</summary>
    public static bool IsLocal(Uri u)
    {
        var host = u.Host.Trim('[', ']');
        if (u.IsLoopback || host.EndsWith(".local") || host.EndsWith(".test") || host.EndsWith(".localhost")) return true;
        if (!IPAddress.TryParse(host, out var ip)) return !host.Contains('.');
        var b = ip.GetAddressBytes();
        return b.Length == 16 ? ip.IsIPv6LinkLocal || (b[0] & 0xFE) == 0xFC
            : b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254);
    }

    public const string SignalScript = "Object.defineProperty(Navigator.prototype,'globalPrivacyControl',{get:()=>true,configurable:true});Object.defineProperty(Navigator.prototype,'doNotTrack',{get:()=>'1',configurable:true});";

    /// <summary>Embaralha de leve o que os sites usam para reconhecer o computador sem cookies. Reduz, não elimina.</summary>
    public const string FingerprintScript = """
(()=>{const seed=(Math.random()*255)|0;
const set=(o,k,v)=>{try{Object.defineProperty(o,k,{get:()=>v,configurable:true})}catch{}};
set(Navigator.prototype,'hardwareConcurrency',8);set(Navigator.prototype,'deviceMemory',8);
const read=CanvasRenderingContext2D.prototype.getImageData;
const noise=d=>{for(let i=seed%97;i<d.length;i+=388)d[i]^=1;};
CanvasRenderingContext2D.prototype.getImageData=function(...a){const r=read.apply(this,a);noise(r.data);return r};
const copy=c=>{if(!c.width||!c.height)return c;const t=document.createElement('canvas');t.width=c.width;t.height=c.height;const x=t.getContext('2d');x.drawImage(c,0,0);const r=read.call(x,0,0,t.width,t.height);noise(r.data);x.putImageData(r,0,0);return t};
for(const k of['toDataURL','toBlob']){const f=HTMLCanvasElement.prototype[k];HTMLCanvasElement.prototype[k]=function(...a){return f.apply(copy(this),a)}}
for(const G of[window.WebGLRenderingContext,window.WebGL2RenderingContext]){if(!G)continue;const p=G.prototype.getParameter;G.prototype.getParameter=function(n){return n===37445?'Google Inc.':n===37446?'ANGLE (Generic)':p.call(this,n)}}
})();
""";
}
