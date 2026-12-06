using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Xui.Player.Compiler;

public sealed record SourceFile(string Path, string Text);
public sealed record CompileRequest(SourceFile[] Files, string[]? Defines = null);
public sealed record SourceDiagnostic(string Id, string Severity, string Message,
    string? Path, int Line, int Column, int EndLine, int EndColumn);
public sealed record CompilerProgress(string Stage, int Completed = 0, int Total = 0);
public sealed record CompileResult(bool Success, string? Assembly, SourceDiagnostic[] Diagnostics);

/// <summary>Compiles a fixed browser profile. It does not evaluate MSBuild or restore packages.</summary>
public sealed class PlayerCompiler(IEnumerable<MetadataReference> references)
{
    private readonly MetadataReference[] references = references.ToArray();
    private const string Usings = """
        global using System;
        global using System.Collections.Generic;
        global using System.IO;
        global using System.Linq;
        global using System.Net.Http;
        global using System.Threading;
        global using System.Threading.Tasks;
        """;

    public CompileResult Compile(CompileRequest request) => CompileAsync(request).GetAwaiter().GetResult();

    public async Task<CompileResult> CompileAsync(CompileRequest request, Func<CompilerProgress, Task>? progress = null)
    {
        if (request.Files.Length is 0 or > 256)
            throw new ArgumentException("Supply between 1 and 256 C# files.");
        if (request.Files.Sum(file => (long)file.Text.Length) > 2_000_000)
            throw new ArgumentException("The browser profile supports up to 2 million source characters.");
        if (request.Files.Select(file => file.Path).Distinct(StringComparer.Ordinal).Count() != request.Files.Length)
            throw new ArgumentException("Source paths must be unique.");

        var options = new CSharpParseOptions(LanguageVersion.CSharp13,
            preprocessorSymbols: new[] { "BROWSER", "EMULATOR", "XUI_PLAYER", "DEBUG", "TRACE", "NET", "NET10_0", "NET10_0_OR_GREATER" }
                .Concat(request.Defines ?? []).Distinct());
        var trees = new List<SyntaxTree>();
        if (progress is not null) await progress(new("parsing", 0, request.Files.Length));
        for (var i = 0; i < request.Files.Length; i++)
        {
            var file = request.Files[i];
            trees.Add(CSharpSyntaxTree.ParseText(file.Text, options, file.Path));
            // Yield between batches so the browser can display real completed work.
            if (progress is not null && ((i + 1) % 16 == 0 || i + 1 == request.Files.Length))
                await progress(new("parsing", i + 1, request.Files.Length));
        }
        trees.Add(CSharpSyntaxTree.ParseText(Usings, options, "<implicit-usings>"));
        var compilation = CSharpCompilation.Create("XuiPreview_" + Guid.NewGuid().ToString("N"), trees, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true,
                nullableContextOptions: NullableContextOptions.Enable, optimizationLevel: OptimizationLevel.Debug));
        using var output = new MemoryStream();
        // Roslyn does not expose a percentage within binding/emission.
        if (progress is not null) await progress(new("emitting"));
        var result = compilation.Emit(output);
        var diagnostics = result.Diagnostics.Where(d => d.Severity is DiagnosticSeverity.Error or DiagnosticSeverity.Warning)
            .Select(d =>
            {
                var span = d.Location.GetLineSpan();
                return new SourceDiagnostic(d.Id, d.Severity.ToString().ToLowerInvariant(), d.GetMessage(),
                    d.Location.IsInSource ? span.Path : null,
                    span.StartLinePosition.Line, span.StartLinePosition.Character,
                    span.EndLinePosition.Line, span.EndLinePosition.Character);
            }).ToArray();
        return new(result.Success, result.Success ? Convert.ToBase64String(output.ToArray()) : null, diagnostics);
    }
}
