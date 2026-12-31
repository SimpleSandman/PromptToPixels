using PromptToPixels.Solution.Tests.CatalogReads;

using Xunit;

namespace PromptToPixels.Solution.Tests.References;

/// <summary>
/// Compares ReferenceTable with the repository: the project files under src hold exactly the references that their rows
/// list, only the wiring files of a host name its adapter in code, and this test project references no other project.
/// </summary>
/// <remarks>
/// Interview angle: an architecture rule that fails a test instead of waiting for a review. Code that compiles does not
/// show that the core knows nothing of the database. The table says it, and these tests hold the project files to it.
/// References alone do not show where a host uses its adapter, so a second scan allows the adapter's namespace in the
/// wiring file only. Each guard has a control beside it, so a scan that reaches no file cannot pass. The files are read in
/// place and never changed.
/// </remarks>
public class ReferenceTableTests
{
    // The end of a project file's name.
    private const string ProjectFileExtension = ".csproj";

    // Proves the project files under src and the table say the same: the same projects, the same references, and no package
    // in a project whose row allows none. The failure lists one sentence for each difference.
    [Fact]
    public void ProjectFiles_UnderSrc_MatchTheTable()
    {
        IReadOnlyList<string> differences = ReferenceCheck.Differences(ProjectFilesUnderSrc(), ReferenceTable.Rows);

        string message = "Differences between the project files under src and ReferenceTable:" + Environment.NewLine
            + string.Join(Environment.NewLine, differences);
        Assert.True(differences.Count == 0, message);
    }

    // Proves the same read reaches the project files and takes both kinds of reference from them: it finds six, the one of
    // Data holds a reference to Domain, and it holds at least one package.
    [Fact]
    public void ProjectFiles_UnderSrc_AreRead()
    {
        Dictionary<string, ProjectFileFacts> files = ProjectFilesUnderSrc();

        Assert.Equal(6, files.Count);
        Assert.Contains("PromptToPixels.Domain", files["PromptToPixels.Data"].ProjectNames);
        Assert.NotEmpty(files["PromptToPixels.Data"].PackageIds);
    }

    // Proves that in every project whose row lists wiring files, no other C# file names the adapter's namespace in a line
    // of code. The failure lists the project, the file's path from the project's folder, and the line number, and never the
    // text of the line.
    [Fact]
    public void Hosts_OnlyWiringFilesNameTheAdapterNamespace()
    {
        List<string> violations = [];
        foreach (ProjectRule rule in ReferenceTable.Rows.Where(rule => rule.WiringFiles is not null))
        {
            violations.AddRange(ReferenceCheck
                .HostViolations(rule, ProjectSources(rule.Name))
                .Select(entry => rule.Name + ": " + entry));
        }

        string message = "Lines of code that name an adapter's namespace outside the wiring files:" + Environment.NewLine
            + string.Join(Environment.NewLine, violations);
        Assert.True(violations.Count == 0, message);
    }

    // Proves every project whose row has an adapter namespace names it in at least one line of code, and in a wiring file
    // when the row lists any. The lines are found by the code that the guard above uses, called with an empty list of
    // wiring files, so that every file counts. A scan that reaches no file, or a row that no longer fits its project, fails
    // here.
    [Fact]
    public void Hosts_NameTheirAdapterNamespace()
    {
        List<string> missing = [];
        foreach (ProjectRule rule in ReferenceTable.Rows.Where(rule => rule.AdapterNamespace is not null))
        {
            ProjectRule noWiringFile = rule with { WiringFiles = [] };
            IReadOnlyList<(string RelativePath, string Text)> sources = ProjectSources(rule.Name);
            if (ReferenceCheck.HostViolations(noWiringFile, sources).Count == 0)
            {
                missing.Add(rule.Name + " names the namespace of its adapter in no line of code.");
            }

            if (rule.WiringFiles is null)
            {
                continue;
            }

            (string RelativePath, string Text)[] wiringSources = sources
                .Where(source => rule.WiringFiles.Contains(source.RelativePath, StringComparer.Ordinal))
                .ToArray();
            if (ReferenceCheck.HostViolations(noWiringFile, wiringSources).Count == 0)
            {
                missing.Add(rule.Name + " names the namespace of its adapter in no wiring file.");
            }
        }

        Assert.True(missing.Count == 0, string.Join(Environment.NewLine, missing));
    }

    // Proves this test project references no other project, so its tests have no tie to any one of them. Its package list
    // holds xunit.v3, which shows that the file was read.
    [Fact]
    public void OwnProjectFile_ReferencesNoProject()
    {
        string projectXml = File.ReadAllText(Path.Combine(
            RepositoryRoot(),
            "tests/PromptToPixels.Solution.Tests/PromptToPixels.Solution.Tests.csproj"));

        Assert.Empty(ProjectFileReferences.ProjectNames(projectXml));
        Assert.Contains("xunit.v3", ProjectFileReferences.PackageIds(projectXml));
    }

    // What every project file directly in a folder directly under src says, by the project's name.
    private static Dictionary<string, ProjectFileFacts> ProjectFilesUnderSrc()
    {
        Dictionary<string, ProjectFileFacts> files = new(StringComparer.Ordinal);
        IEnumerable<string> projectFiles = Directory
            .GetDirectories(Path.Combine(RepositoryRoot(), "src"))
            .SelectMany(folder => Directory.GetFiles(folder))
            .Where(file => file.EndsWith(ProjectFileExtension, StringComparison.Ordinal));
        foreach (string file in projectFiles)
        {
            string projectXml = File.ReadAllText(file);
            files.Add(
                Path.GetFileNameWithoutExtension(file),
                new(ProjectFileReferences.ProjectNames(projectXml), ProjectFileReferences.PackageIds(projectXml)));
        }

        return files;
    }

    // The C# files of one project under src, outside bin and obj folders, each with its path from the project's folder.
    private static IReadOnlyList<(string RelativePath, string Text)> ProjectSources(string projectName)
    {
        string folder = "src/" + projectName;
        return SourceFiles
            .Read(RepositoryRoot(), folder, CatalogReadCheck.IsScanned)
            .Select(source => (source.RelativePath[(folder.Length + 1)..], source.Text))
            .ToList();
    }

    // The real repository root, found from the test output folder. Fails with a fixed sentence when it is not found.
    private static string RepositoryRoot()
    {
        string? root = SolutionRoot.Find(AppContext.BaseDirectory, File.Exists);
        if (root is null)
        {
            Assert.Fail("PromptToPixels.slnx was not found above the test output folder.");
        }

        return root;
    }
}
