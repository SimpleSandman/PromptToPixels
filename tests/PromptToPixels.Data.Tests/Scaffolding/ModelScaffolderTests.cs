using System.Text.RegularExpressions;

using Npgsql;

using PromptToPixels.Data.Scaffolding;
using PromptToPixels.Data.TestSupport;

using Xunit;

namespace PromptToPixels.Data.Tests.Scaffolding;

/// <summary>
/// Tests ModelScaffolder: its constants, the files a scaffold of the schema returns, what their text holds and leaves
/// out, that a second scaffold gives the same files, and the argument checks of all three methods.
/// </summary>
/// <remarks>
/// Interview angle: testing generated code without trusting it or leaking it. The class scaffolds once, through its
/// fixture, and checks the result for what the options promise: the namespace, partial classes, the partial hook, no
/// connection detail, no journal, no mapping attributes, and nullable reference types. Every check on generated text is
/// stored in a local bool first and the failure message names only the file and the fragment, because a failed
/// assertion prints its arguments and generated text is not for the test log.
/// </remarks>
public class ModelScaffolderTests(ScaffoldedModelFixture fixture) : IClassFixture<ScaffoldedModelFixture>
{
    // The number of files a scaffold of the three tables returns: the context and one class for each table.
    private const int FileCount = 4;

    // The fixture's files. InitializeAsync sets them before the first test of this class runs, and when that fails,
    // every test fails before this property is read.
    private IReadOnlyList<GeneratedFile> Files => fixture.Files;

    // Returns the fixture's file with the given name, or fails with a message that names it. A GeneratedFile is never
    // passed to an assert, because a failed assertion may print the object with its text.
    private GeneratedFile FileNamed(string name)
    {
        GeneratedFile? file = Files.FirstOrDefault(candidate => string.Equals(candidate.Name, name, StringComparison.Ordinal));
        if (file is null)
        {
            Assert.Fail("The scaffold returned no file " + name + ".");
        }

        return file;
    }

    // Proves the four public members hold exactly these values, and that the tables are listed in this order.
    [Fact]
    public void Constants_Values_AreLiterals()
    {
        Assert.Equal("PromptToPixelsDbContext", ModelScaffolder.ContextName);
        Assert.Equal("PromptToPixels.Data.Persistence", ModelScaffolder.ModelNamespace);
        Assert.Equal("Npgsql.EntityFrameworkCore.PostgreSQL", ModelScaffolder.ProviderAssemblyName);
        string[] expected = ["jobs", "job_stages", "job_events"];
        Assert.Equal(expected, ModelScaffolder.Tables);
    }

    // Proves the scaffold returns exactly four files, one context and three entity classes, in ordinal order by name.
    [Fact]
    public void ScaffoldDatabase_FileNames_AreTheFourInOrdinalOrder()
    {
        string[] expected = ["Job.cs", "JobEvent.cs", "JobStage.cs", "PromptToPixelsDbContext.cs"];
        Assert.Equal(expected, Files.Select(file => file.Name));
    }

    // Proves every file declares the model namespace, so the context, the entity classes, and later hand-written partial
    // classes share one namespace.
    [Fact]
    public void ScaffoldDatabase_EveryFile_HoldsModelNamespace()
    {
        Assert.Equal(FileCount, Files.Count);
        foreach (GeneratedFile file in Files)
        {
            bool holdsNamespace = file.Text.Contains("namespace PromptToPixels.Data.Persistence", StringComparison.Ordinal);
            Assert.True(holdsNamespace, file.Name + " does not hold namespace PromptToPixels.Data.Persistence.");
        }
    }

    // Proves each file declares a partial class named like the file, so a hand-written part can be added beside it. The
    // word boundary keeps Job from matching JobEvent or JobStage.
    [Theory]
    [InlineData("Job")]
    [InlineData("JobEvent")]
    [InlineData("JobStage")]
    [InlineData("PromptToPixelsDbContext")]
    public void ScaffoldDatabase_File_DeclaresPartialClassOfItsName(string className)
    {
        GeneratedFile file = FileNamed(className + ".cs");

        bool declaresPartialClass = Regex.IsMatch(file.Text, "partial class " + className + "\\b", RegexOptions.CultureInvariant);

        Assert.True(declaresPartialClass, file.Name + " does not match partial class " + className + " with a word boundary.");
    }

    // Proves the context holds OnModelCreatingPartial, the hook through which hand-written code adds to the mapping.
    [Fact]
    public void ScaffoldDatabase_ContextFile_HoldsOnModelCreatingPartial()
    {
        GeneratedFile context = FileNamed("PromptToPixelsDbContext.cs");

        bool holdsHook = context.Text.Contains("OnModelCreatingPartial", StringComparison.Ordinal);

        Assert.True(holdsHook, context.Name + " does not hold OnModelCreatingPartial.");
    }

    // Proves no file holds OnConfiguring, a call to UseNpgsql, a connection string keyword, or the scratch name prefix,
    // so no connection detail of the database the model came from is written into the repository.
    [Fact]
    public void ScaffoldDatabase_EveryFile_HoldsNoConnectionDetail()
    {
        string[] fragments = ["OnConfiguring", "UseNpgsql", "Host=", "Server=", "Username=", "Password=", "p2p_test_"];

        Assert.Equal(FileCount, Files.Count);
        foreach (GeneratedFile file in Files)
        {
            foreach (string fragment in fragments)
            {
                bool holdsFragment = file.Text.Contains(fragment, StringComparison.Ordinal);
                Assert.False(holdsFragment, file.Name + " holds " + fragment + ".");
            }
        }
    }

