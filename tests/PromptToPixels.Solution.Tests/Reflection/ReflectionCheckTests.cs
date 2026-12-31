using System.Globalization;

using PromptToPixels.Solution.Tests.CatalogReads;

using Xunit;

namespace PromptToPixels.Solution.Tests.Reflection;

/// <summary>
/// Tests ReflectionCheck on sample lines, and uses it to scan every C# file under src and tests: reflection stands only in
/// the files that KnownReflection lists, on exactly as many lines as it says.
/// </summary>
/// <remarks>
/// Interview angle: holding a line without a rewrite first. New code here uses no reflection, but some older files do. A
/// guard that demanded zero could not be switched on before all of them were changed. This one records what exists as a
/// count for each file and fails on any difference, so nothing new gets in, and a retired use has to be taken off the
/// list. The check reads text and not the compiled program, because a test that inspected types would break the rule it
/// guards. Every sample that holds a text the check looks for has one tilde inside it, and the test takes the tilde out
/// before the call, so the scan does not report this file.
/// </remarks>
public class ReflectionCheckTests
{
    // Proves each text the check looks for is found: one sample line for each form, in the order of the list, and as the
    // last row a typeof whose closing parenthesis is followed by a dot. Each sample holds one of them only, so a form that
    // is taken off the list or misspelled fails its own row.
    [Theory]
    [InlineData("using System.Refl~ection;")]
    [InlineData("object made = Activ~ator.CreateInstance(type)!;")]
    [InlineData("string name = type.Assem~bly.GetName().Name!;")]
    [InlineData("Type? parent = type.Base~Type;")]
    [InlineData("bool closed = type.IsSea~led;")]
    [InlineData("bool fits = contract.IsAssignable~From(type);")]
    [InlineData("var methods = type.GetMeth~ods();")]
    [InlineData("var constructors = type.GetConstruc~tors();")]
    [InlineData("var members = type.GetMem~bers();")]
    [InlineData("var interfaces = type.GetInter~faces();")]
    [InlineData("var attribute = type.GetCustom~Attribute<ObsoleteAttribute>();")]
    [InlineData("var types = assembly.GetExported~Types();")]
    [InlineData("var field = type.GetFi~eld(name);")]
    [InlineData("var fields = type.GetFi~elds();")]
    [InlineData("string name = typeo~f(Job).Name;")]
    public void HitLines_OneLine_ReportsTheForm(string sample)
    {
        int[] expected = [1];
        Assert.Equal(expected, ReflectionCheck.HitLines(WithoutTildes(sample)));
    }

    // Proves every typeof of a line is looked at: the first is followed by a comma, the second by a dot, and the line is
    // reported.
    [Fact]
    public void HitLines_SecondTypeofOnALine_IsReported()
    {
        string line = WithoutTildes("Assert.Equal(typeof(Job), typeo~f(JobStage).Name);");

        int[] expected = [1];
        Assert.Equal(expected, ReflectionCheck.HitLines(line));
    }

    // Proves the check leaves alone what only looks like reflection: a property of a JSON element, the properties of an EF
    // Core entity type, a typed read from a data reader, a typeof as an argument, two asserts that name a type as a type
    // argument, and nameof. It also skips a comment line and an indented documentation comment, though each names a text
    // the check looks for, and a typeof with no closing parenthesis on its line.
    [Theory]
    [InlineData("string id = root.GetProperty(name).GetString()!;")]
    [InlineData("int count = entity.GetProperties().Count();")]
    [InlineData("long value = reader.GetFieldValue<long>(0);")]
    [InlineData("Assert.Equal(typeof(ArgumentException), caught.GetType());")]
    [InlineData("Assert.IsType<JobStage>(stage);")]
    [InlineData("Assert.IsAssignableFrom<Exception>(caught);")]
    [InlineData("string name = nameof(Job.Status);")]
    [InlineData("// This class reads System.Refl~ection to find the attribute.")]
    [InlineData("    /// The old test read typeo~f(Job).Name for this.")]
    [InlineData("Type first = typeof(")]
    public void HitLines_OneLine_IsNotReported(string sample)
    {
        Assert.Empty(ReflectionCheck.HitLines(WithoutTildes(sample)));
    }

    // Proves reflection stands only where it is listed. In every C# file under src and tests, outside bin and obj folders,
    // the number of lines with reflection equals the file's count in KnownReflection, and 0 when the file is not listed. A
    // listed file that was not read is a difference as well. The listed files must each show their count, so a scan that
    // reads nothing fails. The failure gives one line for each difference, with the path, both numbers, and the line
    // numbers, and never the text of a line.
    [Fact]
    public void Sources_Reflection_IsOnlyWhereListed()
    {
        string root = RepositoryRoot();
        List<(string RelativePath, string Text)> sources =
        [
            .. SourceFiles.Read(root, "src", CatalogReadCheck.IsScanned),
            .. SourceFiles.Read(root, "tests", CatalogReadCheck.IsScanned),
        ];

        List<string> differences = [];
        foreach ((string relativePath, string text) in sources)
        {
            IReadOnlyList<int> hitLines = ReflectionCheck.HitLines(text);
            int listed = KnownReflection.Lines.GetValueOrDefault(relativePath);
            if (hitLines.Count != listed)
            {
                differences.Add(string.Create(
                    CultureInfo.InvariantCulture,
                    $"{relativePath} found {hitLines.Count} listed {listed} lines {string.Join(", ", hitLines)}"));
            }
        }

        HashSet<string> readPaths = new(sources.Select(source => source.RelativePath), StringComparer.Ordinal);
        foreach (string path in KnownReflection.Lines.Keys.Where(path => !readPaths.Contains(path)))
        {
            differences.Add(path + " is listed and was not among the files read");
        }

        string message = "Files whose lines with reflection differ from KnownReflection:" + Environment.NewLine
            + string.Join(Environment.NewLine, differences);
        Assert.True(differences.Count == 0, message);
    }

    // Takes the tilde out of a sample, which gives the line the check is meant to see.
    private static string WithoutTildes(string sample)
    {
        return sample.Replace("~", string.Empty, StringComparison.Ordinal);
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
