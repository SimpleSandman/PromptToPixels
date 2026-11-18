using System.Text.RegularExpressions;

using PromptToPixels.Harness.Measurements;

namespace PromptToPixels.Harness.RoundTrip;

/// <summary>
/// Writes one run's output into a folder: &lt;run id&gt;.csv with <see cref="CsvMeasurementWriter"/> and
/// &lt;run id&gt;.json with <see cref="RunSummaryWriter"/>.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>A run's output is evidence, so nothing is ever overwritten. Both paths are checked before either file is
/// written, and each file is opened with <see cref="FileMode.CreateNew"/>, which refuses a file that already exists.</item>
/// <item>The run id becomes a file name, so it must have the exact shape <see cref="RunId.FromUtc"/> produces. Anything
/// else, such as "../x", is refused before the disk is touched.</item>
/// <item>Both outputs are built in memory before the folder or any file is created. A row or summary the writers
/// refuse then leaves nothing behind that would block a rerun with the same run id.</item>
/// <item>Whether the rows carry the summary's run id is not checked.</item>
/// </list>
/// This is the Harness's only file I/O.
/// </remarks>
public static partial class RunFileWriter
{
    /// <summary>Writes &lt;run id&gt;.csv and &lt;run id&gt;.json into <paramref name="directory"/>, creating it when it is missing.</summary>
    /// <param name="directory">The output folder.</param>
    /// <param name="summary">The run summary. Its <see cref="RunSummary.RunId"/> names both files.</param>
    /// <param name="rows">The measurement rows. None gives a CSV with the header line only.</param>
    /// <returns>The paths of the two files.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="directory"/>, <paramref name="summary"/>, or <paramref name="rows"/> is null, or a row is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="directory"/> is empty, the run id is not in the form yyyyMMddTHHmmssZ, or the summary has a null
    /// field <see cref="RunSummaryWriter"/> needs.
    /// </exception>
    /// <exception cref="IOException">Either file already exists. Nothing is written.</exception>
    public static RunFiles Write(string directory, RunSummary summary, IEnumerable<MeasurementRow> rows)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        ArgumentNullException.ThrowIfNull(summary);
        ArgumentNullException.ThrowIfNull(rows);

        // A null run id fails the same check: it is not in the required form either.
        if (summary.RunId is null || !RunIdPattern().IsMatch(summary.RunId))
        {
            throw new ArgumentException("The run id is not in the form yyyyMMddTHHmmssZ.", nameof(summary));
        }

        string csvPath = Path.Combine(directory, summary.RunId + ".csv");
        string jsonPath = Path.Combine(directory, summary.RunId + ".json");

        // Both checked before either is written, so a run never ends up with one old file and one new one.
        if (File.Exists(csvPath) || File.Exists(jsonPath))
        {
            throw new IOException($"Run \"{summary.RunId}\" already has output files.");
        }

        // Built in memory first: any exception from the writers (a null row, a summary with a null field) happens here,
        // before the folder or a file exists.
        using MemoryStream json = new();
        RunSummaryWriter.Write(json, summary);
        using MemoryStream csv = new();
        CsvMeasurementWriter.Write(csv, rows);

        Directory.CreateDirectory(directory);
        WriteNew(csvPath, csv);
        WriteNew(jsonPath, json);

        return new RunFiles(csvPath, jsonPath);
    }

    // Exactly the shape RunId.FromUtc produces. [0-9] rather than \d, so other scripts' digits don't count, and \z rather
    // than $, because $ also matches before a final newline.
    [GeneratedRegex(@"^[0-9]{8}T[0-9]{6}Z\z", RegexOptions.CultureInvariant)]
    private static partial Regex RunIdPattern();

    // Creates the file and copies the buffer into it. CreateNew fails if the file appeared since the existence check, so
    // even then nothing is overwritten.
    private static void WriteNew(string path, MemoryStream content)
    {
        using FileStream file = new(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        content.WriteTo(file);
    }
}
