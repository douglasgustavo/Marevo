using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using Marevo.Core;

namespace Marevo;

public partial class BrowserWindow
{
    /// <summary>
    /// Como no Chrome, soltar algo no botão de nova aba abre o que foi solto: arquivos, links e imagens direto;
    /// texto vira pesquisa na ferramenta escolhida.
    /// </summary>
    void AcceptDrop(FrameworkElement button)
    {
        button.AllowDrop = true;
        button.DragOver += (_, e) =>
        {
            e.Effects = Dropped(e.Data).Count == 0 ? DragDropEffects.None
                : e.AllowedEffects.HasFlag(DragDropEffects.Copy) ? DragDropEffects.Copy : e.AllowedEffects.HasFlag(DragDropEffects.Link) ? DragDropEffects.Link : DragDropEffects.Move;
            e.Handled = true;
        };
        button.Drop += (_, e) =>
        {
            e.Handled = true;
            var targets = Dropped(e.Data);
            // Fora do arrasto: a origem (outra página) fica presa enquanto o evento não termina.
            Dispatcher.BeginInvoke(() => { foreach (var t in targets) NewTab(t); Activate(); });
        };
    }

    static List<string> Dropped(IDataObject data)
    {
        var found = new List<string>();
        try
        {
            if (data.GetData(DataFormats.FileDrop) is string[] files && files.All(f => File.Exists(f)))
                return files.Take(10).Select(f => new Uri(f).AbsoluteUri).ToList();
            // Imagem solta sozinha: abre a imagem, mesmo que ela seja também um link.
            if (data.GetData(DataFormats.Html) is string html)
            {
                var start = html.IndexOf("<!--StartFragment-->", StringComparison.Ordinal);
                var end = html.IndexOf("<!--EndFragment-->", StringComparison.Ordinal);
                var fragment = start >= 0 && end > start ? html[(start + 20)..end].Trim() : "";
                var image = Regex.Match(fragment, "^<img\\b[^>]*?\\ssrc=\"([^\"]+)\"[^>]*>$", RegexOptions.IgnoreCase);
                if (image.Success && Openable(System.Net.WebUtility.HtmlDecode(image.Groups[1].Value)) is { } src) return new() { src };
            }
            if (data.GetData("UniformResourceLocatorW") is MemoryStream link
                && Openable(Encoding.Unicode.GetString(link.ToArray()).Split('\0')[0]) is { } url) return new() { url };
            if (data.GetData(DataFormats.UnicodeText) is string text)
            {
                text = Regex.Replace(text, @"\s+", " ").Trim();
                if (text.Length > 0) found.Add(Engine.Resolve(text.Length > 2000 ? text[..2000] : text));
            }
        }
        catch (Exception ex) { Data.Log(ex); }
        return found;
    }

    /// <summary>Só endereços que abrem uma página: nada de "javascript:" vindo de fora.</summary>
    static string Openable(string url) =>
        url.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase)
        || Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" or "file" ? url : null;
}
