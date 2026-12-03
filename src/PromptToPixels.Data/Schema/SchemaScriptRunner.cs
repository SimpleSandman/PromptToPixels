using Npgsql;

namespace PromptToPixels.Data.Schema;

/// <summary>
/// Applies schema scripts to a database in order, and records each applied script in the journal, the table
/// <c>schema_journal</c> that the first script creates.
/// </summary>
/// <remarks>
/// <para>
/// Every check runs before the first script: the list rules of <see cref="SchemaScriptList.Order"/>, which need no
/// database, and then the journal checks, which compare the journal's rows with the list in code. A failed check
/// changes nothing in the database.
/// </para>
/// <para>
/// A database with no journal counts as one where no script has been applied. The runner finds that out with a query
/// that returns a value. It never runs a statement that is meant to fail, and it never catches a PostgreSQL error in
/// order to carry on.
/// </para>
/// <para>
/// Each script and its journal row share one transaction, and the run stops at the first failure. Scripts applied
/// before it stay applied. The time in the journal comes from the caller, once per run, so the runner reads no clock.
/// </para>
/// <para>
/// The SQL texts sent here are the three constants below and each script's own text. The connection is opened and
/// disposed in <see cref="ApplyAsync"/>, and no member writes the connection string to a message.
/// </para>
/// </remarks>
public static class SchemaScriptRunner
{
    // Asks whether the journal exists. to_regclass gives NULL, and no error, for a name that is not found.
    private const string JournalExistsSql = "SELECT to_regclass('schema_journal') IS NOT NULL";

    // Reads every journal row. The rows are compared and ordered in code, with ordinal comparisons, not by the database.
    private const string ReadJournalSql = "SELECT script_name, sha256 FROM schema_journal";

    // Records one applied script. All three values are parameters.
    private const string InsertJournalRowSql =
        "INSERT INTO schema_journal (script_name, applied_at, sha256) VALUES (@script_name, @applied_at, @sha256)";

