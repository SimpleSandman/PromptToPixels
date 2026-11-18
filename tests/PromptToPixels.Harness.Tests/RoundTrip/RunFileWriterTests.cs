using System.Text;

using PromptToPixels.Harness.Measurements;
using PromptToPixels.Harness.RoundTrip;
using PromptToPixels.Harness.Thresholds;

using Xunit;

namespace PromptToPixels.Harness.Tests.RoundTrip;

/// <summary>
/// Tests RunFileWriter.Write against the real file system: the two file names and their exact bytes, creating a missing
/// folder, refusing to overwrite, refusing an unsafe run id, and creating nothing when the input is refused.
/// </summary>
/// <remarks>
/// Interview angle: write paths that fail safe. Output files are evidence of a run, so the writer never overwrites one,
/// never lets a run id act as a path ("../x"), and builds both outputs in memory before it creates anything, so a bad
/// row or summary can't leave half a run on disk that then blocks a rerun. Every refusal test checks the disk afterwards,
/// not only the exception. All files go into a folder under the test output folder, named with a new GUID, which is
/// removed in Dispose, so nothing is written anywhere else.
/// </remarks>
public sealed class RunFileWriterTests : IDisposable
{
    private const string Run = "20261117T153012Z";

    // This instance's folder under the test output folder. Made in the constructor, removed with everything in it in
    // Dispose.
    private readonly string _root = Path.Combine(AppContext.BaseDirectory, "run-file-writer-" + Guid.NewGuid().ToString("N"));

    /// <summary>Creates this instance's folder.</summary>
    public RunFileWriterTests()
    {
        Directory.CreateDirectory(_root);
    }

    /// <summary>Removes this instance's folder and every file in it.</summary>
    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    // A folder inside this instance's folder that does not exist yet, for tests that must show nothing was created.
    private string MissingFolder => Path.Combine(_root, "out");

    // A summary with the given run id. The stack fields hold RunMetadata.NotRecorded, as a run that collected none would.
    private static RunSummary Summary(string runId = Run)
    {
        return new RunSummary(
            RunId: runId,
            StartedUtc: new DateTimeOffset(2026, 11, 17, 15, 30, 12, TimeSpan.Zero),
            ForcedFailure: false,
            Stack: new RunMetadata(
                RunMetadata.NotRecorded,
                RunMetadata.NotRecorded,
                RunMetadata.NotRecorded,
                RunMetadata.NotRecorded,
                RunMetadata.NotRecorded,
                RunMetadata.NotRecorded,
                8192),
            Thresholds: HarnessThresholds.Default,
            Passed: true,
            Violations: [],
            LlmLoadSkipped: false,
            ErrorType: null);
    }

    // Two rows of the same run, with readable values.
    private static List<MeasurementRow> Rows()
    {
        DateTimeOffset timestamp = new(2026, 11, 17, 15, 31, 0, TimeSpan.Zero);
        return
        [
            new MeasurementRow(Run, 1, RoundTripSteps.AfterFree, timestamp, 5_000_000_000, 300_000_000, 16_000_000_000, null, null, "ok"),
            new MeasurementRow(Run, 1, RoundTripSteps.LlmLoaded, timestamp, 12_000_000_000, 500_000_000, 17_000_000_000, null, TimeSpan.FromSeconds(5), "ok"),
        ];
    }

    // The bytes a writer puts into a stream, for comparing with a file.
    private static byte[] BytesOf(Action<Stream> write)
    {
        using MemoryStream stream = new();
        write(stream);
        return stream.ToArray();
    }

    // Checks that a folder that should not have been created does not exist, and that this instance's folder is empty.
    private void AssertNothingCreated()
    {
        Assert.False(Directory.Exists(MissingFolder), "The output folder was created.");
        Assert.Empty(Directory.EnumerateFileSystemEntries(_root));
    }

