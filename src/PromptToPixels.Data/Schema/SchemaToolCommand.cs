using Npgsql;

using PromptToPixels.Data.Scaffolding;

namespace PromptToPixels.Data.Schema;

/// <summary>
/// Everything the console project PromptToPixels.SchemaTool does, except reading the configuration, the clock, and its
/// own folder.
/// </summary>
/// <remarks>
/// <para>
/// The logic lives here, in Data, so that tests can drive it against scratch databases. The console only reads the
/// connection string, the time, and its own folder and passes them in.
/// </para>
/// <para>
/// There are two commands. <c>apply</c> applies the schema scripts to the database the connection string names.
/// <c>scaffold</c> creates a scratch database from the schema scripts on the server the connection string names, writes
/// the generated EF Core model from it into the repository, and drops the scratch database.
/// </para>
/// <para>
/// Every line is written with <see cref="TextWriter.WriteLine(string)"/>. No line holds the connection string, a
/// password, an exception message, a scratch database name, or a full path: a failure is written as the rule, the
/// script names, and the PostgreSQL error code, and a file is named by its path relative to the repository root.
/// </para>
/// </remarks>
public static class SchemaToolCommand
{
    /// <summary>
    /// The configuration key of the connection string, in the user secrets and, with a double underscore for the colon,
    /// as an environment variable.
    /// </summary>
    public const string ConfigurationKey = "ConnectionStrings:PromptToPixels";

    // The two commands.
    private const string ApplyCommand = "apply";
    private const string ScaffoldCommand = "scaffold";

    // The fixed lines.
    private const string UsageLine =
        "Usage: dotnet run --project src/PromptToPixels.SchemaTool -- <command>, where <command> is apply or scaffold";
    private const string MissingConnectionStringLine =
        "No connection string was found. Set the user secret ConnectionStrings:PromptToPixels, or the environment"
        + " variable ConnectionStrings__PromptToPixels.";
    private const string NothingToApplyLine = "Nothing to apply.";
    private const string UnreachableLine = "Failed: the database could not be reached, or it refused the connection.";
    private const string RootNotFoundLine =
        "Failed: PromptToPixels.slnx was not found in the program's folder or any folder above it. Run scaffold from a"
        + " build inside the repository.";
    private const string DataProjectNotFoundLine =
        "Failed: src/PromptToPixels.Data/PromptToPixels.Data.csproj was not found under the folder that holds"
        + " PromptToPixels.slnx.";

    /// <summary>Picks the connection string from the two sources. It reads nothing itself.</summary>
    /// <param name="fromEnvironmentVariable">The value of the environment variable, or null when it is not set.</param>
    /// <param name="fromUserSecrets">The value of the user secret, or null when it is not set.</param>
    /// <returns>
    /// The environment value, as given and not trimmed, when it is not null, empty, or only white space. Otherwise the
    /// user secret value under the same condition. Otherwise null.
    /// </returns>
    public static string? ChooseConnectionString(string? fromEnvironmentVariable, string? fromUserSecrets)
    {
        if (!string.IsNullOrWhiteSpace(fromEnvironmentVariable))
        {
            return fromEnvironmentVariable;
        }

        if (!string.IsNullOrWhiteSpace(fromUserSecrets))
        {
            return fromUserSecrets;
        }

        return null;
    }

    /// <summary>Runs the command the arguments name and writes what happened, one line at a time.</summary>
    /// <param name="args">
    /// The command-line arguments. The only accepted forms are the one argument <c>apply</c> and the one argument
    /// <c>scaffold</c>, compared ordinally.
    /// </param>
    /// <param name="connectionString">
    /// The connection string, or null when none was found. For <c>apply</c> it names the database the scripts are applied
    /// to. For <c>scaffold</c> it names an existing database on the server, through which a scratch database is created
    /// and dropped.
    /// </param>
    /// <param name="now">The time recorded in the journal for every script this run applies.</param>
    /// <param name="startDirectory">
    /// The folder the program runs from. <c>scaffold</c> starts its search for the repository root there. <c>apply</c>
    /// does not use it.
    /// </param>
    /// <param name="output">Where the lines are written.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>
    /// The exit code. 0 when the run succeeded. 1 when a rule was broken, a script failed, the database could not be
    /// reached, or <c>scaffold</c> found a file in the generated folder that it did not write. 2 for wrong arguments, a
    /// missing connection string, a repository root that was not found, or a root without the Data project file.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="args"/>, <paramref name="startDirectory"/>, or <paramref name="output"/> is null.
    /// </exception>
    /// <exception cref="ArgumentException"><paramref name="startDirectory"/> is empty.</exception>
    public static async Task<int> RunAsync(
        IReadOnlyList<string> args,
        string? connectionString,
        DateTimeOffset now,
        string startDirectory,
        TextWriter output,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentException.ThrowIfNullOrEmpty(startDirectory);
        ArgumentNullException.ThrowIfNull(output);

        // The command is checked before the connection string, so a wrong command is reported as such.
        string? command = args.Count == 1 ? args[0] : null;
        bool isApply = string.Equals(command, ApplyCommand, StringComparison.Ordinal);
        bool isScaffold = string.Equals(command, ScaffoldCommand, StringComparison.Ordinal);
        if (!isApply && !isScaffold)
        {
            output.WriteLine(UsageLine);
            return 2;
        }

        // Checked for both commands before anything else, so scaffold does not search for the root without one.
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            output.WriteLine(MissingConnectionStringLine);
            return 2;
        }