    // Proves no file holds the password of the test connection string. The password is never put into a message: the
    // failure names the file only. A missing password cannot leak, and Contains with an empty text would always be true.
    [Fact]
    public void ScaffoldDatabase_EveryFile_HoldsNoTestPassword()
    {
        string password = new NpgsqlConnectionStringBuilder(TestDatabaseSettings.Read().ConnectionString).Password ?? "";

        Assert.Equal(FileCount, Files.Count);
        foreach (GeneratedFile file in Files)
        {
            bool holdsPassword = password.Length > 0 && file.Text.Contains(password, StringComparison.Ordinal);
            Assert.False(holdsPassword, file.Name + " holds the password of the test connection string.");
        }
    }

    // Proves no file mentions the journal table or a class for it, so the table filter left it out of the model.
    [Fact]
    public void ScaffoldDatabase_EveryFile_LeavesOutJournal()
    {
        string[] fragments = ["schema_journal", "SchemaJournal"];

        Assert.Equal(FileCount, Files.Count);
        foreach (GeneratedFile file in Files)
        {
            foreach (string fragment in fragments)
            {
                bool holdsFragment = file.Text.Contains(fragment, StringComparison.Ordinal);
                Assert.False(holdsFragment, file.Name + " holds " + fragment + ".");
            }
        }
    }

    // Proves no file holds a mapping attribute or the data annotations namespace, so the whole mapping is in the context.
    [Fact]
    public void ScaffoldDatabase_EveryFile_HoldsNoDataAnnotations()
    {
        string[] fragments = ["[Table(", "[Column(", "[Key]", "[ForeignKey(", "DataAnnotations"];

        Assert.Equal(FileCount, Files.Count);
        foreach (GeneratedFile file in Files)
        {
            foreach (string fragment in fragments)
            {
                bool holdsFragment = file.Text.Contains(fragment, StringComparison.Ordinal);
                Assert.False(holdsFragment, file.Name + " holds " + fragment + ".");
            }
        }
    }

    // Proves the column requested_by of jobs becomes a property RequestedBy of type string?, so the default name
    // conversion and nullable reference types are both on.
    [Fact]
    public void ScaffoldDatabase_JobFile_HoldsNullableRequestedBy()
    {
        GeneratedFile job = FileNamed("Job.cs");

        bool holdsProperty = job.Text.Contains("string? RequestedBy", StringComparison.Ordinal);

        Assert.True(holdsProperty, job.Name + " does not hold string? RequestedBy.");
    }

    // Proves a second scaffold, from another scratch database made by ScaffoldAsync, returns the same names and, name by
    // name, the same text with an ordinal comparison. So the output does not depend on the database's name or the run.
    [Fact]
    public async Task ScaffoldAsync_SecondScaffold_EqualsFixtureFiles()
    {
        ModelScaffoldResult result = await ModelScaffolder.ScaffoldAsync(
            TestDatabaseSettings.Read().ConnectionString,
            FixedTime.Value,
            TestContext.Current.CancellationToken);
        IReadOnlyList<GeneratedFile> second = result.Files;

        Assert.Equal(Files.Select(file => file.Name), second.Select(file => file.Name));
        for (int i = 0; i < Files.Count; i++)
        {
            bool sameText = string.Equals(Files[i].Text, second[i].Text, StringComparison.Ordinal);
            Assert.True(sameText, "The text of " + Files[i].Name + " differs between two scaffolds.");
        }
    }

    // Proves a null connection string is refused with ArgumentNullException naming it.
    [Fact]
    public void ScaffoldDatabase_NullConnectionString_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>("connectionString", () => ModelScaffolder.ScaffoldDatabase(null!));
    }

    // Proves an empty connection string, and one of a single space, are refused with exactly ArgumentException naming it.
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void ScaffoldDatabase_EmptyOrBlankConnectionString_ThrowsArgumentException(string connectionString)
    {
        Assert.Throws<ArgumentException>("connectionString", () => ModelScaffolder.ScaffoldDatabase(connectionString));
    }

    // Proves a null server connection string is refused with ArgumentNullException naming it, by the scratch database
    // code, before anything is created.
    [Fact]
    public async Task ScaffoldAsync_NullServerConnectionString_ThrowsArgumentNullException()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(
            "serverConnectionString",
            () => ModelScaffolder.ScaffoldAsync(null!, FixedTime.Value, TestContext.Current.CancellationToken));
    }

    // Proves an empty server connection string, and one of a single space, are refused with exactly ArgumentException
    // naming it, by the scratch database code, before anything is created.
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public async Task ScaffoldAsync_EmptyOrBlankServerConnectionString_ThrowsArgumentException(string serverConnectionString)
    {
        await Assert.ThrowsAsync<ArgumentException>(
            "serverConnectionString",
            () => ModelScaffolder.ScaffoldAsync(serverConnectionString, FixedTime.Value, TestContext.Current.CancellationToken));
    }

    // Proves a null database is refused with ArgumentNullException naming it.
    [Fact]
    public async Task ScaffoldAndDropAsync_NullDatabase_ThrowsArgumentNullException()
    {
        await Assert.ThrowsAsync<ArgumentNullException>("database", () => ModelScaffolder.ScaffoldAndDropAsync(null!));
    }
}
