using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace KisiselAjanda.Services;

public enum SyntaxTokenKind
{
    Plain,
    Keyword,
    TypeName,
    String,
    Comment,
    Number
}

public record SyntaxToken(string Text, SyntaxTokenKind Kind);

public static class SyntaxHighlighter
{
    public static readonly IReadOnlyList<string> SupportedLanguages = new[]
    {
        "csharp", "python", "javascript", "typescript", "sql", "json", "xml", "bash", "css", "text"
    };

    private static readonly System.Windows.Media.Brush DarkPlainBrush = Freeze("#E6E6E2");
    private static readonly System.Windows.Media.Brush DarkKeywordBrush = Freeze("#C69BF5");
    private static readonly System.Windows.Media.Brush DarkTypeBrush = Freeze("#6FA8DC");
    private static readonly System.Windows.Media.Brush DarkStringBrush = Freeze("#7EC699");
    private static readonly System.Windows.Media.Brush DarkCommentBrush = Freeze("#74746E");
    private static readonly System.Windows.Media.Brush DarkNumberBrush = Freeze("#E2A478");

    private static readonly System.Windows.Media.Brush LightPlainBrush = Freeze("#262624");
    private static readonly System.Windows.Media.Brush LightKeywordBrush = Freeze("#7A3E9D");
    private static readonly System.Windows.Media.Brush LightTypeBrush = Freeze("#245E91");
    private static readonly System.Windows.Media.Brush LightStringBrush = Freeze("#2B7A54");
    private static readonly System.Windows.Media.Brush LightCommentBrush = Freeze("#8B8A84");
    private static readonly System.Windows.Media.Brush LightNumberBrush = Freeze("#B65031");

    private static System.Windows.Media.Brush Freeze(string hex)
    {
        var b = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }

