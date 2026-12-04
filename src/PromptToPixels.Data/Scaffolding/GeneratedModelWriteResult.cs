namespace PromptToPixels.Data.Scaffolding;

/// <summary>
/// What <see cref="GeneratedModelWriter.Write"/> did: the files it wrote, and the files it found in the folder that it did
/// not write.
/// </summary>
/// <remarks>
/// Only the writer makes an instance, so the constructor is internal. Both lists are read-only and sorted by name with an
/// ordinal comparison.
/// </remarks>
public sealed class GeneratedModelWriteResult
{
    // Only GeneratedModelWriter makes an instance, with lists it has already sorted.
    internal GeneratedModelWriteResult(IReadOnlyList<string> written, IReadOnlyList<string> notGenerated)
    {
        Written = written;
        NotGenerated = notGenerated;
    }

    /// <summary>The names of the files that were written, in ordinal order.</summary>
    public IReadOnlyList<string> Written { get; }

    /// <summary>
    /// The names of the files directly in the folder that this write did not write, in ordinal order. They were left as
    /// they were: a file the scaffolder no longer returns is named here and kept for a person to delete.
    /// </summary>
    public IReadOnlyList<string> NotGenerated { get; }
}
