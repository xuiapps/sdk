using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Xui.Docs;

// Reference syntax, deliberately not compilable application source: concrete
// methods end in ';'. Keep constants/default arguments, but never executable code.
internal sealed class ApiDeclarations(SemanticModel model, ApiComments comments,
    Func<INamedTypeSymbol, string?>? typeLink = null) : CSharpSyntaxRewriter
{
    internal const string LinkAnnotation = "xui-api-link";
    private static readonly SyntaxToken Semi = SyntaxFactory.Token(SyntaxKind.SemicolonToken);

    internal static bool Visible(ISymbol? symbol) => symbol is not null &&
        symbol.DeclaredAccessibility is Accessibility.Public or Accessibility.Protected or Accessibility.ProtectedOrInternal &&
        (symbol.ContainingType is null || Visible(symbol.ContainingType));

    public override SyntaxNode? Visit(SyntaxNode? node)
    {
        ISymbol? symbol = null;
        if (node is MemberDeclarationSyntax and not BaseNamespaceDeclarationSyntax)
        {
            symbol = node is BaseFieldDeclarationSyntax field
                ? model.GetDeclaredSymbol(field.Declaration.Variables[0]) : model.GetDeclaredSymbol(node);
            if (!Visible(symbol)) return null;
        }
        if (node is AccessorDeclarationSyntax && !Visible(model.GetDeclaredSymbol(node))) return null;
        var result = base.Visit(node);
        if (result is not null && symbol is not null)
        {
            var xml = comments.Get(symbol);
            // Treat the XML as comment text while formatting the C# outline.
            // Otherwise NormalizeWhitespace rewrites XML name attributes as
            // C# assignments (name = "value") and changes documentation layout.
            var trivia = xml is null ? default : SyntaxFactory.TriviaList(
                xml.Nodes().SelectMany(n => n.ToString().ReplaceLineEndings("\n").Split('\n'))
                    .SelectMany(line => new[]
                    {
                        SyntaxFactory.Comment("/// " + line.TrimEnd()),
                        SyntaxFactory.EndOfLine("\n")
                    }));
            result = result.WithLeadingTrivia(trivia);
            result = LinkName(result, symbol);
        }
        return result;
    }

    // Drop implementation comments, inactive #if text and directives as well.
    public override SyntaxTrivia VisitTrivia(SyntaxTrivia trivia) => default;
    // Resolve references against the original semantic tree, before replacing
    // bodies/accessors. Rewritten nodes no longer belong to that tree.
    public override SyntaxNode? VisitIdentifierName(IdentifierNameSyntax node) =>
        LinkType(node, (SimpleNameSyntax)base.VisitIdentifierName(node)!);
    public override SyntaxNode? VisitGenericName(GenericNameSyntax node) =>
        LinkType(node, (SimpleNameSyntax)base.VisitGenericName(node)!);

    private SimpleNameSyntax LinkType(SimpleNameSyntax original, SimpleNameSyntax rewritten)
    {
        if (typeLink is null) return rewritten;
        var symbol = model.GetSymbolInfo(original).Symbol;
        var type = symbol as INamedTypeSymbol ?? (symbol as IAliasSymbol)?.Target as INamedTypeSymbol;
        if (original.Parent is AttributeSyntax && symbol is IMethodSymbol constructor)
            type = constructor.ContainingType;
        var href = type is null ? null : typeLink(type.OriginalDefinition);
        return href is null ? rewritten : rewritten.WithIdentifier(rewritten.Identifier.WithAdditionalAnnotations(
            new SyntaxAnnotation(LinkAnnotation, href)));
    }

    public override SyntaxNode? VisitBlock(BlockSyntax node) => null;
    public override SyntaxNode? VisitArrowExpressionClause(ArrowExpressionClauseSyntax node) => null;
    public override SyntaxNode? VisitConstructorInitializer(ConstructorInitializerSyntax node) => null;
    public override SyntaxNode? VisitEqualsValueClause(EqualsValueClauseSyntax node) =>
        node.Parent is ParameterSyntax or EnumMemberDeclarationSyntax ||
        node.Parent is VariableDeclaratorSyntax variable && model.GetDeclaredSymbol(variable) is IFieldSymbol { IsConst: true }
            ? base.VisitEqualsValueClause(node) : null;
    public override SyntaxNode? VisitMethodDeclaration(MethodDeclarationSyntax node) =>
        ((MethodDeclarationSyntax)base.VisitMethodDeclaration(node)!).WithBody(null).WithExpressionBody(null).WithSemicolonToken(Semi);
    public override SyntaxNode? VisitConstructorDeclaration(ConstructorDeclarationSyntax node) =>
        ((ConstructorDeclarationSyntax)base.VisitConstructorDeclaration(node)!).WithInitializer(null).WithBody(null).WithExpressionBody(null).WithSemicolonToken(Semi);
    public override SyntaxNode? VisitDestructorDeclaration(DestructorDeclarationSyntax node) => null;
    public override SyntaxNode? VisitOperatorDeclaration(OperatorDeclarationSyntax node) =>
        ((OperatorDeclarationSyntax)base.VisitOperatorDeclaration(node)!).WithBody(null).WithExpressionBody(null).WithSemicolonToken(Semi);
    public override SyntaxNode? VisitConversionOperatorDeclaration(ConversionOperatorDeclarationSyntax node) =>
        ((ConversionOperatorDeclarationSyntax)base.VisitConversionOperatorDeclaration(node)!).WithBody(null).WithExpressionBody(null).WithSemicolonToken(Semi);
    public override SyntaxNode? VisitAccessorDeclaration(AccessorDeclarationSyntax node) =>
        ((AccessorDeclarationSyntax)base.VisitAccessorDeclaration(node)!).WithBody(null).WithExpressionBody(null).WithSemicolonToken(Semi).WithoutTrivia();
    public override SyntaxNode? VisitPropertyDeclaration(PropertyDeclarationSyntax node)
    {
        var result = (PropertyDeclarationSyntax)base.VisitPropertyDeclaration(node)!;
        return result.WithAccessorList(result.AccessorList ?? Getter()).WithExpressionBody(null).WithInitializer(null).WithSemicolonToken(default);
    }
    public override SyntaxNode? VisitIndexerDeclaration(IndexerDeclarationSyntax node)
    {
        var result = (IndexerDeclarationSyntax)base.VisitIndexerDeclaration(node)!;
        return result.WithAccessorList(result.AccessorList ?? Getter()).WithExpressionBody(null).WithSemicolonToken(default);
    }
    public override SyntaxNode? VisitVariableDeclarator(VariableDeclaratorSyntax node)
    {
        var symbol = model.GetDeclaredSymbol(node);
        var result = base.VisitVariableDeclarator(node)!;
        return symbol is null ? result : LinkName(result, symbol);
    }
    public override SyntaxNode? VisitPrimaryConstructorBaseType(PrimaryConstructorBaseTypeSyntax node) =>
        SyntaxFactory.SimpleBaseType((TypeSyntax)Visit(node.Type)!);
    private static AccessorListSyntax Getter() => SyntaxFactory.AccessorList(SyntaxFactory.SingletonList(
        SyntaxFactory.AccessorDeclaration(SyntaxKind.GetAccessorDeclaration).WithSemicolonToken(Semi)));

    internal static SyntaxNode LinkName(SyntaxNode node, ISymbol symbol)
    {
        var token = node switch
        {
            BaseTypeDeclarationSyntax type => type.Identifier,
            DelegateDeclarationSyntax type => type.Identifier,
            MethodDeclarationSyntax method => method.Identifier,
            ConstructorDeclarationSyntax constructor => constructor.Identifier,
            PropertyDeclarationSyntax property => property.Identifier,
            IndexerDeclarationSyntax indexer => indexer.ThisKeyword,
            EventDeclarationSyntax @event => @event.Identifier,
            VariableDeclaratorSyntax variable => variable.Identifier,
            EnumMemberDeclarationSyntax member => member.Identifier,
            OperatorDeclarationSyntax op => op.OperatorToken,
            ConversionOperatorDeclarationSyntax op => op.ImplicitOrExplicitKeyword,
            _ => default
        };
        return token.RawKind == 0 ? node : node.ReplaceToken(token,
            token.WithAdditionalAnnotations(new SyntaxAnnotation(LinkAnnotation, "#" + ApiReference.Anchor(symbol))));
    }
}
