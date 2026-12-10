using PromptToPixels.Data.Scaffolding;
using PromptToPixels.Data.Scratch;
using PromptToPixels.Data.TestSupport;

using Xunit;

namespace PromptToPixels.Data.Tests.Scaffolding;

/// <summary>
/// Scaffolds the model once for a test class and keeps the generated files in memory.
/// </summary>
/// <remarks>
/// A class that needs the files of a fresh scaffold names this type in <c>IClassFixture</c>, so the scaffold runs once
/// for that class instead of once per test. The scratch database it scaffolds from is dropped before the first test runs,
/// so only the files are kept. When no connection string is set or the server cannot be reached,
/// <see cref="InitializeAsync"/> throws with the message of <see cref="TestDatabaseFactory"/>, and every test of the class fails
/// with it.
/// </remarks>
public sealed class ScaffoldedModelFixture : IAsyncLifetime
{
    /// <summary>The generated files, sorted by name. Empty until <see cref="InitializeAsync"/> has run.</summary>
    public IReadOnlyList<GeneratedFile> Files { get; private set; } = [];

    /// <summary>
    /// Creates a scratch database with the schema, scaffolds the model from it, and drops the database.
    /// </summary>
    /// <returns>A task that completes when the files are stored and the database is dropped.</returns>
    public async ValueTask InitializeAsync()
    {
        await using ScratchDatabase database = await TestDatabaseFactory.CreateWithSchemaAsync(
            TestDatabaseSettings.Read(),
            TestContext.Current.CancellationToken);
        Files = ModelScaffolder.ScaffoldDatabase(database.ConnectionString);
    }

    /// <summary>Does nothing: the scratch database was dropped in <see cref="InitializeAsync"/>.</summary>
    /// <returns>A completed task.</returns>
    public ValueTask DisposeAsync()
    {
        return ValueTask.CompletedTask;
    }
}
