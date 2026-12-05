using System.Net;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;

namespace Xui.Docs;

internal sealed class ApiComments(Compilation compilation)
{
    internal XElement? Get(ISymbol symbol) => Get(symbol, new HashSet<ISymbol>(SymbolEqualityComparer.Default));

    private XElement? Get(ISymbol symbol, HashSet<ISymbol> visited)
    {
        if (!visited.Add(symbol)) return null;
        var text = symbol.GetDocumentationCommentXml(expandIncludes: true);
        if (string.IsNullOrWhiteSpace(text)) return null;
        XElement xml;
        try { xml = XElement.Parse(RemoveCompilerIndentation(text)); }
        catch (System.Xml.XmlException error) { throw new InvalidDataException($"Invalid XML docs on {symbol}: {error.Message}", error); }
        foreach (var inherit in xml.Descendants("inheritdoc").ToArray())
        {
            var cref = (string?)inherit.Attribute("cref");
            var target = cref is not null ? DocumentationCommentId.GetFirstSymbolForDeclarationId(cref, compilation) : Inherited(symbol);
            var inherited = target is null ? null : Get(target, visited);
            if (inherited is null) { inherit.Remove(); continue; }
            // Root inheritdoc fills missing sections; inline inheritdoc fills its containing section.
            if (inherit.Parent == xml)
                inherit.ReplaceWith(inherited.Elements().Where(e => !xml.Elements(e.Name).Any(x =>
                    (string?)x.Attribute("name") == (string?)e.Attribute("name"))));
            else inherit.ReplaceWith(inherited.Element(inherit.Parent!.Name)?.Nodes());
        }
        return xml;
    }

    private static string RemoveCompilerIndentation(string text)
    {
        // Roslyn indents the whole contents of <member>. XElement preserves that
        // padding in mixed text, even after the surrounding <member> is removed.
        // Remove only the shared margin, keeping relative indentation in <code>.
        var lines = text.Trim().ReplaceLineEndings("\n").Split('\n');
        if (lines.Length < 3) return text;
        var body = lines[1..^1];
        var margin = body.Where(line => !string.IsNullOrWhiteSpace(line))
            .Select(line => line.Length - line.TrimStart().Length).DefaultIfEmpty(0).Min();
        for (var i = 1; i < lines.Length - 1; i++)
            lines[i] = lines[i][Math.Min(margin, lines[i].Length)..];
        return string.Join("\n", lines);
    }

    private static ISymbol? Inherited(ISymbol symbol)
    {
        ISymbol? target = symbol switch
        {
            IMethodSymbol m => m.OverriddenMethod ?? m.ExplicitInterfaceImplementations.FirstOrDefault(),
            IPropertySymbol p => p.OverriddenProperty ?? p.ExplicitInterfaceImplementations.FirstOrDefault(),
            IEventSymbol e => e.OverriddenEvent ?? e.ExplicitInterfaceImplementations.FirstOrDefault(),
            INamedTypeSymbol t => t.BaseType,
            _ => null
        };
        if (target is not null) return target;
        foreach (var contract in symbol.ContainingType?.AllInterfaces ?? [])
            foreach (var member in contract.GetMembers())
                if (SymbolEqualityComparer.Default.Equals(symbol.ContainingType!.FindImplementationForInterfaceMember(member), symbol))
                    return member;
        return null;
    }

    internal string Markdown(ISymbol symbol, Func<string, string?> link)
    {
        var xml = Get(symbol);
        if (xml is null) return "";
        return string.Join("\n\n", xml.Elements().Select(element => element.Name.LocalName switch
        {
            "summary" or "remarks" => Nodes(element, link),
            "param" or "typeparam" => $"- **`{element.Attribute("name")?.Value}`** — {Nodes(element, link)}",
            "returns" => "**Returns:** " + Nodes(element, link),
            "value" => "**Value:** " + Nodes(element, link),
            "exception" => "**Throws** " + Reference(element, link) + ": " + Nodes(element, link),
            "example" => "**Example**\n\n" + Nodes(element, link),
            "seealso" => "See also " + Reference(element, link),
            _ => Nodes(element, link)
        }).Where(s => s.Length > 0));
    }

    private static string Nodes(XElement element, Func<string, string?> link) => string.Concat(element.Nodes().Select(node => node switch
    {
        XText text => WebUtility.HtmlEncode(Regex.Replace(text.Value, @"\s+", " ")),
        XElement e => e.Name.LocalName switch
        {
            "see" or "seealso" => Reference(e, link),
            "paramref" or "typeparamref" => "`" + e.Attribute("name")?.Value + "`",
            "c" => "`" + e.Value.Trim() + "`",
            "code" => "\n\n```csharp\n" + e.Value.Trim() + "\n```\n\n",
            "para" => "\n\n" + Nodes(e, link) + "\n\n",
            "br" => "\n\n",
            "b" or "strong" => "**" + Nodes(e, link) + "**",
            "i" or "em" => "*" + Nodes(e, link) + "*",
            "list" => "\n\n" + string.Join("\n", e.Elements("item").Select(i => "- " + Nodes(i, link))) + "\n\n",
            "term" => "**" + Nodes(e, link) + "** — ",
            _ => Nodes(e, link)
        },
        _ => ""
    })).Trim();

    private static string Reference(XElement element, Func<string, string?> link)
    {
        var cref = (string?)element.Attribute("cref");
        var label = element.Value.Length > 0 ? element.Value : (string?)element.Attribute("langword") ??
            (cref is { Length: > 2 } ? cref[2..] : (string?)element.Attribute("href") ?? "reference");
        var url = cref is null ? (string?)element.Attribute("href") : link(cref);
        // XML comments are source content, but only publish safe external links.
        if (url is not null && Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is not ("http" or "https")) url = null;
        return url is null ? $"`{label}`" : $"[`{label}`]({url})";
    }
}
