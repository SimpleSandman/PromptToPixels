namespace PromptToPixels.Data.Tests.Schema;

/// <summary>One row of <c>schema_journal</c>, as a test reads it.</summary>
/// <remarks>A record, so that a test compares a whole journal with one assertion. None of its values is a secret.</remarks>
/// <param name="ScriptName">The <c>script_name</c> column.</param>
/// <param name="AppliedAt">The <c>applied_at</c> column.</param>
/// <param name="Sha256">The <c>sha256</c> column.</param>
public sealed record JournalEntry(string ScriptName, DateTimeOffset AppliedAt, string Sha256);
