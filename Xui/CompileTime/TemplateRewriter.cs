using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace Xui.CompileTime;

internal sealed class TemplateRewriter(SemanticModel model, bool auto, SourceProductionContext output) : CSharpSyntaxRewriter
{
    private void Error(SyntaxNode node, string message) =>
        output.ReportDiagnostic(Diagnostic.Create(ControllerGenerator.Invalid, node.GetLocation(), message));

    private string Rewrite(ExpressionSyntax expression) => Visit(expression)!.NormalizeWhitespace().ToFullString();

    // A following property access records its specific name on this receiver.
    // A value handed to a child or an opaque method may expose any property.
    private string TrackResult(ExpressionSyntax expression)
    {
        if (expression.Parent is MemberAccessExpressionSyntax access && access.Expression == expression &&
            model.GetSymbolInfo(access).Symbol is IPropertySymbol) return "ObserveCollection";
        if (expression.Parent is ConditionalAccessExpressionSyntax conditional && conditional.Expression == expression)
            return "ObserveCollection";
        return "Observe";
    }

    public override SyntaxNode? VisitConditionalAccessExpression(ConditionalAccessExpressionSyntax node)
    {
        if (node.WhenNotNull is MemberBindingExpressionSyntax binding &&
            model.GetSymbolInfo(binding).Symbol is IPropertySymbol property)
        {
            return ParseExpression($"{TrackResult(node)}(Observe({Rewrite(node.Expression)}, \"{property.Name}\")?.{binding.Name})");
        }
        Error(node, "Split a conditional access chain into individual property reads to track its dependencies.");
        return node;
    }

    public override SyntaxNode? VisitMemberAccessExpression(MemberAccessExpressionSyntax node)
    {
        if (model.GetSymbolInfo(node).Symbol is not IPropertySymbol { IsStatic: false } property ||
            node.Parent is AssignmentExpressionSyntax a && a.Left == node ||
            node.Expression is BaseExpressionSyntax || model.GetTypeInfo(node.Expression).Type?.IsReferenceType != true)
            return base.VisitMemberAccessExpression(node);
        return ParseExpression($"{TrackResult(node)}(Observe({Rewrite(node.Expression)}, \"{property.Name}\").{node.Name})");
    }

    public override SyntaxNode? VisitIdentifierName(IdentifierNameSyntax node)
    {
        if (node.Parent is MemberAccessExpressionSyntax m && m.Name == node ||
            node.Parent is AssignmentExpressionSyntax a && a.Left == node ||
            model.GetSymbolInfo(node).Symbol is not IPropertySymbol { IsStatic: false } ||
            node.Parent is MemberBindingExpressionSyntax)
            return base.VisitIdentifierName(node);
        return ParseExpression($"{TrackResult(node)}(this.{node.Identifier.Text})");
    }

    public override SyntaxNode? VisitInvocationExpression(InvocationExpressionSyntax node)
    {
        if (node.Expression is IdentifierNameSyntax id && id.Identifier.Text == "nameof") return node;
        if (auto && model.GetSymbolInfo(node).Symbol is IMethodSymbol method &&
            ControllerGenerator.Derives(method.ContainingType, "Xui.Core.UI.ViewCollection") &&
            method.Name is "Add" or "Remove" or "Move" or "Clear")
            Error(node, "Use a Content collection expression for keyed children in an automatic template.");
        return base.VisitInvocationExpression(node);
    }

    public override SyntaxNode? VisitImplicitObjectCreationExpression(ImplicitObjectCreationExpressionSyntax node) =>
        RewriteView(node) ?? base.VisitImplicitObjectCreationExpression(node);

    public override SyntaxNode? VisitObjectCreationExpression(ObjectCreationExpressionSyntax node) =>
        RewriteView(node) ?? base.VisitObjectCreationExpression(node);

    private ExpressionSyntax? RewriteView(BaseObjectCreationExpressionSyntax node)
    {
        var type = model.GetTypeInfo(node).Type;
        if (!auto || !ControllerGenerator.Derives(type, "Xui.Core.UI.View")) return null;
        if (node.ArgumentList?.Arguments.Count > 0)
        {
            Error(node, "Automatic view construction requires a parameterless constructor. Bind inputs with properties.");
            return null;
        }
        var site = node.SpanStart;
        string view = "__view" + site;
        string key = "null";
        var setters = new StringBuilder();
        foreach (var initializer in node.Initializer?.Expressions ?? default)
        {
            if (initializer is not AssignmentExpressionSyntax assignment)
            {
                Error(initializer, "Use property assignments in an automatic view initializer.");
                continue;
            }
            if (assignment.Left is ImplicitElementAccessSyntax index && index.ArgumentList.Arguments.ToString() == "Key")
            {
                key = Rewrite(assignment.Right);
                continue;
            }
            if (model.GetSymbolInfo(assignment.Left).Symbol is not IPropertySymbol property)
            {
                Error(assignment.Left, "Expected a writable view property or [Key].");
                continue;
            }
            // Event callbacks execute outside the update pass. Keep their original receiver and captures.
            string value = property.Type.TypeKind == TypeKind.Delegate && assignment.Right is AnonymousFunctionExpressionSyntax
                ? assignment.Right.NormalizeWhitespace().ToFullString()
                : Rewrite(assignment.Right);
            if (property.Name == "Content" && property.ContainingType.ToDisplayString() == "Xui.Core.UI.ViewCollection")
                setters.AppendLine($"BindChildren({view}, {value});");
            else if (property.SetMethod == null || property.SetMethod.IsInitOnly || property.Type.IsRefLikeType)
                Error(assignment.Left, "This property cannot be rebound after construction.");
            else
            {
                string t = property.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat
                    .WithMiscellaneousOptions(SymbolDisplayFormat.FullyQualifiedFormat.MiscellaneousOptions |
                        SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier));
                setters.AppendLine($"BindValue<{t}>({assignment.SpanStart}, {value}, __value => {view}.@{property.Name} = __value);");
            }
        }
        if (key == "null" && node.Ancestors().TakeWhile(a => a is not BaseObjectCreationExpressionSyntax)
            .Any(a => a is LambdaExpressionSyntax or ForEachStatementSyntax or ForStatementSyntax))
            Error(node, "Supply [Key] = itemIdentity for a repeated view.");
        return ParseExpression($"BindNode({site}, {key}, static () => new {type!.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}(), {view} => {{ {setters} }})");
    }
}
