using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xui.Docs;
using Xunit;

namespace Xui.Tests.Docs.Builder;

public sealed class ApiReferenceTest : IDisposable
{
    private readonly string scratch = Path.Combine(Path.GetTempPath(), "xui-api-test-" + Guid.NewGuid().ToString("N"));
    private static CSharpCompilation Compile(params string[] sources)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("Sample.Api", sources.Select((source, i) =>
            CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Preview, DocumentationMode.Diagnose), path: $"Part{i}.cs")),
            references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));
        Assert.Empty(compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));
        return compilation;
    }

    [Fact]
    public async Task OutlinesAllPublicDeclarationKindsWithoutLeakingImplementations()
    {
        var compilation = Compile("""
            global using System;
            namespace Sample;
            public interface IContract { int Value { get; } void Run(); }
            internal class Hidden { public void Leak() {} }
            public partial class Widget<T> : IContract where T : class
            {
                private class Secret { public int Leak; }
                protected class Child { public void Accessible() {} }
                private protected void Restricted() {}
                private int hidden = 123456;
                internal int Internal;
                public const int Limit = 42;
                public int Field = 123456;
                public int Value { get => 123456; private set => hidden = value; }
                public string Text { get; } = "implementation";
                public int this[int index] => 123456;
                public Widget() : this(123456) { hidden = 123456; }
                public Widget(int value) { hidden = value; }
                public void Run() { Console.WriteLine("implementation"); }
                public int Run(int count = 7) => 123456;
                protected internal void Extend() {}
                public event Action Changed = () => Console.WriteLine("implementation");
                public event Action Custom { add { hidden++; } remove { hidden--; } }
                public static Widget<T> operator +(Widget<T> a, Widget<T> b) => a;
                public static implicit operator int(Widget<T> a) => 123456;
            }
            public enum Choice { First = 4, Second = 9 }
            public delegate int Transform(int value);
            public record Position(int X, int Y);
            public readonly ref struct Point { public readonly int X; }
            """, """
            namespace Sample;
            public partial class Widget<T> { public void SecondPart() {} }
            """);
        var pages = await ApiReference.ExportAsync(compilation, scratch);
        Assert.Equal(2, pages.Length); // one assembly + one namespace, not one page per member
        var source = await File.ReadAllTextAsync(Path.Combine(scratch, "index.cs"));
        Assert.Equal(1, source.Split("using System;").Length - 1);
        Assert.Equal(1, source.Split("namespace Sample").Length - 1);
        Assert.True(source.IndexOf("using System;", StringComparison.Ordinal) < source.IndexOf("namespace Sample", StringComparison.Ordinal));
        foreach (var omitted in new[] { "Hidden", "Secret", "Leak", "Restricted", "hidden", "Internal;", "123456", "implementation", "private set", ": this(" })
            Assert.DoesNotContain(omitted, source);
        foreach (var included in new[] { "IContract", "Child", "Accessible", "Limit = 42", "Field;", "get;", "this[int index]", "count = 7", "Extend", "Changed;", "add;", "remove;", "operator +", "implicit operator", "First = 4", "delegate int Transform", "record Position", "SecondPart" })
            Assert.Contains(included, source);
        var tree = CSharpSyntaxTree.ParseText(source);
        Assert.DoesNotContain(tree.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error);
        Assert.DoesNotContain(tree.GetRoot().DescendantNodes(), n => n is ArrowExpressionClauseSyntax);
        Assert.All(tree.GetRoot().DescendantNodes().OfType<BaseMethodDeclarationSyntax>(), m => Assert.Null(m.Body));
        var markdown = await File.ReadAllTextAsync(Path.Combine(scratch, "sample/index.md"));
        var assemblyIndex = await File.ReadAllTextAsync(Path.Combine(scratch, "index.md"));
        var namespaceLines = (await File.ReadAllLinesAsync(Path.Combine(scratch, "sample/index.cs"))).Length;
        var assemblyLines = (await File.ReadAllLinesAsync(Path.Combine(scratch, "index.cs"))).Length;
        Assert.Contains($"[C#](sample/index.cs) · {namespaceLines.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} LoC", assemblyIndex);
        Assert.Contains($"[Complete assembly declarations](index.cs) · {assemblyLines.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} LoC", assemblyIndex);
        Assert.Contains("Xui optimizes for humans and robots alike.", assemblyIndex);
        foreach (var label in new[] { "class Widget<T>", "class Widget<T>.Child", "interface IContract", "enum Choice", "delegate Transform", "record class Position", "readonly ref struct Point" })
        {
            Assert.Contains($"- [`{label}`]", markdown);
            Assert.Contains($"## `{label}`", markdown);
        }
    }

    [Fact]
    public async Task ResolvesXmlInheritanceAndLinksOverloadsWithoutSplittingPages()
    {
        var compilation = Compile("""
            namespace Sample;
            /// <summary>A contract.</summary>
            public interface IContract
            {
                /// <summary>Runs <paramref name="count"/> times. See <see cref="Other"/>.</summary>
                /// <param name="count">The number of repeats.</param>
                /// <returns>The total.</returns>
                int Run(int count);
            }
            /// <summary>Other type.</summary>
            public class Other {}
            public class Widget : IContract
            {
                /// <inheritdoc/>
                public int Run(int count) => count;
                /// <summary>A separate overload.</summary>
                public void Run() {}
            }
            """);
        await ApiReference.ExportAsync(compilation, scratch);
        var markdown = await File.ReadAllTextAsync(Path.Combine(scratch, "sample/index.md"));
        var source = await File.ReadAllTextAsync(Path.Combine(scratch, "sample/index.cs"));
        Assert.Contains("Runs `count` times.", markdown);
        Assert.Contains("**Returns:** The total.", markdown);
        Assert.Contains("The number of repeats.", markdown);
        Assert.Contains("[`Sample.Other`](../sample/index.md#api-", markdown);
        Assert.DoesNotContain("///", markdown);
        Assert.DoesNotContain("inheritdoc", source);
        Assert.Matches("Run\\(int count\\);\\n\\n\\s+///", source);
        Assert.Equal(2, source.Split("The number of repeats.").Length - 1);
        var anchors = System.Text.RegularExpressions.Regex.Matches(markdown, "<a id=\"([^\"]+)\"")
            .Select(m => m.Groups[1].Value).ToArray();
        Assert.Equal(anchors.Length, anchors.Distinct().Count());
        await ApiReference.ExportAsync(compilation, scratch);
        Assert.Equal(markdown, await File.ReadAllTextAsync(Path.Combine(scratch, "sample/index.md")));
        Assert.Equal(source, await File.ReadAllTextAsync(Path.Combine(scratch, "sample/index.cs")));
    }

    [Fact]
    public async Task HonorsConditionalCompilationPrimaryConstructorsAndExplicitInheritedDocs()
    {
        var compilation = Compile("""
            namespace Sample;
            public class Base
            {
                public Base(int value) {}
                /// <summary>A documented operation.</summary>
                /// <remarks><para>First paragraph.</para><para>Second paragraph.</para></remarks>
                /// <example><code>var text = "&lt;safe&gt;";</code></example>
                public virtual void Run() {}
            }
            public class Child(int value) : Base(value)
            {
                /// <inheritdoc cref="Base.Run"/>
                public override void Run() { System.Console.WriteLine("implementation"); }
            }
            #if NEVER_ENABLED
            public class Excluded {}
            #endif
            """);
        await ApiReference.ExportAsync(compilation, scratch);
        var source = await File.ReadAllTextAsync(Path.Combine(scratch, "index.cs"));
        var markdown = await File.ReadAllTextAsync(Path.Combine(scratch, "sample/index.md"));
        Assert.Contains("class Child(int value) : Base", source);
        Assert.DoesNotContain("Base(value)", source);
        Assert.DoesNotContain("Excluded", source);
        Assert.DoesNotContain("implementation", source);
        Assert.Equal(2, markdown.Split("A documented operation.").Length - 1);
        Assert.Matches("First paragraph\\.\\n{2,}Second paragraph\\.", markdown);
        Assert.Contains("```csharp\nvar text = \"<safe>\";\n```", markdown);
    }

    [Fact]
    public async Task AlignsXmlCommentsAndAttributesWithoutFlatteningCodeExamples()
    {
        var compilation = Compile("""
            namespace Sample;
            /// <summary>
            /// Represents a texture resource.
            /// </summary>
            /// <typeparam name="TPixel">The pixel format.</typeparam>
            /// <remarks>
            /// In CPU execution, this wraps texture data.
            /// In GPU execution, this is a texture type.
            /// </remarks>
            /// <example>
            /// <code>
            /// if (ready)
            /// {
            ///     Render();
            /// }
            /// </code>
            /// </example>
            public readonly struct Texture<TPixel> where TPixel : unmanaged
            {
                /// <summary>
                /// Gets the zero value.
                /// </summary>
                public static int Zero => 0;
                /// <summary>Creates a texture.</summary>
                /// <param name="data">Texture data.</param>
                public Texture(object? data) {}
            }
            """);
        await ApiReference.ExportAsync(compilation, scratch);
        var source = await File.ReadAllTextAsync(Path.Combine(scratch, "index.cs"));
        Assert.Contains("    /// <summary>\n    /// Represents a texture resource.\n    /// </summary>", source);
        Assert.Contains("        /// <summary>\n        /// Gets the zero value.\n        /// </summary>\n        public static int Zero", source);
        Assert.Contains("/// <typeparam name=\"TPixel\">", source);
        Assert.Contains("/// <param name=\"data\">", source);
        Assert.Contains("/// if (ready)\n    /// {\n    ///     Render();\n    /// }", source);
        var markdown = await File.ReadAllTextAsync(Path.Combine(scratch, "sample/index.md"));
        Assert.Contains("if (ready)\n{\n    Render();\n}", markdown);
    }

    public void Dispose() { if (Directory.Exists(scratch)) Directory.Delete(scratch, recursive: true); }
}
