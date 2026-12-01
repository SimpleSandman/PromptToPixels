using Xunit;

namespace PromptToPixels.Data.Tests.RepoFiles;

/// <summary>
/// Tests the two committed repository files, compose.yaml and .env.example, as text: that they agree with each other,
/// that the template holds no value, and that each decided setting of the Compose file is present and each rejected one
/// absent.
/// </summary>
/// <remarks>
/// Interview angle: configuration is code, so it gets tests. A Compose file is easy to change by accident, and the
/// change only shows when a container starts. These tests pin each decided line whole (the exact image, the loopback
/// port, the data path of PostgreSQL 18, the memory limit, and the health check), refuse fragments that were decided
/// against, and check that the template and the Compose file name the same variables, so a renamed variable cannot leave
/// Compose without its password.
/// </remarks>
public class RepoFilesTests
{
    // The line feed, built from its number so that no escape sequence is typed into this file.
    private const char LineFeed = (char)10;

    // Proves the Compose file refers to at least one variable with braces, and that each one has an entry in the
    // template, so a copy of the template gives Compose every variable it reads.
    [Fact]
    public void ComposeBracedReferences_EachOne_IsATemplateEntry()
    {
        ComposeVariables references = ComposeReferences();
        IEnumerable<string> entryNames = Template().Entries.Select(entry => entry.Name);

        Assert.NotEmpty(references.Braced);
        foreach (string name in references.Braced)
        {
            Assert.Contains(name, entryNames);
        }
    }

    // Proves the template has at least one entry and that every value is empty, so the committed file holds no password
    // and an unedited copy stops Compose instead of starting a database with a known password.
    [Fact]
    public void TemplateEntries_Values_AreAllEmpty()
    {
        IReadOnlyList<EnvEntry> entries = Template().Entries;

        Assert.NotEmpty(entries);
        Assert.All(entries, entry => Assert.Equal("", entry.Value));
    }

    // Proves every entry of the template is referred to by the Compose file with braces, so the template holds no
    // variable that nothing reads.
    [Fact]
    public void TemplateEntries_EachOne_IsReferencedWithBraces()
    {
        ComposeVariables references = ComposeReferences();

        foreach (EnvEntry entry in Template().Entries)
        {
            Assert.Contains(entry.Name, references.Braced);
        }
    }

    // Proves the Compose file writes no reference without braces.
    [Fact]
    public void ComposeReferences_Unbraced_AreNone()
    {
        Assert.Empty(ComposeReferences().Unbraced);
    }

    // Proves the template has no malformed line and no name twice.
    [Fact]
    public void Template_Lines_AreWellFormedAndUnique()
    {
        EnvTemplate template = Template();

        Assert.Empty(template.MalformedLines);
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (EnvEntry entry in template.Entries)
        {
            Assert.True(seen.Add(entry.Name), "The template names " + entry.Name + " twice.");
        }
    }

    // Proves the password is read with the form that makes Compose stop when the variable is missing or empty.
    [Fact]
    public void ComposePassword_Reference_StopsComposeWhenMissing()
    {
        string joined = string.Join(LineFeed, ComposeCodeLines());

        Assert.Contains("${POSTGRES_PASSWORD:?", joined, StringComparison.Ordinal);
    }

    // Proves each decided line is one of the Compose file's code lines, compared whole after trimming.
    [Theory]
    [InlineData("name: prompttopixels")]
    [InlineData("image: postgres:18.7-trixie")]
    [InlineData("POSTGRES_USER: prompttopixels")]
    [InlineData("POSTGRES_DB: prompttopixels")]
    [InlineData("- \"127.0.0.1:5432:5432\"")]
    [InlineData("- postgres-data:/var/lib/postgresql")]
    [InlineData("mem_limit: 1g")]
    [InlineData("""test: ["CMD", "pg_isready", "-h", "127.0.0.1", "-U", "prompttopixels", "-d", "prompttopixels"]""")]
    [InlineData("interval: 5s")]
    [InlineData("timeout: 5s")]
    [InlineData("retries: 5")]
    [InlineData("start_period: 30s")]
    public void ComposeCodeLines_DecidedLine_IsPresentWhole(string line)
    {
        Assert.Contains(line, ComposeCodeLines());
    }

    // Proves no code line holds a fragment that was decided against: a restart policy, a start interval, a port open on
    // every address, the data path of PostgreSQL 17 and below, and a deploy section.
    [Theory]
    [InlineData("restart")]
    [InlineData("start_interval")]
    [InlineData("0.0.0.0")]
    [InlineData("/var/lib/postgresql/data")]
    [InlineData("deploy:")]
    public void ComposeCodeLines_RejectedFragment_IsAbsent(string fragment)
    {
        Assert.DoesNotContain(ComposeCodeLines(), line => line.Contains(fragment, StringComparison.Ordinal));
    }

    // The code lines of compose.yaml: every line, trimmed, except empty lines and comments.
    private static IReadOnlyList<string> ComposeCodeLines()
    {
        return RepoFileText.CodeLines(RepoFileText.Read("compose.yaml"));
    }

    // The variable references in the code lines of compose.yaml, joined with line feeds.
    private static ComposeVariables ComposeReferences()
    {
        return ComposeVariables.Find(string.Join(LineFeed, ComposeCodeLines()));
    }

    // The parsed lines of .env.example.
    private static EnvTemplate Template()
    {
        return EnvTemplate.Parse(RepoFileText.Read(".env.example"));
    }
}
