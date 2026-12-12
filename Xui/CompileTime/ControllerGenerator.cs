using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Xui.CompileTime;

[Generator]
public sealed class ControllerGenerator : IIncrementalGenerator
{
    internal const string Namespace = "Xui.ToolKit.UI.Controllers.";
    internal static readonly DiagnosticDescriptor Invalid = new("XUI2001", "Invalid controller declaration",
        "{0}", "Xui.Controllers", DiagnosticSeverity.Error, true);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var controllers = context.SyntaxProvider.CreateSyntaxProvider(
            (node, _) => node is ClassDeclarationSyntax { BaseList: not null },
            (ctx, _) => (Declaration: (ClassDeclarationSyntax)ctx.Node, ctx.SemanticModel));
        context.RegisterSourceOutput(controllers, (output, item) =>
        {
            var type = item.SemanticModel.GetDeclaredSymbol(item.Declaration);
            if (type == null || !Derives(type.BaseType, Namespace + "ViewController")) return;
            var first = type.DeclaringSyntaxReferences.Select(r => r.GetSyntax()).OfType<ClassDeclarationSyntax>()
                .First(d => d.BaseList != null);
            if (first.SyntaxTree != item.Declaration.SyntaxTree || first.Span != item.Declaration.Span) return;
            Generate(output, item.Declaration, type, item.SemanticModel.Compilation);
        });
    }

    internal static bool Derives(ITypeSymbol? type, string name)
    {
        for (; type != null; type = type.BaseType)
            if (type.ToDisplayString() == name) return true;
        return false;
    }

    private static bool Has(ISymbol member, string attribute) =>
        member.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == Namespace + attribute + "Attribute");

    private static void Generate(SourceProductionContext output, ClassDeclarationSyntax decl, INamedTypeSymbol type, Compilation compilation)
    {
        void Error(ISymbol s, string message) => output.ReportDiagnostic(Diagnostic.Create(Invalid, s.Locations.First(), message));
        var imports = type.GetMembers().Where(m => Has(m, "Import")).OfType<IPropertySymbol>().ToArray();
        var exports = type.GetMembers().Where(m => Has(m, "Export")).ToArray();
        var template = type.GetMembers("Template").OfType<IMethodSymbol>().FirstOrDefault(m => m.IsOverride && !m.IsAbstract && m.Parameters.Length == 0);
        bool manual = type.AllInterfaces.Any(i => i.ToDisplayString() == Namespace + "IControllerViewUpdate");
        if (imports.Length + exports.Length == 0 && (template == null || manual && !Has(template, "AutoRebind"))) return;
        if (!decl.Modifiers.Any(SyntaxKind.PartialKeyword) || type.ContainingType != null || type.Arity != 0)
        {
            Error(type, "Declare generated controllers as top-level, non-generic partial classes.");
            return;
        }

        var body = new StringBuilder();
        if (imports.Length != 0)
        {
            body.AppendLine("protected override void BindImports(bool attached) { base.BindImports(attached);");
            foreach (var p in imports)
            {
                if (!p.Type.IsReferenceType || p.SetMethod == null || p.SetMethod.IsInitOnly || p.IsStatic || p.IsIndexer)
                {
                    Error(p, "An import requires a writable instance property of reference type.");
                    return;
                }
                string t = p.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                string missing = p.NullableAnnotation == NullableAnnotation.Annotated ? "" :
                    $" ?? throw new global::System.InvalidOperationException(\"Missing imported service {t}.\")";
                body.AppendLine($"this.@{p.Name} = attached ? ({t}?)GetImportedService(typeof({t})){missing} : default!;");
            }
            body.AppendLine("}");
        }
        if (exports.Length != 0)
        {
            body.AppendLine("protected override object? GetExportedService(global::System.Type type) {");
            var seen = new HashSet<string>();
            foreach (var export in exports)
            {
                var memberType = export is IFieldSymbol f ? f.Type : ((IPropertySymbol)export).Type;
                string t = memberType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                if (export.IsStatic || export is IPropertySymbol { GetMethod: null } or IPropertySymbol { IsIndexer: true } || !seen.Add(t))
                {
                    Error(export, "Exports require readable instance members with unique declared types.");
                    return;
                }
                body.AppendLine($"if (type == typeof({t})) return this.@{export.Name};");
            }
            body.AppendLine("return base.GetExportedService(type); }");
        }

        bool auto = template != null && Has(template, "AutoRebind");
        string usings = "";
        if ((!manual || auto) && template?.DeclaringSyntaxReferences.First().GetSyntax() is MethodDeclarationSyntax method)
        {
            var rewriter = new TemplateRewriter(compilation.GetSemanticModel(method.SyntaxTree), auto, output);
            var syntax = (SyntaxNode?)method.Body ?? method.ExpressionBody!.Expression;
            string rewritten = rewriter.Visit(syntax)!.NormalizeWhitespace().ToFullString();
            usings = string.Join("\n", method.Ancestors().Reverse().SelectMany(n => n switch
            {
                CompilationUnitSyntax unit => unit.Usings.AsEnumerable(),
                BaseNamespaceDeclarationSyntax ns => ns.Usings.AsEnumerable(),
                _ => Enumerable.Empty<UsingDirectiveSyntax>()
            }).Where(u => u.GlobalKeyword.IsKind(SyntaxKind.None)).Select(u => u.WithoutTrivia().ToString()).Distinct());
            body.Append("protected override global::Xui.Core.UI.View BuildTemplate() ");
            body.AppendLine(method.Body != null ? rewritten : "=> " + rewritten + ";");
            if (auto)
                body.AppendLine("global::Xui.Core.UI.View global::Xui.ToolKit.UI.Controllers.IControllerViewUpdate.Rebind(global::Xui.Core.UI.View? root) => ReconcileTemplate(BuildTemplate);");
        }
        string nsDecl = type.ContainingNamespace.IsGlobalNamespace ? "" : $"namespace {type.ContainingNamespace};";
        string contract = auto ? " : global::Xui.ToolKit.UI.Controllers.IControllerViewUpdate" : "";
        output.AddSource(type.ToDisplayString() + ".Controller.g.cs",
            $"#nullable enable\n{usings}\n{nsDecl}\npartial class @{type.Name}{contract} {{\n{body}\n}}");
    }
}
