using Npgsql;

namespace PromptToPixels.Data.Schema;

/// <summary>
/// Everything the console project PromptToPixels.SchemaTool does, except reading the configuration and the clock.
/// </summary>
/// <remarks>
/// <para>
/// The logic lives here, in Data, so that tests can drive it against scratch databases. The console only reads the
/// connection string and the time and passes them in.
/// </para>
/// <para>
/// Every line is written with <see cref="TextWriter.WriteLine(string)"/>. No line holds the connection string, a
/// password, or an exception message: a failure is written as the rule, the script names, and the PostgreSQL error code.
/// </para>
/// </remarks>
public static class SchemaToolCommand
{
    /// <summary>
    /// The configuration key of the connection string, in the user secrets and, with a double underscore for the colon,
    /// as an environment variable.
    /// </summary>
    public const string ConfigurationKey = "ConnectionStrings:PromptToPixels";

    // The one command.
    private const string ApplyCommand = "apply";

    // The fixed lines.
    private const string UsageLine = "Usage: dotnet run --project src/PromptToPixels.SchemaTool -- apply";
    private const string MissingConnectionStringLine =
        "No connection string was found. Set the user secret ConnectionStrings:PromptToPixels, or the environment"
        + " variable ConnectionStrings__PromptToPixels.";
    private const string NothingToApplyLine = "Nothing to apply.";
    private const string UnreachableLine = "Failed: the database could not be reached, or it refused the connection.";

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
    /// <param name="args">The command-line arguments. The only accepted form is the one argument <c>apply</c>.</param>
    /// <param name="connectionString">The connection string, or null when none was found.</param>
    /// <param name="now">The time recorded in the journal for every script this run applies.</param>
    /// <param name="output">Where the lines are written.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>
    /// The exit code: 0 when the run succeeded, 1 when a rule was broken, a script failed, or the database could not be
    /// reached, and 2 for wrong arguments or a missing connection string.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="args"/> or <paramref name="output"/> is null.</exception>
    public static async Task<int> RunAsync(
        IReadOnlyList<string> args,
        string? connectionString,
        DateTimeOffset now,
        TextWriter output,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);

        // The command is checked before the connection string, so a wrong command is reported as such.
        if (args.Count != 1 || !string.Equals(args[0], ApplyCommand, StringComparison.Ordinal))
        {
            output.WriteLine(UsageLine);
            return 2;
        }

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            output.WriteLine(MissingConnectionStringLine);
            return 2;
        }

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
