using PromptToPixels.Harness.Measurements;
using PromptToPixels.Harness.RoundTrip;

using Xunit;

namespace PromptToPixels.Harness.Tests.Benchmark;

/// <summary>
/// Tests that the hand script <c>scripts/run-gpu-handoff-benchmark.ps1</c> and the benchmark test agree on the texts
/// they share: the five environment variable names, the "not recorded" text, the test project path, and the trait
/// filter.
/// </summary>
/// <remarks>
/// Interview angle: a contract between two languages. The script is PowerShell and the test is C#, so no compiler
/// checks that both use the same variable names. If one side were renamed, the script would set a variable the test
/// never reads, and the test would skip or record "not recorded" without any error. These tests read the script as text
/// and look for each shared value, so such a rename fails the everyday test run. They never run the script: it starts a
/// real GPU run.
/// </remarks>
public class HandScriptContractTests
{
    // Reads the script as text. The repository root is found from the test output folder, and the path is built with
    // Path.Combine, so the same code works on Windows and in a Linux container.
    private static string ReadScript()
    {
        string root = RepositoryRoot.Find(AppContext.BaseDirectory, File.Exists);
        return File.ReadAllText(Path.Combine(root, "scripts", "run-gpu-handoff-benchmark.ps1"));
    }

    // Proves the script holds each of the five variable names as a single-quoted text, which is how it assigns them.
    // The quotes also keep a longer name from matching: the runtime variable's name is the start of the runtime
    // version variable's name.
    [Theory]
    [InlineData(BenchmarkEnvironment.OptInVariable)]
    [InlineData(BenchmarkEnvironment.ForceFailureVariable)]
    [InlineData(BenchmarkEnvironment.DriverVariable)]
    [InlineData(BenchmarkEnvironment.RuntimeVariable)]
    [InlineData(BenchmarkEnvironment.RuntimeVersionVariable)]
    public void Script_HoldsVariableName_InSingleQuotes(string variableName)
    {
        Assert.Contains("'" + variableName + "'", ReadScript(), StringComparison.Ordinal);
    }

    // Proves the script holds the same "not recorded" text as RunMetadata.NotRecorded, in single quotes, so a value the
    // script could not collect reads the same as one the test did not get.
    [Fact]
    public void Script_HoldsNotRecordedText_InSingleQuotes()
    {
        Assert.Contains("'" + RunMetadata.NotRecorded + "'", ReadScript(), StringComparison.Ordinal);
    }

    // Proves the script names this test project and filters on the Benchmark category, so it runs the benchmark test
    // and only that test.
    [Fact]
    public void Script_HoldsTestProjectPathAndTraitFilter()
    {
        string script = ReadScript();

        Assert.Contains(@"tests\PromptToPixels.Harness.Tests\PromptToPixels.Harness.Tests.csproj", script, StringComparison.Ordinal);
        Assert.Contains("--filter-trait 'Category=Benchmark'", script, StringComparison.Ordinal);
    }
}
