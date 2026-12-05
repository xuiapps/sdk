using System.Net;
using System.Text;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Xui.Docs;

internal static class CSharpHighlighting
{
    internal sealed record Link(int Start, int Length, string Href);
    internal sealed record Snippet(string Code, Link[] Links, int Start);

    internal static string Render(string code, Link[]? links = null)
    {
        var root = CSharpSyntaxTree.ParseText(code, new CSharpParseOptions(LanguageVersion.Preview)).GetRoot();
        var destinations = (links ?? []).ToDictionary(link => (link.Start, link.Length));
        var spans = root.DescendantTokens().Where(token => token.Span.Length > 0)
            .Select(token => (token.Span.Start, token.Span.Length, Style(token)))
            .Concat(root.DescendantTrivia().Where(trivia => trivia.IsKind(SyntaxKind.SingleLineCommentTrivia) ||
                trivia.IsKind(SyntaxKind.MultiLineCommentTrivia) || trivia.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia) ||
                trivia.IsKind(SyntaxKind.MultiLineDocumentationCommentTrivia) || trivia.IsDirective)
                .Select(trivia => (trivia.Span.Start, trivia.Span.Length, (string?)(trivia.IsDirective ? "directive" : "comment"))))
            .OrderBy(span => span.Start);
        var html = new StringBuilder();
        var position = 0;
        foreach (var (start, length, style) in spans)
        {
            if (start < position) continue;
            html.Append(WebUtility.HtmlEncode(code[position..start]));
            var text = WebUtility.HtmlEncode(code.Substring(start, length));
            if (destinations.TryGetValue((start, length), out var link))
                html.Append($"<a class=\"cs-link cs-{style ?? "member"}\" href=\"{WebUtility.HtmlEncode(link.Href)}\">{text}</a>");
            else if (style is not null)
                html.Append($"<span class=\"cs-{style}\">{text}</span>");
            else html.Append(text);
            position = start + length;
        }
        return html.Append(WebUtility.HtmlEncode(code[position..])).ToString();
    }

    private static string? Style(SyntaxToken token)
    {
        if (token.IsKind(SyntaxKind.NumericLiteralToken)) return "number";
        if (token.IsKind(SyntaxKind.CharacterLiteralToken) || token.Kind().ToString().Contains("String", StringComparison.Ordinal)) return "string";
        if (token.Parent is BaseTypeDeclarationSyntax type && token == type.Identifier ||
            token.Parent is DelegateDeclarationSyntax d && token == d.Identifier) return "type";
        if (token.Parent is MethodDeclarationSyntax method && token == method.Identifier ||
            token.Parent is ConstructorDeclarationSyntax constructor && token == constructor.Identifier ||
            token.Parent is PropertyDeclarationSyntax property && token == property.Identifier ||
            token.Parent is EventDeclarationSyntax @event && token == @event.Identifier ||
            token.Parent is EnumMemberDeclarationSyntax member && token == member.Identifier) return "member";
        if (token.Parent is TypeParameterSyntax) return "type-parameter";
        if (token.Parent is ParameterSyntax parameter && token == parameter.Identifier) return "parameter";
        if (SyntaxFacts.IsKeywordKind(token.Kind())) return token.Kind() is SyntaxKind.PublicKeyword or SyntaxKind.ProtectedKeyword or
            SyntaxKind.InternalKeyword or SyntaxKind.PrivateKeyword or SyntaxKind.VirtualKeyword or SyntaxKind.OverrideKeyword or
            SyntaxKind.AbstractKeyword or SyntaxKind.StaticKeyword or SyntaxKind.ReadOnlyKeyword or SyntaxKind.SealedKeyword ? "modifier" : "keyword";
        if (!token.IsKind(SyntaxKind.IdentifierToken)) return "punctuation";
        if (token.Parent is IdentifierNameSyntax { IsVar: true }) return "keyword";
        var node = token.Parent;
        while (node?.Parent is QualifiedNameSyntax or AliasQualifiedNameSyntax or GenericNameSyntax or NullableTypeSyntax or ArrayTypeSyntax or PointerTypeSyntax or RefTypeSyntax)
            node = node.Parent;
        if (node?.Parent is TypeArgumentListSyntax or BaseTypeSyntax or TypeConstraintSyntax ||
            node?.Parent is VariableDeclarationSyntax v && node == v.Type ||
            node?.Parent is ParameterSyntax p && node == p.Type ||
            node?.Parent is MethodDeclarationSyntax m && node == m.ReturnType ||
            node?.Parent is PropertyDeclarationSyntax prop && node == prop.Type ||
            node?.Parent is ObjectCreationExpressionSyntax creation && node == creation.Type ||
            node?.Parent is TypeOfExpressionSyntax) return "type";
        if (token.Parent?.Parent is InvocationExpressionSyntax or MemberAccessExpressionSyntax) return "member";
        return null;
    }

    internal sealed class Renderer(Snippet[]? snippets) : CodeBlockRenderer
    {
        // Source offsets distinguish identical signatures on different types and
        // keep examples from accidentally consuming a declaration's link metadata.
        private readonly Dictionary<int, Snippet> declarations = (snippets ?? []).ToDictionary(snippet => snippet.Start);

        protected override void Write(HtmlRenderer renderer, CodeBlock block)
        {
            if (block is not FencedCodeBlock { Info: "csharp" or "cs" or "c#" }) { base.Write(renderer, block); return; }
            var code = block.Lines.ToString().ReplaceLineEndings("\n");
            declarations.TryGetValue(block.Span.Start, out var snippet);
            var targets = snippet?.Links;
            if (snippet is not null && code.TrimEnd('\r', '\n') != snippet.Code)
                throw new InvalidDataException("API snippet text does not match its declaration links.");
            renderer.Write("<pre class=\"csharp-code\"><code class=\"language-csharp\">")
                .Write(Render(code, targets)).Write("</code></pre>\n");
        }
    }
}
