namespace PromptToPixels.Solution.Tests.Reflection;

/// <summary>The files that may use reflection, each with the number of lines that do.</summary>
/// <remarks>
/// These files used reflection before the guard existed, and new code uses none (rule 13 in CLAUDE.md). The guard compares
/// for equality, so when a use is retired, its count here goes down in the same change, and a file with no use left loses
/// its entry. A new entry or a higher count needs a decision of the user.
/// </remarks>
public static class KnownReflection
{
    /// <summary>
    /// The path of each file from the repository root, with forward slashes, and the number of lines in it that
    /// <see cref="ReflectionCheck.HitLines"/> returns.
    /// </summary>
    public static IReadOnlyDictionary<string, int> Lines { get; } = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["src/PromptToPixels.Data/Scaffolding/ModelScaffolder.cs"] = 3,
        ["src/PromptToPixels.Data/Schema/EmbeddedSchemaScripts.cs"] = 2,
        ["tests/PromptToPixels.Data.Tests/Jobs/StoredJobExceptionTests.cs"] = 2,
        ["tests/PromptToPixels.Data.Tests/Persistence/DataPublicSurfaceTests.cs"] = 2,
        ["tests/PromptToPixels.Data.Tests/Persistence/JobTokenModelTests.cs"] = 3,
        ["tests/PromptToPixels.Data.Tests/Persistence/PublicSurface.cs"] = 10,
        ["tests/PromptToPixels.Domain.Tests/Jobs/JobConcurrencyExceptionTests.cs"] = 2,
        ["tests/PromptToPixels.Integrations.Tests/InterfaceSurfaceTests.cs"] = 4,
        ["tests/PromptToPixels.Integrations.Tests/SystemMemory/SystemMemoryReadingTests.cs"] = 2,
    }.AsReadOnly();
}
