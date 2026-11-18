using Xunit;

namespace PromptToPixels.Harness.Tests.Benchmark;

/// <summary>
/// Tests BenchmarkEnvironment: the exact variable names, the strict opt-in, the forced-failure switch, the three text
/// values, and which variables are looked up.
/// </summary>
/// <remarks>
/// Interview angle: an interlock is only as good as its edge cases. The benchmark test loads models on a real GPU, so
/// the switch that allows it must not turn on for a value that merely looks like yes. These tests pin "exactly 1" from
/// both sides: the one value that works, and the near misses that must not (a space before or after, "true", "0", a
/// trailing line feed, a missing variable, the right value on the wrong operating system). The rules take the operating
/// system and the variable lookup as arguments, so every case runs on any machine and no test sets an environment
/// variable.
/// </remarks>
public class BenchmarkEnvironmentTests
{
    // A lookup over the given variables. Any other name gives null, as an unset variable does.
    private static Func<string, string?> Variables(params (string Name, string? Value)[] variables)
    {
        Dictionary<string, string?> values = variables.ToDictionary(variable => variable.Name, variable => variable.Value, StringComparer.Ordinal);
        return name => values.GetValueOrDefault(name);
    }

    // The text value of the settings that belongs to one of the three text variables. An unknown name throws, so a typo
    // in a test case cannot pass without checking anything.
    private static string TextOf(BenchmarkSettings settings, string variable)
    {
        return variable switch
        {
            BenchmarkEnvironment.DriverVariable => settings.DriverVersion,
            BenchmarkEnvironment.RuntimeVariable => settings.LlmRuntime,
            BenchmarkEnvironment.RuntimeVersionVariable => settings.LlmRuntimeVersion,
            _ => throw new ArgumentException($"Unknown text variable {variable}.", nameof(variable)),
        };
    }

    // Proves the opt-in is on only for Windows together with exactly "1". Off for "1" off Windows, and on Windows for a
    // missing value, an empty one, a space before or after, "true", "0", and "1" followed by a line feed.
    [Theory]
    [InlineData(true, "1", true)]
    [InlineData(false, "1", false)]
    [InlineData(true, null, false)]
    [InlineData(true, "", false)]
    [InlineData(true, " 1", false)]
    [InlineData(true, "1 ", false)]
    [InlineData(true, "true", false)]
    [InlineData(true, "0", false)]
    [InlineData(true, "1\n", false)]
    public void IsEnabled_OnlyOnWindowsWithExactlyOne(bool isWindows, string? value, bool expected)
    {
        Assert.Equal(expected, BenchmarkEnvironment.IsEnabled(isWindows, value));
    }

    // Proves Read applies the same rule to the opt-in variable: with it at "1", Enabled is true on Windows and false
    // off it.
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void Read_OptInIsOne_EnabledOnlyOnWindows(bool isWindows, bool expected)
    {
        BenchmarkSettings settings = BenchmarkEnvironment.Read(isWindows, Variables((BenchmarkEnvironment.OptInVariable, "1")));

        Assert.Equal(expected, settings.Enabled);
    }

    // Proves the forced failure is on only for exactly "1": off for a missing value, a leading space, and "true".
    [Theory]
    [InlineData("1", true)]
    [InlineData(null, false)]
    [InlineData(" 1", false)]
    [InlineData("true", false)]
    public void Read_ForcedFailure_OnlyWhenExactlyOne(string? value, bool expected)
    {
        BenchmarkSettings settings = BenchmarkEnvironment.Read(isWindows: true, Variables((BenchmarkEnvironment.ForceFailureVariable, value)));

        Assert.Equal(expected, settings.ForcedFailure);
    }

    // Proves each of the three text values is "not recorded" when its variable is not set.
    [Theory]
    [InlineData(BenchmarkEnvironment.DriverVariable)]
    [InlineData(BenchmarkEnvironment.RuntimeVariable)]
    [InlineData(BenchmarkEnvironment.RuntimeVersionVariable)]
    public void Read_TextVariableMissing_GivesNotRecorded(string variable)
    {
        BenchmarkSettings settings = BenchmarkEnvironment.Read(isWindows: true, Variables());

        Assert.Equal("not recorded", TextOf(settings, variable));
    }

    // Proves each of the three text values is "not recorded" when its variable is set to an empty text, so the run's
    // file never holds an empty value.
    [Theory]
    [InlineData(BenchmarkEnvironment.DriverVariable)]
    [InlineData(BenchmarkEnvironment.RuntimeVariable)]
    [InlineData(BenchmarkEnvironment.RuntimeVersionVariable)]
    public void Read_TextVariableEmpty_GivesNotRecorded(string variable)
    {
        BenchmarkSettings settings = BenchmarkEnvironment.Read(isWindows: true, Variables((variable, string.Empty)));

        Assert.Equal("not recorded", TextOf(settings, variable));
    }

    // Proves each of the three text values keeps its variable's text exactly, the spaces at both ends included: the
    // text is recorded, not cleaned up.
    [Theory]
    [InlineData(BenchmarkEnvironment.DriverVariable)]
    [InlineData(BenchmarkEnvironment.RuntimeVariable)]
    [InlineData(BenchmarkEnvironment.RuntimeVersionVariable)]
    public void Read_TextVariableSet_IsKeptUnchanged(string variable)
    {
        const string text = "  some text 1.2.3  ";

        BenchmarkSettings settings = BenchmarkEnvironment.Read(isWindows: true, Variables((variable, text)));

        Assert.Equal(text, TextOf(settings, variable));
    }

    // Proves Read looks up the five variables and no other name. The names are compared as a set: the rule is which
    // variables are read, not how often.
    [Fact]
    public void Read_AsksForExactlyTheFiveVariables()
    {
        List<string> asked = [];

        BenchmarkEnvironment.Read(isWindows: true, name =>
        {
            asked.Add(name);
            return null;
        });

        Assert.Equal(
            new[]
            {
                BenchmarkEnvironment.DriverVariable,
                BenchmarkEnvironment.ForceFailureVariable,
                BenchmarkEnvironment.OptInVariable,
                BenchmarkEnvironment.RuntimeVariable,
                BenchmarkEnvironment.RuntimeVersionVariable,
            }.Order(StringComparer.Ordinal),
            asked.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
    }

    // Proves a null lookup is an ArgumentNullException naming "getVariable".
    [Fact]
    public void Read_NullLookup_Throws()
    {
        Assert.Throws<ArgumentNullException>("getVariable", () => BenchmarkEnvironment.Read(isWindows: true, null!));
    }

    // Proves the five variable names have exactly these values. The hand script uses the same names, so a renamed
    // constant would make the script and the test talk past each other.
    [Fact]
    public void VariableNames_HaveTheExactValues()
    {
        Assert.Equal("PROMPTTOPIXELS_RUN_BENCHMARK", BenchmarkEnvironment.OptInVariable);
        Assert.Equal("PROMPTTOPIXELS_FORCE_FAILURE", BenchmarkEnvironment.ForceFailureVariable);
        Assert.Equal("PROMPTTOPIXELS_GPU_DRIVER", BenchmarkEnvironment.DriverVariable);
        Assert.Equal("PROMPTTOPIXELS_LLM_RUNTIME", BenchmarkEnvironment.RuntimeVariable);
        Assert.Equal("PROMPTTOPIXELS_LLM_RUNTIME_VERSION", BenchmarkEnvironment.RuntimeVersionVariable);
    }
}
