namespace PromptToPixels.Harness.RoundTrip;

/// <summary>The two files <see cref="RunFileWriter.Write"/> created for one run.</summary>
/// <param name="CsvPath">The measurement rows, &lt;run id&gt;.csv.</param>
/// <param name="JsonPath">The run summary, &lt;run id&gt;.json.</param>
public sealed record RunFiles(string CsvPath, string JsonPath);
