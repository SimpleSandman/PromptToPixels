using Xunit;

namespace PromptToPixels.Data.Tests.Scaffolding;

/// <summary>
/// A test collection whose tests never run at the same time as another test of this assembly.
/// </summary>
/// <remarks>
/// Its one member, ScaffoldLeftoverTests, lists the scratch databases on the server before and after one scaffold and
/// expects the same list. Other classes create and drop scratch databases in parallel, so that check is exact only while
/// nothing else runs.
/// </remarks>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SerialDatabaseCollection
{
    /// <summary>The collection's name, which a member names in its <c>Collection</c> attribute.</summary>
    public const string Name = "Serial database";
}
