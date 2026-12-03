namespace PromptToPixels.Data.Schema;

/// <summary>The rule a list of schema scripts, or a run of them, broke.</summary>
/// <remarks>
/// The console writes the member's name, so a member is never renamed or moved. The members are in the order the checks
/// run, from the list checks to the failure of a script.
/// </remarks>
public enum SchemaScriptRule
{
    /// <summary>A script's name does not have the shape that <see cref="SchemaScriptName.IsValid"/> checks.</summary>
    NameInvalid,

    /// <summary>A script's text is empty or only white space.</summary>
    TextEmpty,

    /// <summary>Two scripts have the same number.</summary>
    NumberRepeated,

    /// <summary>A number between 1 and the last script's number has no script.</summary>
    NumberMissing,

    /// <summary>The journal holds a row whose name is not in the list of scripts.</summary>
    JournalRowUnknown,

    /// <summary>A script is not in the journal, and a script that sorts after it is.</summary>
    AppliedOutOfOrder,

    /// <summary>The hash in the journal differs from the hash of the script's text.</summary>
    AppliedScriptChanged,

    /// <summary>The journal was missing when the run began, and the run's first script did not create it.</summary>
    JournalNotCreated,

    /// <summary>PostgreSQL refused a statement of a script, or the insert of its journal row.</summary>
    ScriptFailed,
}
