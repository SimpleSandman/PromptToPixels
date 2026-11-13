using System.Text.RegularExpressions;

using Xunit;

namespace PromptToPixels.Integrations.Tests;

/// <summary>
/// Guards the fixture files against leaking a real Windows user profile path, such as the ones in ComfyUI's argv.
/// </summary>
/// <remarks>
/// Interview angle: privacy as a regression test. Fixtures are captured on a real machine, so a new capture can
/// bring in a local path that contains a username. A review can miss that, but this test won't. It scans every
/// fixture file for a user profile folder and allows only the placeholder C:\Users\example\. A second test feeds the
/// detector known paths, so a broken pattern can't make the scan pass by finding nothing. No real username appears
/// in this file, and a failure names only the file, so the username doesn't end up in a CI log either.
/// </remarks>
public partial class FixturePrivacyTests
{
    // The only user folder name a fixture may contain. The fixtures are sanitized by replacing the real profile folder
    // with C:\Users\example\ (see the Fixtures section of the README).
    private const string AllowedUserFolder = "example";

    // A drive letter, a separator, "Users", a separator, then the folder name up to the next separator, quote, or
    // whitespace. A separator is "\" in plain text, "\\" in JSON text (where each backslash is escaped), or "/". Case
    // is ignored because Windows paths are not case sensitive. Any drive letter counts, not only C:.
    [GeneratedRegex(@"[A-Za-z]:(?:\\{1,2}|/)Users(?:\\{1,2}|/)([^\\/""\s]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UserFolderPattern();

    // Returns the user folder name of every user profile path in the text, in order of appearance.
    private static List<string> FindUserFolders(string text)
    {
        return UserFolderPattern().Matches(text).Select(match => match.Groups[1].Value).ToList();
    }

    // Proves no fixture file contains a user profile path other than C:\Users\example\. The scan covers every file the
    // build copied from Fixtures\ (the csproj copies Fixtures\**), and there must be at least two, so a missing or
    // empty folder can't pass. The full fixture has sanitized paths in argv, so the scan must also find "example" in
    // it. That shows the pattern matches the JSON-escaped form the file really uses.
    [Fact]
    public void FixtureFiles_HaveNoUserFolderOtherThanExample()
    {
        string fixturesFolder = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        string[] files = Directory.GetFiles(fixturesFolder, "*", SearchOption.AllDirectories);

        List<string> leakingFiles = files
            .Where(file => FindUserFolders(File.ReadAllText(file)).Any(folder => folder != AllowedUserFolder))
            .Select(file => Path.GetRelativePath(fixturesFolder, file))
            .ToList();

        Assert.True(files.Length >= 2, $"Expected at least 2 fixture files, found {files.Length}.");
        Assert.Empty(leakingFiles);
        Assert.Contains(AllowedUserFolder, FindUserFolders(File.ReadAllText(Path.Combine(fixturesFolder, "system_stats.full.json"))));
    }

    // Proves the detector finds the user folder in every form a path can take in a fixture: JSON-escaped backslashes,
    // plain backslashes, forward slashes, lowercase, another drive, and a bare profile folder at the end of a JSON
    // string. Without this, a broken pattern would find nothing and the scan above would pass vacuously.
    // "someone" is a placeholder, not a real username.
    [Theory]
    [InlineData("""{"argv": ["C:\\Users\\someone\\AppData\\x.yaml"]}""", "someone")]
    [InlineData(@"C:\Users\someone\AppData", "someone")]
    [InlineData("C:/Users/someone/AppData", "someone")]
    [InlineData(@"c:\users\someone\appdata", "someone")]
    [InlineData(@"D:\Users\someone\AppData", "someone")]
    [InlineData("""{"home": "C:\\Users\\someone"}""", "someone")]
    [InlineData("""{"argv": ["C:\\Users\\example\\AppData\\x.yaml"]}""", "example")]
    public void FindUserFolders_SeesEveryPathForm(string text, string expectedFolder)
    {
        Assert.Equal(expectedFolder, Assert.Single(FindUserFolders(text)));
    }
}