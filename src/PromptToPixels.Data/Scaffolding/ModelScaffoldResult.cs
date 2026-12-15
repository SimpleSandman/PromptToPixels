namespace PromptToPixels.Data.Scaffolding;

/// <summary>
/// What <see cref="ModelScaffolder.ScaffoldAsync"/> made: the generated files, and the name of the scratch database it
/// created, scaffolded from, and dropped.
/// </summary>
/// <remarks>
/// The name is reported so that a caller can ask the server for that one name and see that the database is gone,
/// without listing the databases of other callers. Only the scaffolder makes an instance, so the constructor is internal.
/// </remarks>
public sealed class ModelScaffoldResult
{
    // Only ModelScaffolder makes an instance, with the files of ScaffoldDatabase and the name of the database it dropped.
    internal ModelScaffoldResult(IReadOnlyList<GeneratedFile> files, string droppedDatabaseName)
    {
        Files = files;
        DroppedDatabaseName = droppedDatabaseName;
    }

    /// <summary>The generated files, as <see cref="ModelScaffolder.ScaffoldDatabase"/> returns them.</summary>
    public IReadOnlyList<GeneratedFile> Files { get; }

    /// <summary>The name of the scratch database that the scaffold created and dropped.</summary>
    public string DroppedDatabaseName { get; }
}
