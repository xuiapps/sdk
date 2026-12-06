using System.Reflection;
using Microsoft.CodeAnalysis;
using Xui.Player.Compiler;
using Xunit;

namespace Xui.Tests.Player;

public class CompilerTests
{
    private static PlayerCompiler CreateCompiler() => new(
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path)));

    [Fact]
    public void CompilesMultipleFilesAndRunsEmittedDll()
    {
        var result = CreateCompiler().Compile(new([
            new("Number.cs", "public static class Number { public static int Value => 41; }"),
            new("Example.cs", "public static class Example { public static int Run() => Number.Value + 1; }")
        ]));
        Assert.True(result.Success, string.Join("\n", result.Diagnostics.Select(d => d.Message)));
        var assembly = Assembly.Load(Convert.FromBase64String(result.Assembly!));
        Assert.Equal(42, assembly.GetType("Example")!.GetMethod("Run")!.Invoke(null, null));
    }

    [Fact]
    public async Task ReportsMeasuredParsingAndAnIndeterminateEmitStage()
    {
        var progress = new List<CompilerProgress>();
        var result = await CreateCompiler().CompileAsync(new([
            new("One.cs", "public class One {}"), new("Two.cs", "public class Two : One {}")
        ]), item => { progress.Add(item); return Task.CompletedTask; });
        Assert.True(result.Success);
        Assert.Contains(new CompilerProgress("parsing", 0, 2), progress);
        Assert.Contains(new CompilerProgress("parsing", 2, 2), progress);
        Assert.Equal(new CompilerProgress("emitting"), progress[^1]);
    }

    [Fact]
    public void ReportsRealSourceLocationsWithoutEmittingBrokenDll()
    {
        var result = CreateCompiler().Compile(new([new("Pages/Bad.cs", "public class Bad {\n public int Value => Missing;\n}")]));
        Assert.False(result.Success);
        Assert.Null(result.Assembly);
        var diagnostic = Assert.Single(result.Diagnostics, d => d.Id == "CS0103");
        Assert.Equal("Pages/Bad.cs", diagnostic.Path);
        Assert.Equal(1, diagnostic.Line);
        Assert.True(diagnostic.EndColumn > diagnostic.Column);
    }

    [Fact]
    public void SuppliesBrowserSymbolsAndImplicitUsings()
    {
        var result = CreateCompiler().Compile(new([new("Browser.cs", """
            #if BROWSER && XUI_PLAYER
            public class Browser { public List<string> Items = new(); }
            #else
            #error Incorrect profile
            #endif
            """)]));
        Assert.True(result.Success);
    }

    [Fact]
    public void RejectsTopLevelHostCodeInsteadOfPretendingToEvaluateAProject()
    {
        var result = CreateCompiler().Compile(new([new("Program.cs", "Console.WriteLine(123);")]));
        Assert.False(result.Success);
        Assert.Contains(result.Diagnostics, d => d.Id == "CS8805");
    }
}
