using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Marevo.Core;

/// <summary>
/// Idiomas. O programa é escrito em português e a tradução entra num ponto só: todo texto que a janela vai
/// mostrar passa por <see cref="T"/>. O dicionário é Assets/idiomas.tsv (português e os outros, separados por tab);
/// {0}, {1}… marcam os pedaços que mudam.
/// </summary>
public static class Loc
{
    /// <summary>Na ordem das colunas do dicionário.</summary>
    public static readonly (string Code, string Name)[] Languages =
    {
        ("pt", "Português"), ("en", "English"), ("es", "Español"), ("fr", "Français"),
        ("de", "Deutsch"), ("it", "Italiano"), ("zh", "简体中文"),
    };

    public static string Current { get; private set; } = "pt";

    /// <summary>Formato de números e datas do idioma escolhido.</summary>
    public static CultureInfo Culture => CultureInfo.GetCultureInfo(Current switch { "pt" => "pt-BR", "zh" => "zh-CN", "en" => "en-US", "es" => "es-ES", "fr" => "fr-FR", "de" => "de-DE", _ => "it-IT" });

    /// <summary>Frase montada: traduz o modelo e só então coloca os pedaços.</summary>
    public static string F(string template, params object[] pieces) => string.Format(T(template), pieces);

    static readonly Dictionary<string, string> exact = new();
    static readonly List<(Regex Match, string Into)> patterns = new();
    static readonly Dictionary<string, string> seen = new();

    /// <summary>"auto" segue o Windows; um idioma que não temos vira inglês.</summary>
    public static string Pick(string chosen)
    {
        var code = chosen is null or "" or "auto" ? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName : chosen;
        return Languages.Any(l => l.Code == code) ? code : "en";
    }

    /// <summary>Antes de criar qualquer janela.</summary>
    public static void Start(string chosen, string table)
    {
        Current = Pick(chosen);
        var column = Array.FindIndex(Languages, l => l.Code == Current);
        if (column <= 0 || table == null) return;
        foreach (var line in table.Split('\n'))
        {
            var cells = line.TrimEnd('\r').Split('\t');
            if (cells.Length <= column || cells[column].Length == 0) continue;
            string from = Unescape(cells[0]), into = Unescape(cells[column]);
            // Começos e finais de frase ("Pesquisar no ", " nesta página") completam-se com o resto.
            if (from.Length >= 8 && from.EndsWith(" ", StringComparison.Ordinal)) (from, into) = (from + "{0}", into.TrimEnd() + " {0}");
            else if (from.Length >= 8 && from.StartsWith(" ", StringComparison.Ordinal)) (from, into) = ("{0}" + from, "{0} " + into.TrimStart());
            exact[from] = into; // o próprio modelo também é achado por F
            if (!from.Contains("{0}")) continue;
            var pieces = Regex.Split(from, @"\{(\d)\}");
            if (pieces.Where((_, i) => i % 2 == 0).Sum(p => p.Trim().Length) < 2) continue;
            var regex = "^" + string.Concat(pieces.Select((p, i) => i % 2 == 0 ? Regex.Escape(p) : $"(?<a{p}>.*?)")) + "$";
            patterns.Add((new Regex(regex, RegexOptions.Singleline), into));
        }
        // O padrão com mais texto fixo vale primeiro.
        patterns.Sort((a, b) => b.Match.ToString().Length.CompareTo(a.Match.ToString().Length));
        Hook(TextBlock.TextProperty, typeof(TextBlock));
        Hook(MenuItem.HeaderProperty, typeof(MenuItem)); // o nome que o leitor de tela fala
        Hook(Window.TitleProperty, typeof(Window));
        Hook(AutomationProperties.NameProperty, typeof(UIElement));
        Hook(FrameworkElement.ToolTipProperty, typeof(FrameworkElement));
    }

    static string Unescape(string s) => s.Replace("\\n", "\n").Replace("\\r", "\r");

    public static string T(string text)
    {
        if (text == null || text.Length < 2 || Current == "pt") return text;
        if (exact.TryGetValue(text, out var found)) return found;
        if (seen.TryGetValue(text, out found)) return found;
        found = text;
        foreach (var (match, into) in patterns)
        {
            var m = match.Match(text);
            if (!m.Success) continue;
            found = Regex.Replace(into, @"\{(\d)\}", h => T(m.Groups["a" + h.Groups[1].Value].Value));
            break;
        }
        if (seen.Count > 4000) seen.Clear(); // números do monitor mudam o tempo todo
        return seen[text] = found;
    }

    /// <summary>Traduz na hora em que o texto é posto na propriedade. O WPF não oferece um jeito público de fazer isto.</summary>
    static void Hook(DependencyProperty property, Type type)
    {
        var metadata = property.GetMetadata(type);
        var field = typeof(PropertyMetadata).GetField("_coerceValueCallback", BindingFlags.Instance | BindingFlags.NonPublic);
        if (field == null) return; // fica em português
        var before = (CoerceValueCallback)field.GetValue(metadata);
        field.SetValue(metadata, new CoerceValueCallback((d, value) =>
        {
            if (value is string s) value = T(s);
            return before == null ? value : before(d, value);
        }));
    }

    public static string Table(string path) => File.Exists(path) ? File.ReadAllText(path) : null;
}