    /// <summary>Applies every script of the list that the journal does not hold yet, in name order.</summary>
    /// <param name="connectionString">A connection string for the database to change. It holds the password.</param>
    /// <param name="scripts">Every schema script, in any order.</param>
    /// <param name="appliedAt">
    /// The time recorded for every script of this run. It is converted to UTC before it is stored.
    /// </param>
    /// <param name="cancellationToken">Cancels opening the connection and running the commands.</param>
    /// <returns>The names of the scripts this run applied, in order. Empty when nothing was pending.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="connectionString"/> or <paramref name="scripts"/> is null.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="connectionString"/> is empty or only white space, or an entry of <paramref name="scripts"/> is
    /// null.
    /// </exception>
    /// <exception cref="SchemaScriptException">
    /// A list rule or a journal rule is broken, which is found before any script runs, or a script failed. For
    /// <see cref="SchemaScriptRule.ScriptFailed"/> the inner exception is the <see cref="PostgresException"/>.
    /// </exception>
    public static async Task<IReadOnlyList<string>> ApplyAsync(
        string connectionString,
        IReadOnlyList<SchemaScript> scripts,
        DateTimeOffset appliedAt,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        ArgumentNullException.ThrowIfNull(scripts);

        // The list rules need no database, so a list that breaks one fails before a connection is opened.
        IReadOnlyList<SchemaScript> ordered = SchemaScriptList.Order(scripts);
        DateTimeOffset appliedAtUtc = appliedAt.ToUniversalTime();

        NpgsqlConnection connection = new(connectionString);
        await using (connection.ConfigureAwait(false))
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

            bool journalExisted = await JournalExistsAsync(connection, cancellationToken).ConfigureAwait(false);
            Dictionary<string, string> journal = journalExisted
                ? await ReadJournalAsync(connection, cancellationToken).ConfigureAwait(false)
                : new Dictionary<string, string>(StringComparer.Ordinal);

            // After the checks, the journal's names are exactly the first names of the list, so the rest is pending.
            CheckJournal(ordered, journal);

            List<string> applied = [];
            for (int i = journal.Count; i < ordered.Count; i++)
            {
                // Only the run's first script can create a journal that was missing, so only it is checked for that.
                bool checkJournalCreated = !journalExisted && applied.Count == 0;
                await ApplyScriptAsync(connection, ordered[i], appliedAtUtc, checkJournalCreated, applied, cancellationToken)
                    .ConfigureAwait(false);
                applied.Add(ordered[i].Name);
            }

            return applied.AsReadOnly();
        }
    }

    // Compares the journal with the ordered list, in this order: a row the list does not hold, a pending script that
    // sorts before an applied one, and an applied script whose text changed. Every compare is ordinal.
    private static void CheckJournal(IReadOnlyList<SchemaScript> ordered, Dictionary<string, string> journal)
    {
        HashSet<string> listNames = new(ordered.Select(script => script.Name), StringComparer.Ordinal);
        string[] journalNames = journal.Keys.OrderBy(name => name, StringComparer.Ordinal).ToArray();

        foreach (string journalName in journalNames)
        {
            if (!listNames.Contains(journalName))
            {
                throw Broken(SchemaScriptRule.JournalRowUnknown, journalName, null);
            }
        }

        // Applying a pending script that sorts before an applied one would let two databases with the same journal
        // reach it by different orders, so the run fails instead.
        SchemaScript? firstPending = ordered.FirstOrDefault(script => !journal.ContainsKey(script.Name));
        if (firstPending is not null)
        {
            string? appliedAfter = journalNames.FirstOrDefault(
                name => string.CompareOrdinal(name, firstPending.Name) > 0);
            if (appliedAfter is not null)
            {
                throw Broken(SchemaScriptRule.AppliedOutOfOrder, firstPending.Name, appliedAfter);
            }
        }

        foreach (SchemaScript script in ordered)
        {
            if (journal.TryGetValue(script.Name, out string? storedHash)
                && !string.Equals(storedHash, SchemaScriptHash.Compute(script.Text), StringComparison.Ordinal))
            {
                throw Broken(SchemaScriptRule.AppliedScriptChanged, script.Name, null);
            }
        }
    }

    // Applies one script and records it, in one transaction. The rollback is written out, so the outcome does not
    // depend on what disposing a transaction does.
    private static async Task ApplyScriptAsync(
        NpgsqlConnection connection,
        SchemaScript script,
        DateTimeOffset appliedAtUtc,
        bool checkJournalCreated,
        List<string> applied,
        CancellationToken cancellationToken)
    {
        NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            bool journalCreated;
            try
            {
                // Every command on the connection runs in the transaction open on it, so no command names it.
                await ExecuteAsync(connection, script.Text, cancellationToken).ConfigureAwait(false);
                journalCreated = !checkJournalCreated
                    || await JournalExistsAsync(connection, cancellationToken).ConfigureAwait(false);
                if (journalCreated)
                {
                    await InsertJournalRowAsync(connection, script, appliedAtUtc, cancellationToken).ConfigureAwait(false);
                }
            }
            catch (PostgresException refused)
            {
                // The rollback gets no token, so a cancelled token cannot skip it.
                await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                throw new SchemaScriptException(SchemaScriptRule.ScriptFailed, script.Name, null, applied.ToArray(), refused);
            }

            if (!journalCreated)
            {
                await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                throw new SchemaScriptException(SchemaScriptRule.JournalNotCreated, script.Name, null, applied.ToArray(), null);
            }

            // Outside the try: an error here is not a refused statement of the script, so it passes through unchanged.
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    // Runs the journal query, which returns true or false and never NULL.
    private static async Task<bool> JournalExistsAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        NpgsqlCommand command = new(JournalExistsSql, connection);
        await using (command.ConfigureAwait(false))
        {
            object? scalar = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            return scalar is true;
        }
    }

    // Reads every journal row into a map from the script name to its hash, with ordinal keys.
    private static async Task<Dictionary<string, string>> ReadJournalAsync(
        NpgsqlConnection connection,
        CancellationToken cancellationToken)
    {
        Dictionary<string, string> journal = new(StringComparer.Ordinal);
        NpgsqlCommand command = new(ReadJournalSql, connection);
        await using (command.ConfigureAwait(false))
        {
            NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    journal.Add(reader.GetString(0), reader.GetString(1));
                }
            }
        }

        return journal;
    }

    // Inserts the journal row of one applied script, with the run's time and the hash of the script's text.
    private static async Task InsertJournalRowAsync(
        NpgsqlConnection connection,
        SchemaScript script,
        DateTimeOffset appliedAtUtc,
        CancellationToken cancellationToken)
    {
        NpgsqlCommand command = new(InsertJournalRowSql, connection);
        await using (command.ConfigureAwait(false))
        {
            command.Parameters.AddWithValue("script_name", script.Name);
            command.Parameters.AddWithValue("applied_at", appliedAtUtc);
            command.Parameters.AddWithValue("sha256", SchemaScriptHash.Compute(script.Text));
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    // Runs a script's text as one command.
    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        NpgsqlCommand command = new(sql, connection);
        await using (command.ConfigureAwait(false))
        {
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    // A failure found by a journal check: no script of this run has been applied, and no PostgreSQL error is inside.
    private static SchemaScriptException Broken(SchemaScriptRule rule, string scriptName, string? relatedScriptName)
    {
        return new SchemaScriptException(rule, scriptName, relatedScriptName, [], null);
    }
}