    // Proves the two files are named <run id>.csv and <run id>.json, sit in the given folder, are returned in that order,
    // and are the only files written.
    [Fact]
    public void Write_CreatesBothFiles_NamedByRunId()
    {
        RunFiles files = RunFileWriter.Write(_root, Summary(), Rows());

        Assert.Equal(new RunFiles(Path.Combine(_root, Run + ".csv"), Path.Combine(_root, Run + ".json")), files);
        Assert.Equal(
            [files.CsvPath, files.JsonPath],
            Directory.GetFiles(_root).Order(StringComparer.Ordinal));
    }

    // Proves the CSV file holds exactly what CsvMeasurementWriter writes for the same rows: no BOM, CRLF, same text.
    [Fact]
    public void Write_CsvBytes_EqualCsvMeasurementWriterOutput()
    {
        RunFiles files = RunFileWriter.Write(_root, Summary(), Rows());

        Assert.Equal(BytesOf(stream => CsvMeasurementWriter.Write(stream, Rows())), File.ReadAllBytes(files.CsvPath));
    }

    // Proves the JSON file holds exactly what RunSummaryWriter writes for the same summary.
    [Fact]
    public void Write_JsonBytes_EqualRunSummaryWriterOutput()
    {
        RunFiles files = RunFileWriter.Write(_root, Summary(), Rows());

        Assert.Equal(BytesOf(stream => RunSummaryWriter.Write(stream, Summary())), File.ReadAllBytes(files.JsonPath));
    }

    // Proves zero rows still give a CSV file, holding the header line only, so a run that recorded nothing is visible.
    [Fact]
    public void Write_NoRows_CsvHasHeaderOnly()
    {
        RunFiles files = RunFileWriter.Write(_root, Summary(), []);

        Assert.Equal(Encoding.UTF8.GetBytes(CsvMeasurementWriter.Header + "\r\n"), File.ReadAllBytes(files.CsvPath));
    }

    // Proves the writer does not compare the rows' run id with the summary's: rows of another run are written as they
    // are, into the file named by the summary's run id. The other id is in the CSV text, and the bytes equal
    // CsvMeasurementWriter's output for the same rows.
    [Fact]
    public void Write_RowsWithAnotherRunId_WritesThemUnchanged()
    {
        const string otherRun = "20991231T235959Z";
        List<MeasurementRow> rows = Rows().Select(row => row with { RunId = otherRun }).ToList();

        RunFiles files = RunFileWriter.Write(_root, Summary(), rows);

        Assert.Equal(Path.Combine(_root, Run + ".csv"), files.CsvPath);
        Assert.Contains(otherRun, File.ReadAllText(files.CsvPath), StringComparison.Ordinal);
        Assert.Equal(BytesOf(stream => CsvMeasurementWriter.Write(stream, rows)), File.ReadAllBytes(files.CsvPath));
    }

    // Proves a missing folder, two levels deep, is created and receives both files.
    [Fact]
    public void Write_MissingDirectory_IsCreated()
    {
        string folder = Path.Combine(_root, "nested", "out");

        RunFiles files = RunFileWriter.Write(folder, Summary(), Rows());

        Assert.True(File.Exists(files.CsvPath), "The CSV file was not written.");
        Assert.True(File.Exists(files.JsonPath), "The JSON file was not written.");
        Assert.Equal(folder, Path.GetDirectoryName(files.CsvPath));
    }

    // Proves an existing CSV stops the write with the exact IOException message: the old CSV keeps its content and no
    // JSON is written beside it.
    [Fact]
    public void Write_ExistingCsv_ThrowsAndWritesNothing()
    {
        string csvPath = Path.Combine(_root, Run + ".csv");
        File.WriteAllText(csvPath, "existing");

        IOException ex = Assert.Throws<IOException>(() => RunFileWriter.Write(_root, Summary(), Rows()));

        Assert.Equal($"Run \"{Run}\" already has output files.", ex.Message);
        Assert.Equal("existing", File.ReadAllText(csvPath));
        Assert.False(File.Exists(Path.Combine(_root, Run + ".json")), "A JSON file was written beside the existing CSV.");
    }

