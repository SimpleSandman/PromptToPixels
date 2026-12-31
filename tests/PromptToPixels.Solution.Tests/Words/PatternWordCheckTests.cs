using System.Globalization;

using Xunit;

namespace PromptToPixels.Solution.Tests.Words;

/// <summary>
/// Tests PatternWordCheck on sample lines and paths, and uses it to scan every README of the repository: none holds one of
/// the four pattern terms that the project-readme skill puts off limits.
/// </summary>
/// <remarks>
/// Interview angle: keeping documentation honest with a test. A pattern name in a README is a claim about the code, and
/// four such names would claim what this code does not have. A reviewer can miss one word in a long file, and this scan
/// does not. The sample lines below hold the terms in one piece, which is fine, because the scan reads READMEs and no C#
/// file.
/// </remarks>
public class PatternWordCheckTests
{
    // Proves each of the four terms is found, one of them written with capital letters, and that a term in its plural is
    // found too.
    [Theory]
    [InlineData("The stage change is a domain event.")]
    [InlineData("A domain service picks the seed.")]
    [InlineData("The Api is its own Bounded Context.")]
    [InlineData("The README keeps the ubiquitous language.")]
    [InlineData("The job raises two domain events.")]
    public void HitLines_OneLine_ReportsTheTerm(string line)
    {
        int[] expected = [1];
        Assert.Equal(expected, PatternWordCheck.HitLines(line));
    }

    // Proves only a whole term counts: the word "event" alone is the code's own word and stays allowed, and so do both
    // words of a term that stand apart from each other.
    [Theory]
    [InlineData("The job records an event for each status change.")]
    [InlineData("The context of the call is bounded by the request.")]
    public void HitLines_OneLine_IsNotReported(string line)
    {
        Assert.Empty(PatternWordCheck.HitLines(line));
    }

    // Shows a known limit, which the README of this project states: a term whose two words stand on two lines is not found,
    // because the check works line by line.
    [Fact]
    public void HitLines_TermCutByALineEnd_IsNotReported()
    {
        // The line feed, built from its number so that no escape sequence is typed into this file.
        const char lineFeed = (char)10;
        string text = "The stage change is a domain" + lineFeed + "event of the job.";

        Assert.Empty(PatternWordCheck.HitLines(text));
    }

    // Proves IsReadme takes a README in the root and in a folder, also with its name in lower case, and leaves out one
    // under bin, one under .git, and a Markdown file with another name.
    [Theory]
    [InlineData("README.md", true)]
    [InlineData("src/A/README.md", true)]
    [InlineData("src/A/readme.md", true)]
    [InlineData("src/A/bin/README.md", false)]
    [InlineData(".git/README.md", false)]
    [InlineData("src/A/NOTES.md", false)]
    public void IsReadme_RelativePath_TakesOnlyReadmeFilesOutsideBuildOutput(string relativePath, bool expected)
    {
        Assert.Equal(expected, PatternWordCheck.IsReadme(relativePath));
    }

    // Proves no README of the repository holds one of the four terms. The failure lists each such line as the file's path
    // from the repository root with forward slashes, a colon, and the line number, and never the text of the line.
    [Fact]
    public void Readmes_PatternWords_AreAbsent()
    {
        List<string> hits = [];
        foreach ((string relativePath, string text) in Readmes())
        {
            foreach (int number in PatternWordCheck.HitLines(text))
            {
                hits.Add(relativePath + ":" + number.ToString(CultureInfo.InvariantCulture));
            }
        }

        string message = "README lines that hold a term the project-readme skill puts off limits:" + Environment.NewLine
            + string.Join(Environment.NewLine, hits);
        Assert.True(hits.Count == 0, message);
    }

    // Proves the same scan reaches the READMEs: the one in the repository root and the one of this project are among the
    // files read, so a scan that reaches nothing cannot make the test above pass.
    [Fact]
    public void Readmes_AreFound()
    {
        string[] paths = Readmes().Select(readme => readme.RelativePath).ToArray();

        Assert.Contains("README.md", paths);
        Assert.Contains("tests/PromptToPixels.Solution.Tests/README.md", paths);
    }

    // Every README of the repository, as its path from the root and its text. Fails with a fixed sentence when the
    // repository root is not found.
    private static IReadOnlyList<(string RelativePath, string Text)> Readmes()
    {
        string? root = SolutionRoot.Find(AppContext.BaseDirectory, File.Exists);
        if (root is null)
        {
            Assert.Fail("PromptToPixels.slnx was not found above the test output folder.");
        }

        return SourceFiles.Read(root, string.Empty, PatternWordCheck.IsReadme);
    }
}
