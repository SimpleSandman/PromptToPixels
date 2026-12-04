using PromptToPixels.Data.Scaffolding;
using PromptToPixels.Data.Tests.Scaffolding;

using Xunit;

namespace PromptToPixels.Data.Tests.Persistence;

/// <summary>
/// Tests that the generated EF Core model in the repository equals a fresh scaffold of the schema scripts.
/// </summary>
/// <remarks>
/// Interview angle: catching drift between two sources of truth. The schema scripts define the tables, and the generated
/// model is derived from them by a command that a person runs. If a new script is merged without a new scaffold, or a
/// generated file is edited by hand, this test fails. It runs the same scaffolding code the command runs, in memory, and
/// compares the result with the files in the repository, which it only reads. The failure message names the command to
/// run and lists the differences by file name and line number, never the text.
/// </remarks>
public class GeneratedModelDriftTests(ScaffoldedModelFixture fixture) : IClassFixture<ScaffoldedModelFixture>
{
    // The first line of the failure message.
    private const string DriftSentence =
        "The generated files differ from a fresh scaffold. Run the scaffold command of PromptToPixels.SchemaTool and"
        + " review the diff.";

    // Proves the files in src/PromptToPixels.Data/Persistence/Generated under the repository root equal the fixture's
    // fresh scaffold, compared with GeneratedModelComparison.
    [Fact]
    public void GeneratedFolder_ComparedWithFreshScaffold_HasNoDifference()
    {
        string? root = RepositoryLocator.FindRoot(AppContext.BaseDirectory, File.Exists);
        if (root is null)
        {
            Assert.Fail("PromptToPixels.slnx was not found above the test output folder.");
        }

        IReadOnlyList<GeneratedFile> inRepository = GeneratedModelFolder.Read(Path.Combine(root, RepositoryLocator.GeneratedModelFolder));
        IReadOnlyList<string> differences = GeneratedModelComparison.Compare(fixture.Files, inRepository);

        string message = DriftSentence + Environment.NewLine + string.Join(Environment.NewLine, differences);
        Assert.True(differences.Count == 0, message);
    }
}