    // Proves an existing JSON stops the write too, checked before the CSV is written: the old JSON keeps its content and
    // no CSV is written beside it.
    [Fact]
    public void Write_ExistingJson_ThrowsAndWritesNothing()
    {
        string jsonPath = Path.Combine(_root, Run + ".json");
        File.WriteAllText(jsonPath, "existing");

        IOException ex = Assert.Throws<IOException>(() => RunFileWriter.Write(_root, Summary(), Rows()));

        Assert.Equal($"Run \"{Run}\" already has output files.", ex.Message);
        Assert.Equal("existing", File.ReadAllText(jsonPath));
        Assert.False(File.Exists(Path.Combine(_root, Run + ".csv")), "A CSV file was written beside the existing JSON.");
    }

    // Proves a run id that is not exactly yyyyMMddTHHmmssZ is refused before the disk is touched: a parent-folder escape,
    // a nested path, an empty id, an id that already ends in ".csv", and a valid id with a trailing newline.
    [Theory]
    [InlineData("../x")]
    [InlineData("a/b")]
    [InlineData("")]
    [InlineData("20261117T153012Z.csv")]
    [InlineData("20261117T153012Z\n")]
    public void Write_UnsafeRunId_ThrowsAndCreatesNothing(string runId)
    {
        ArgumentException ex = Assert.Throws<ArgumentException>("summary", () => RunFileWriter.Write(MissingFolder, Summary(runId), Rows()));

        Assert.StartsWith("The run id is not in the form yyyyMMddTHHmmssZ.", ex.Message);
        AssertNothingCreated();
    }

    // Proves a null folder is an ArgumentNullException naming "directory".
    [Fact]
    public void Write_NullDirectory_Throws()
    {
        Assert.Throws<ArgumentNullException>("directory", () => RunFileWriter.Write(null!, Summary(), Rows()));
    }

    // Proves an empty folder is an ArgumentException naming "directory": an empty string names no folder.
    [Fact]
    public void Write_EmptyDirectory_Throws()
    {
        Assert.Throws<ArgumentException>("directory", () => RunFileWriter.Write(string.Empty, Summary(), Rows()));
    }

    // Proves a null summary is an ArgumentNullException naming "summary".
    [Fact]
    public void Write_NullSummary_Throws()
    {
        Assert.Throws<ArgumentNullException>("summary", () => RunFileWriter.Write(_root, null!, Rows()));
    }

    // Proves null rows are an ArgumentNullException naming "rows".
    [Fact]
    public void Write_NullRows_Throws()
    {
        Assert.Throws<ArgumentNullException>("rows", () => RunFileWriter.Write(_root, Summary(), null!));
    }

    // Proves a summary RunSummaryWriter refuses (here, a null stack) fails before anything is created: no folder and no
    // CSV, even though the rows alone could have been written.
    [Fact]
    public void Write_SummaryTheWriterRejects_ThrowsAndCreatesNothing()
    {
        ArgumentException ex = Assert.Throws<ArgumentException>(
            "summary",
            () => RunFileWriter.Write(MissingFolder, Summary() with { Stack = null! }, Rows()));

        Assert.StartsWith("RunSummary.Stack is null.", ex.Message);
        AssertNothingCreated();
    }

    // Proves a null row fails before anything is created: no folder and no half-written CSV that would make a rerun with
    // the same run id fail as "already has output files".
    [Fact]
    public void Write_NullRow_ThrowsAndCreatesNothing()
    {
        List<MeasurementRow> rows = Rows();
        rows.Add(null!);

        Assert.Throws<ArgumentNullException>("row", () => RunFileWriter.Write(MissingFolder, Summary(), rows));
        AssertNothingCreated();
    }
}