        return isApply
            ? await ApplyAsync(connectionString, now, output, cancellationToken).ConfigureAwait(false)
            : await ScaffoldAsync(connectionString, now, startDirectory, output, cancellationToken).ConfigureAwait(false);
    }

    // The apply command: applies the embedded scripts the journal does not hold yet and writes one line for each.
    private static async Task<int> ApplyAsync(
        string connectionString,
        DateTimeOffset now,
        TextWriter output,
        CancellationToken cancellationToken)
    {
        try
        {
            IReadOnlyList<string> applied = await SchemaScriptRunner
                .ApplyAsync(connectionString, EmbeddedSchemaScripts.Load(), now, cancellationToken)
                .ConfigureAwait(false);
            if (applied.Count == 0)
            {
                output.WriteLine(NothingToApplyLine);
            }

            WriteAppliedLines(output, applied);
            return 0;
        }
        catch (SchemaScriptException failure)
        {
            WriteAppliedLines(output, failure.AppliedScriptNames);
            output.WriteLine(FailureLine(failure));
            return 1;
        }
        catch (NpgsqlException unreachable)
        {
            output.WriteLine(UnreachableLine + ErrorCodeSuffix(unreachable));
            return 1;
        }
    }

    // The scaffold command: finds the repository root from the program's folder, scaffolds the model from a scratch
    // database, writes the files into the generated folder, and writes one line for each file written and each file
    // found there that was not written.
    private static async Task<int> ScaffoldAsync(
        string connectionString,
        DateTimeOffset now,
        string startDirectory,
        TextWriter output,
        CancellationToken cancellationToken)
    {
        string? root = RepositoryLocator.FindRoot(startDirectory, File.Exists);
        if (root is null)
        {
            output.WriteLine(RootNotFoundLine);
            return 2;
        }

        // A folder with the solution file but without the Data project is not this repository, so nothing is written.
        if (!File.Exists(Path.Combine(root, RepositoryLocator.DataProjectFile)))
        {
            output.WriteLine(DataProjectNotFoundLine);
            return 2;
        }

        // The writer runs only after the scaffold has succeeded, so a failure here leaves the disk unchanged. Any other
        // exception passes on.
        IReadOnlyList<GeneratedFile> files;
        try
        {
            files = (await ModelScaffolder.ScaffoldAsync(connectionString, now, cancellationToken).ConfigureAwait(false)).Files;
        }
        catch (SchemaScriptException failure)
        {
            // No script is applied to a lasting database here, so no Applied lines are written.
            output.WriteLine(FailureLine(failure));
            return 1;
        }
        catch (NpgsqlException unreachable)
        {
            output.WriteLine(UnreachableLine + ErrorCodeSuffix(unreachable));
            return 1;
        }

        GeneratedModelWriteResult result = GeneratedModelWriter.Write(
            Path.Combine(root, RepositoryLocator.GeneratedModelFolder),
            files);
        foreach (string name in result.Written)
        {
            output.WriteLine("Wrote " + RepositoryLocator.GeneratedModelFolder + "/" + name);
        }

        foreach (string name in result.NotGenerated)
        {
            output.WriteLine("Not generated: " + RepositoryLocator.GeneratedModelFolder + "/" + name);
        }

        return result.NotGenerated.Count == 0 ? 0 : 1;
    }

    // One line for each applied script, in order.
    private static void WriteAppliedLines(TextWriter output, IReadOnlyList<string> applied)
    {
        foreach (string name in applied)
        {
            output.WriteLine("Applied " + name);
        }
    }

    // The failure line: the script, the rule's member name, the related script when there is one, and the PostgreSQL
    // error code when PostgreSQL refused a statement.
    private static string FailureLine(SchemaScriptException failure)
    {
        string related = failure.RelatedScriptName is null ? "" : ", see " + failure.RelatedScriptName;
        return "Failed at " + failure.ScriptName + ": " + failure.Rule + related + "."
            + ErrorCodeSuffix(failure.InnerException);
    }

    // The error code PostgreSQL sent, after one space, or nothing when the exception did not come from the server.
    private static string ErrorCodeSuffix(Exception? exception)
    {
        return exception is PostgresException refused ? " PostgreSQL error " + refused.SqlState + "." : "";
    }
}