    private static readonly Dictionary<string, HashSet<string>> Keywords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["csharp"] = new(StringComparer.Ordinal)
        {
            "using","namespace","class","struct","record","interface","enum","public","private","protected","internal",
            "static","readonly","const","void","var","new","return","if","else","switch","case","break","continue",
            "for","foreach","in","while","do","try","catch","finally","throw","async","await","true","false","null",
            "string","int","float","double","decimal","bool","long","byte","object","this","base","override","virtual","get","set"
        },
        ["python"] = new(StringComparer.Ordinal)
        {
            "def","class","import","from","as","return","if","elif","else","for","in","while","break","continue",
            "try","except","finally","raise","with","pass","yield","lambda","async","await","and","or","not","is",
            "True","False","None","self","print"
        },
        ["javascript"] = new(StringComparer.Ordinal)
        {
            "const","let","var","function","return","if","else","switch","case","break","continue","for","of","in",
            "while","try","catch","finally","throw","async","await","class","extends","new","import","export","default",
            "from","true","false","null","undefined","this","typeof"
        },
        ["typescript"] = new(StringComparer.Ordinal)
        {
            "const","let","var","function","return","if","else","switch","case","break","continue","for","of","in",
            "while","try","catch","finally","throw","async","await","class","extends","implements","interface","type",
            "enum","new","import","export","default","from","true","false","null","undefined","this","string","number","boolean","void"
        },
        ["sql"] = new(StringComparer.OrdinalIgnoreCase)
        {
            "SELECT","FROM","WHERE","INSERT","INTO","VALUES","UPDATE","SET","DELETE","CREATE","TABLE","VIRTUAL","USING",
            "IF","NOT","EXISTS","PRIMARY","KEY","FOREIGN","REFERENCES","ON","CASCADE","INDEX","ORDER","BY","GROUP",
            "LIMIT","JOIN","LEFT","INNER","AND","OR","AS","NULL","INTEGER","TEXT","REAL","PRAGMA","DROP","ALTER","DISTINCT"
        },
        ["bash"] = new(StringComparer.Ordinal)
        {
            "if","then","else","fi","for","do","done","while","case","esac","function","export","local","echo","cd","ls","git","dotnet","npm"
        },
        ["css"] = new(StringComparer.OrdinalIgnoreCase)
        {
            "display","color","background","margin","padding","border","flex","grid","position","width","height","font","import","media"
        }
    };

    public static List<SyntaxToken> Tokenize(string code, string? language)
    {
        var result = new List<SyntaxToken>();
        if (string.IsNullOrEmpty(code)) return result;

        var lang = (language ?? "text").Trim().ToLowerInvariant();
        if (lang == "text")
        {
            result.Add(new SyntaxToken(code, SyntaxTokenKind.Plain));
            return result;
        }

        string pattern = lang switch
        {
            "python" or "bash" =>
                @"(?<comment>#[^\n]*)|(?<string>""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])*')|(?<number>\b\d+(?:\.\d+)?\b)|(?<word>\b[A-Za-z_][A-Za-z0-9_]*\b)",
            "sql" =>
                @"(?<comment>--[^\n]*|/\*[\s\S]*?\*/)|(?<string>'(?:''|[^'])*')|(?<number>\b\d+(?:\.\d+)?\b)|(?<word>\b[A-Za-z_][A-Za-z0-9_]*\b)",
            "json" =>
                @"(?<key>""(?:\\.|[^""\\])*""\s*(?=:))|(?<string>""(?:\\.|[^""\\])*"")|(?<number>-?\b\d+(?:\.\d+)?\b)|(?<word>\b(?:true|false|null)\b)",
            "xml" or "xaml" or "html" =>
                @"(?<comment><!--[\s\S]*?-->)|(?<string>""[^""]*""|'[^']*')|(?<tag></?[A-Za-z_][A-Za-z0-9_:\.-]*|/?>)|(?<word>\b[A-Za-z_][A-Za-z0-9_:\.-]*(?==))",
            _ =>
                @"(?<comment>//[^\n]*|/\*[\s\S]*?\*/)|(?<string>""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])*')|(?<number>\b\d+(?:\.\d+)?[fFdDmM]?\b)|(?<word>\b[A-Za-z_][A-Za-z0-9_]*\b)"
        };

        Keywords.TryGetValue(lang, out var kwSet);
        var regex = new Regex(pattern, RegexOptions.Compiled);
        int lastIndex = 0;

        foreach (Match m in regex.Matches(code))
        {
            if (m.Index > lastIndex)
            {
                result.Add(new SyntaxToken(code[lastIndex..m.Index], SyntaxTokenKind.Plain));
            }

            SyntaxTokenKind kind = SyntaxTokenKind.Plain;
            if (m.Groups["comment"].Success) kind = SyntaxTokenKind.Comment;
            else if (m.Groups["string"].Success) kind = SyntaxTokenKind.String;
            else if (m.Groups["number"].Success) kind = SyntaxTokenKind.Number;
            else if (m.Groups["key"].Success || m.Groups["tag"].Success) kind = SyntaxTokenKind.TypeName;
            else if (m.Groups["word"].Success)
            {
                var w = m.Value;
                if (lang == "json")
                    kind = SyntaxTokenKind.Keyword;
                else if (lang is "xml" or "xaml" or "html")
                    kind = SyntaxTokenKind.Keyword;
                else if (kwSet != null && kwSet.Contains(w))
                    kind = SyntaxTokenKind.Keyword;
                else if (char.IsUpper(w[0]) && w.Length > 1 && lang is "csharp" or "typescript" or "javascript")
                    kind = SyntaxTokenKind.TypeName;
            }

            result.Add(new SyntaxToken(m.Value, kind));
            lastIndex = m.Index + m.Length;
        }

        if (lastIndex < code.Length)
        {
            result.Add(new SyntaxToken(code[lastIndex..], SyntaxTokenKind.Plain));
        }

        return result;
    }

    public static FlowDocument BuildHighlightedDocument(string code, string? language)
    {
        var doc = new FlowDocument
        {
            PagePadding = new Thickness(0),
            FontFamily = new System.Windows.Media.FontFamily("Cascadia Code, Consolas, Courier New"),
            FontSize = 13,
            LineHeight = 20
        };

        var isLight = ThemeManager.CurrentTheme == KisiselAjanda.Models.AppThemeMode.Light;
        var para = new Paragraph { Margin = new Thickness(0) };
        foreach (var token in Tokenize(code, language))
        {
            var run = new Run(token.Text)
            {
                Foreground = token.Kind switch
                {
                    SyntaxTokenKind.Keyword => isLight ? LightKeywordBrush : DarkKeywordBrush,
                    SyntaxTokenKind.TypeName => isLight ? LightTypeBrush : DarkTypeBrush,
                    SyntaxTokenKind.String => isLight ? LightStringBrush : DarkStringBrush,
                    SyntaxTokenKind.Comment => isLight ? LightCommentBrush : DarkCommentBrush,
                    SyntaxTokenKind.Number => isLight ? LightNumberBrush : DarkNumberBrush,
                    _ => isLight ? LightPlainBrush : DarkPlainBrush
                }
            };
            if (token.Kind == SyntaxTokenKind.Comment)
                run.FontStyle = FontStyles.Italic;
            para.Inlines.Add(run);
        }

        doc.Blocks.Add(para);
        return doc;
    }
}
