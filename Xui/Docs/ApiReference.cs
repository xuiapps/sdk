using System.Runtime.CompilerServices;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Build.Locator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.MSBuild;

namespace Xui.Docs;

internal static class ApiReference
{
    private static readonly SymbolDisplayFormat TypeNameFormat = new(
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypes,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers | SymbolDisplayMiscellaneousOptions.UseSpecialTypes);

    internal static async Task WriteSiteAsync(string output)
    {
        // Register before entering a method whose JIT can load MSBuild assemblies.
        if (!MSBuildLocator.IsRegistered) MSBuildLocator.RegisterDefaults();
        var staging = Path.Combine(Path.GetTempPath(), "xui-api-" + Guid.NewGuid().ToString("N"));
        try
        {
            await GenerateAsync(staging);
            // Replace the previous generated API (including old DocFX files).
            var api = Path.Combine(output, "api");
            if (Directory.Exists(api)) Directory.Delete(api, recursive: true);
            await SitePages.WriteAsync(output, apiContent: staging);
        }
        finally { if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true); }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task GenerateAsync(string staging)
    {
        var root = FindRepository();
        var paths = JsonSerializer.Deserialize<string[]>(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "api-projects.json")))!;
        if (paths.Length == 0) throw new InvalidDataException("api-projects.json needs at least one project.");
        using var workspace = MSBuildWorkspace.Create(await WorkspacePropertiesAsync());
        var groups = new List<SitePages.NavigationGroup>();
        var overview = new StringBuilder("# API reference\n\nPublic and protected APIs, generated from the project sources and XML documentation.\n\nXui optimizes for humans and robots alike.\n\nEach C# download below contains the complete assembly declarations. Each assembly also provides smaller C# outline files for individual namespaces, so you can read just the part you need. Implementation bodies and private/internal declarations are omitted. These files are reference outlines, not compilable application source. Line counts include XML comments and blank lines.\n\n## Assemblies\n\n");
        var assemblies = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var analyzed = new List<(string Path, Compilation Compilation)>();
        foreach (var path in paths)
        {
            Console.WriteLine($"Reading API: {path}");
            var projectPath = Path.GetFullPath(Path.Combine(root, path));
            // MSBuildWorkspace is a design-time reader, not a package restore.
            // Restore first so `pages` also works in a fresh checkout.
            var restore = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
            {
                WorkingDirectory = root,
                UseShellExecute = false
            };
            foreach (var argument in new[] { "restore", projectPath, "-p:Configuration=Release", "--verbosity", "quiet" })
                restore.ArgumentList.Add(argument);
            using (var process = Process.Start(restore) ?? throw new InvalidOperationException("Could not start API project restore."))
            {
                await process.WaitForExitAsync();
                if (process.ExitCode != 0) throw new InvalidOperationException($"API restore failed for {path} (exit code {process.ExitCode}).");
            }
            var project = workspace.CurrentSolution.Projects.FirstOrDefault(p => p.FilePath == projectPath)
                ?? await workspace.OpenProjectAsync(projectPath);
            var compilation = await project.GetCompilationAsync() ?? throw new InvalidOperationException($"No compilation for {path}.");
            var failures = workspace.Diagnostics.Where(d => d.Kind == WorkspaceDiagnosticKind.Failure).Select(d => d.Message)
                .Concat(compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString())).ToArray();
            if (failures.Length > 0) throw new InvalidOperationException("API project could not be analyzed:\n" + string.Join("\n", failures.Take(20)));
            var name = compilation.AssemblyName!;
            var slug = Slug(name);
            if (!assemblies.Add(slug)) throw new InvalidDataException($"Duplicate assembly URL: {name}");
            analyzed.Add((path, compilation));
        }
        // Build the complete catalog first so links also reach assemblies that
        // occur later in api-projects.json, and never point at unexported types.
        var typeLinks = TypeLinks(analyzed.Select(item => item.Compilation));
        foreach (var (path, compilation) in analyzed)
        {
            var name = compilation.AssemblyName!;
            var slug = Slug(name);
            var pages = await ExportAsync(compilation, Path.Combine(staging, "api", slug), typeLinks);
            groups.Add(new(name, pages.Select(p => p with { File = slug + "/" + p.File }).ToArray(), slug + "/index.md", Category(path)));
            var lines = LinesOfCode(await File.ReadAllTextAsync(Path.Combine(staging, "api", slug, "index.cs")));
            overview.AppendLine($"- [{name}]({slug}/index.md) — {pages.Length - 1} namespaces. [C# declarations · {lines} LoC]({slug}/index.cs)");
        }
        Directory.CreateDirectory(Path.Combine(staging, "api"));
        await File.WriteAllTextAsync(Path.Combine(staging, "api/index.md"), overview.ToString());
        groups.Insert(0, new("API Reference", [new("index.md", "API Reference", "Xui API reference")]));
        await File.WriteAllTextAsync(Path.Combine(staging, "api/navigation.json"), JsonSerializer.Serialize(groups));
    }

    internal static string Category(string project)
    {
        var folders = project.Replace('\\', '/').Split('/');
        if (folders.Length < 3) throw new InvalidDataException($"Expected an Xui project path: {project}");
        return folders[1] == "Runtime" && folders[2] is "Test" or "E2E" ? "Tests" : folders[1];
    }

    private static async Task<Dictionary<string, string>> WorkspacePropertiesAsync()
    {
        var properties = new Dictionary<string, string> { ["Configuration"] = "Release" };
        // Android's design-time SDK resolver still validates a JDK. Honor explicit
        // paths and CI's JDK 21 installations; ignore stale environment paths.
        var java = new[] { "JavaSdkDirectory", "JAVA_HOME_21_X64", "JAVA_HOME_21_ARM64", "JAVA_HOME" }
            .Select(Environment.GetEnvironmentVariable).FirstOrDefault(IsJavaHome);
        if (java is null && OperatingSystem.IsMacOS())
        {
            var start = new ProcessStartInfo("/usr/libexec/java_home")
            {
                UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true
            };
            start.ArgumentList.Add("-v");
            start.ArgumentList.Add("21");
            using var process = Process.Start(start)!;
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            var candidate = (await output).Trim();
            await error;
            if (process.ExitCode == 0 && IsJavaHome(candidate)) java = candidate;
        }
        if (java is not null) properties["JavaSdkDirectory"] = java;
        var android = Environment.GetEnvironmentVariable("ANDROID_HOME") ?? Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT");
        if (Directory.Exists(android)) properties["AndroidSdkDirectory"] = android!;
        return properties;

        static bool IsJavaHome(string? path) => path is not null &&
            File.Exists(Path.Combine(path, "bin", OperatingSystem.IsWindows() ? "java.exe" : "java"));
    }

    // Namespace-sized files keep the reference useful for both readers and AI;
    // partial declarations stay together, with no page per method or overload.
    internal static async Task<SitePages.NavigationPage[]> ExportAsync(Compilation compilation, string output,
        IReadOnlyDictionary<(string Assembly, string Id), string>? typeLinks = null)
    {
        typeLinks ??= TypeLinks([compilation]);
        Directory.CreateDirectory(output);
        var comments = new ApiComments(compilation);
        var types = Types(compilation.Assembly.GlobalNamespace).Where(ApiDeclarations.Visible)
            .OrderBy(t => t.ToDisplayString(), StringComparer.Ordinal).ToArray();
        var links = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var type in types)
            foreach (var symbol in new ISymbol[] { type }.Concat(Members(type)))
                if (symbol.GetDocumentationCommentId() is { } id)
                    links[id] = $"../{NamespaceSlug(type)}/index.md#{Anchor(symbol)}";
        var globalUsings = compilation.SyntaxTrees.SelectMany(t => t.GetRoot().DescendantNodes().OfType<UsingDirectiveSyntax>())
            .Where(u => !u.GlobalKeyword.IsKind(SyntaxKind.None)).Select(u => u.WithGlobalKeyword(default).WithoutTrivia().NormalizeWhitespace().ToFullString())
            .Concat(compilation.SyntaxTrees.Select(t => t.GetCompilationUnitRoot())
                .Where(unit => unit.Members.Any(m => m is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax))
                .SelectMany(unit => unit.Usings).Select(u => u.WithGlobalKeyword(default).WithoutTrivia().NormalizeWhitespace().ToFullString()))
            .Distinct().Order(StringComparer.Ordinal).ToArray();
        var sourceHeader = "// Generated API outline. Implementation bodies omitted.\n#nullable enable\n\n" +
            string.Join("\n", globalUsings) + "\n\n";
        var pages = new List<SitePages.NavigationPage> { new("index.md", "Assembly overview", $"{compilation.AssemblyName} API") };
        var index = new StringBuilder($"# {compilation.AssemblyName}\n\nPublic and protected API. Implementation bodies and private/internal declarations are omitted.\n\nXui optimizes for humans and robots alike.\n\n[Complete assembly declarations](index.cs)\n\nThese C# files are reference outlines, not compilable application source. Line counts include XML comments and blank lines.\n\n## Namespaces\n\n");
        var allCode = new StringBuilder();
        foreach (var group in types.GroupBy(t => t.ContainingNamespace.ToDisplayString()).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var namespaceName = group.First().ContainingNamespace.IsGlobalNamespace ? "Global namespace" : group.Key;
            var slug = NamespaceSlug(group.First());
            var currentPage = $"{Slug(compilation.AssemblyName!)}/{slug}/";
            string? TypeLink(INamedTypeSymbol type)
            {
                if (type.GetDocumentationCommentId() is not { } id ||
                    !typeLinks.TryGetValue((type.ContainingAssembly.Name, id), out var target)) return null;
                return target.StartsWith(currentPage + "#", StringComparison.Ordinal)
                    ? target[currentPage.Length..] : "../../" + target;
            }
            var folder = Path.Combine(output, slug);
            Directory.CreateDirectory(folder);
            var namespaceParts = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            var snippets = new List<CSharpHighlighting.Snippet>();
            var markdown = new StringBuilder($"# {namespaceName}\n\nAssembly: **{compilation.AssemblyName}** · [C# declarations](index.cs) · [Assembly overview](../index.md)\n\n## Types\n\n");
            foreach (var type in group) markdown.AppendLine($"- [`{TypeLabel(type)}`](#{Anchor(type)})");
            foreach (var type in group)
            {
                var declarations = new List<MemberDeclarationSyntax>();
                foreach (var reference in type.DeclaringSyntaxReferences.OrderBy(r => r.SyntaxTree.FilePath, StringComparer.Ordinal).ThenBy(r => r.Span.Start))
                {
                    var node = await reference.GetSyntaxAsync();
                    var model = compilation.GetSemanticModel(node.SyntaxTree);
                    var stripped = (MemberDeclarationSyntax?)new ApiDeclarations(model, comments, TypeLink).Visit(node);
                    if (stripped is null) continue;
                    declarations.Add(stripped);
                    // Nested types are already included in their enclosing declaration.
                    if (type.ContainingType is not null) continue;
                    var usings = node.Ancestors().Reverse().SelectMany(n => n switch
                    {
                        CompilationUnitSyntax unit => unit.Usings,
                        BaseNamespaceDeclarationSyntax ns => ns.Usings,
                        _ => default(SyntaxList<UsingDirectiveSyntax>)
                    }).Where(u => u.GlobalKeyword.IsKind(SyntaxKind.None)).Select(u => u.WithoutTrivia().NormalizeWhitespace().ToFullString())
                        .Except(globalUsings).Distinct().Order(StringComparer.Ordinal);
                    var imports = string.Join("\n", usings);
                    if (!namespaceParts.TryGetValue(imports, out var parts)) namespaceParts.Add(imports, parts = []);
                    parts.Add(FormatDeclaration(stripped));
                }
                markdown.AppendLine($"\n<a id=\"{Anchor(type)}\"></a>\n\n## `{TypeLabel(type)}`\n");
                markdown.AppendLine(comments.Markdown(type, id => links.GetValueOrDefault(id)));
                AppendSnippet(declarations);
                foreach (var member in Members(type).Where(m => m is not INamedTypeSymbol)
                    .OrderBy(m => m.MetadataName, StringComparer.Ordinal).ThenBy(m => m.GetDocumentationCommentId(), StringComparer.Ordinal))
                {
                    var docs = comments.Markdown(member, id => links.GetValueOrDefault(id));
                    markdown.AppendLine($"<a id=\"{Anchor(member)}\"></a>\n");
                    markdown.AppendLine($"### [`{member.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)}`](#{Anchor(member)})\n");
                    if (MemberDeclaration(member, compilation, comments, TypeLink) is { } signature) AppendSnippet([signature]);
                    markdown.AppendLine(docs).AppendLine();
                }
            }
            var source = new StringBuilder();
            foreach (var (imports, parts) in namespaceParts)
            {
                var code = (imports.Length == 0 ? "" : imports + "\n\n") + string.Join("\n\n", parts);
                if (!group.First().ContainingNamespace.IsGlobalNamespace)
                    code = "namespace " + group.Key + "\n{\n" + string.Join("\n", code.Split('\n').Select(l => l.Length == 0 ? "" : "    " + l)) + "\n}";
                source.AppendLine(code).AppendLine();
            }
            var namespaceSource = sourceHeader + source;
            await File.WriteAllTextAsync(Path.Combine(folder, "index.cs"), namespaceSource);
            await File.WriteAllTextAsync(Path.Combine(folder, "index.md"), markdown.ToString());
            // A single assembly file is convenient for ingestion; directives only at the start.
            allCode.Append(source);
            pages.Add(new(slug + "/index.md", namespaceName, $"{namespaceName} public and protected API in {compilation.AssemblyName}",
                group.Select(type => new SitePages.NavigationAnchor(TypeLabel(type), Anchor(type))).ToArray(), snippets.ToArray()));
            index.AppendLine($"- [{namespaceName}]({slug}/index.md) — {group.Count()} types. [C#]({slug}/index.cs) · {LinesOfCode(namespaceSource)} LoC");

            void AppendSnippet(IEnumerable<MemberDeclarationSyntax> declarations)
            {
                var code = new StringBuilder();
                var targets = new List<CSharpHighlighting.Link>();
                foreach (var declaration in declarations)
                {
                    if (code.Length > 0) code.Append('\n');
                    var normalized = declaration.ReplaceTrivia(declaration.DescendantTrivia(), (_, _) => default)
                        .WithoutTrivia().NormalizeWhitespace(eol: "\n");
                    targets.AddRange(normalized.GetAnnotatedTokens(ApiDeclarations.LinkAnnotation).Select(token =>
                        new CSharpHighlighting.Link(code.Length + token.SpanStart - normalized.FullSpan.Start, token.Span.Length,
                            token.GetAnnotations(ApiDeclarations.LinkAnnotation).Single().Data!)));
                    code.Append(normalized.ToFullString());
                }
                markdown.AppendLine();
                var snippet = new CSharpHighlighting.Snippet(code.ToString(), targets.ToArray(), markdown.Length);
                snippets.Add(snippet);
                markdown.AppendLine("```csharp").AppendLine(snippet.Code).AppendLine("```\n");
            }
        }
        var assemblySource = sourceHeader + allCode;
        await File.WriteAllTextAsync(Path.Combine(output, "index.cs"), assemblySource);
        await File.WriteAllTextAsync(Path.Combine(output, "index.md"), index.ToString().Replace(
            "[Complete assembly declarations](index.cs)", $"[Complete assembly declarations](index.cs) · {LinesOfCode(assemblySource)} LoC"));
        return pages.ToArray();
    }

    internal static string LinesOfCode(string source) =>
        (source.Count(c => c == '\n') + (source.Length > 0 && !source.EndsWith('\n') ? 1 : 0))
            .ToString("N0", System.Globalization.CultureInfo.InvariantCulture);

    private static IEnumerable<ISymbol> Members(INamedTypeSymbol type) => type.GetMembers()
        .Where(ApiDeclarations.Visible).Where(member => !member.IsImplicitlyDeclared && member is not IMethodSymbol { AssociatedSymbol: not null });

    private static MemberDeclarationSyntax? MemberDeclaration(ISymbol member, Compilation compilation, ApiComments comments,
        Func<INamedTypeSymbol, string?> typeLink)
    {
        var syntax = member.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax();
        if (syntax is null) return null;
        var rewriter = new ApiDeclarations(compilation.GetSemanticModel(syntax.SyntaxTree), comments, typeLink);
        if (syntax is TypeDeclarationSyntax { ParameterList: { } parameters } type && member is IMethodSymbol { MethodKind: MethodKind.Constructor })
            return (MemberDeclarationSyntax)ApiDeclarations.LinkName(SyntaxFactory.ConstructorDeclaration(type.Identifier.WithoutTrivia())
                .WithModifiers(SyntaxFactory.TokenList(SyntaxFactory.Token(SyntaxKind.PublicKeyword)))
                .WithParameterList((ParameterListSyntax)rewriter.Visit(parameters)!).WithSemicolonToken(SyntaxFactory.Token(SyntaxKind.SemicolonToken)), member);
        // Positional record properties refer to their primary-constructor parameter
        // syntax, rather than a PropertyDeclarationSyntax in the source tree.
        if (syntax is ParameterSyntax parameter && member is IPropertySymbol property)
        {
            var accessors = new List<AccessorDeclarationSyntax>();
            if (property.GetMethod is not null) accessors.Add(SyntaxFactory.AccessorDeclaration(SyntaxKind.GetAccessorDeclaration)
                .WithSemicolonToken(SyntaxFactory.Token(SyntaxKind.SemicolonToken)));
            if (property.SetMethod is not null) accessors.Add(SyntaxFactory.AccessorDeclaration(property.SetMethod.IsInitOnly
                ? SyntaxKind.InitAccessorDeclaration : SyntaxKind.SetAccessorDeclaration).WithSemicolonToken(SyntaxFactory.Token(SyntaxKind.SemicolonToken)));
            return (MemberDeclarationSyntax)ApiDeclarations.LinkName(SyntaxFactory.PropertyDeclaration((TypeSyntax)rewriter.Visit(parameter.Type)!, parameter.Identifier)
                .WithModifiers(SyntaxFactory.TokenList(SyntaxFactory.Token(SyntaxKind.PublicKeyword)))
                .WithAccessorList(SyntaxFactory.AccessorList(SyntaxFactory.List(accessors))), member);
        }
        if (syntax is VariableDeclaratorSyntax) syntax = syntax.Parent!.Parent!;
        var declaration = rewriter.Visit(syntax) as MemberDeclarationSyntax;
        if (declaration is FieldDeclarationSyntax field)
            declaration = field.WithDeclaration(field.Declaration.WithVariables(SyntaxFactory.SingletonSeparatedList(
                field.Declaration.Variables.Single(variable => variable.Identifier.ValueText == member.Name))));
        if (declaration is EventFieldDeclarationSyntax @event)
            declaration = @event.WithDeclaration(@event.Declaration.WithVariables(SyntaxFactory.SingletonSeparatedList(
                @event.Declaration.Variables.Single(variable => variable.Identifier.ValueText == member.Name))));
        return declaration;
    }

    private static string FormatDeclaration(MemberDeclarationSyntax declaration)
    {
        var lines = declaration.NormalizeWhitespace(eol: "\n").ToFullString().Split('\n');
        var formatted = new List<string>();
        foreach (var line in lines)
        {
            var previous = formatted.LastOrDefault()?.Trim() ?? "";
            if (line.TrimStart().StartsWith("///", StringComparison.Ordinal) &&
                previous.Length > 0 && previous != "{" && !previous.StartsWith("///", StringComparison.Ordinal))
                formatted.Add("");
            formatted.Add(line.TrimEnd());
        }
        return string.Join("\n", formatted);
    }

    private static IEnumerable<INamedTypeSymbol> Types(INamespaceOrTypeSymbol container)
    {
        foreach (var member in container.GetMembers())
        {
            if (member is INamedTypeSymbol type) yield return type;
            if (member is INamespaceOrTypeSymbol nested)
                foreach (var child in Types(nested)) yield return child;
        }
    }
    private static string TypeLabel(INamedTypeSymbol type)
    {
        var kind = type.TypeKind switch
        {
            TypeKind.Struct => (type.IsReadOnly ? "readonly " : "") + (type.IsRefLikeType ? "ref " : "") +
                (type.IsRecord ? "record struct" : "struct"),
            TypeKind.Class => type.IsRecord ? "record class" : "class",
            TypeKind.Interface => "interface",
            TypeKind.Enum => "enum",
            TypeKind.Delegate => "delegate",
            _ => type.TypeKind.ToString().ToLowerInvariant()
        };
        return kind + " " + type.ToDisplayString(TypeNameFormat);
    }
    private static string NamespaceSlug(INamedTypeSymbol type) => type.ContainingNamespace.IsGlobalNamespace ? "global" : Slug(type.ContainingNamespace.ToDisplayString());
    internal static IReadOnlyDictionary<(string Assembly, string Id), string> TypeLinks(IEnumerable<Compilation> compilations) =>
        compilations.SelectMany(compilation => Types(compilation.Assembly.GlobalNamespace).Where(ApiDeclarations.Visible))
            .Where(type => type.DeclaringSyntaxReferences.Length > 0 && type.GetDocumentationCommentId() is not null)
            .ToDictionary(type => (type.ContainingAssembly.Name, type.GetDocumentationCommentId()!),
                type => $"{Slug(type.ContainingAssembly.Name)}/{NamespaceSlug(type)}/#{Anchor(type)}");
    private static string Slug(string name) => Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
    internal static string Anchor(ISymbol symbol) => "api-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(symbol.GetDocumentationCommentId() ?? symbol.ToDisplayString())))[..16];
    private static string FindRepository()
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Environment.CurrentDirectory })
            for (var directory = new DirectoryInfo(start); directory is not null; directory = directory.Parent)
                if (File.Exists(Path.Combine(directory.FullName, "Xui.sln"))) return directory.FullName;
        throw new DirectoryNotFoundException("Run the API generator from the Xui checkout.");
    }
}
