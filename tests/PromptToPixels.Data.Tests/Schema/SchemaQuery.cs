using Npgsql;

using NpgsqlTypes;

using Xunit;

namespace PromptToPixels.Data.Tests.Schema;

/// <summary>
/// Runs one SQL text from test code against a database and returns what it gave: one value, the number of rows changed,
/// rows of text, or the journal.
/// </summary>
/// <remarks>
/// Every SQL text comes from a literal in test code, and every value goes in as a parameter with its type written out,
/// so no parameter depends on a type being worked out from its value. Each call opens its own connection and disposes
/// the connection and the command before it returns.
/// </remarks>
public static class SchemaQuery
{
    /// <summary>Runs a query that returns one value, and returns it.</summary>
    /// <typeparam name="T">The type the value is read as, such as <see cref="bool"/> or <see cref="long"/>.</typeparam>
    /// <param name="connectionString">The database to ask.</param>
    /// <param name="sql">The query.</param>
    /// <param name="parameters">The query's parameters: name, type, and value.</param>
    /// <returns>The first column of the first row.</returns>
    public static async Task<T> ScalarAsync<T>(
        string connectionString,
        string sql,
        params (string Name, NpgsqlDbType Type, object Value)[] parameters)
    {
        await using NpgsqlConnection connection = new(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using NpgsqlCommand command = Command(connection, sql, parameters);
        object? scalar = await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
        return (T)scalar!;
    }

    /// <summary>Runs a statement and returns the number of rows it changed.</summary>
    /// <param name="connectionString">The database to change.</param>
    /// <param name="sql">The statement.</param>
    /// <param name="parameters">The statement's parameters: name, type, and value.</param>
    /// <returns>The number of rows changed.</returns>
    public static async Task<int> ExecuteAsync(
        string connectionString,
        string sql,
        params (string Name, NpgsqlDbType Type, object Value)[] parameters)
    {
        await using NpgsqlConnection connection = new(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using NpgsqlCommand command = Command(connection, sql, parameters);
        return await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Runs a query and returns every row, each column read as text.</summary>
    /// <param name="connectionString">The database to ask.</param>
    /// <param name="sql">The query. Every column it returns must be text and never NULL.</param>
    /// <param name="parameters">The query's parameters: name, type, and value.</param>
    /// <returns>The rows, in the order the server returned them.</returns>
    public static async Task<IReadOnlyList<string[]>> TextRowsAsync(
        string connectionString,
        string sql,
        params (string Name, NpgsqlDbType Type, object Value)[] parameters)
    {
        await using NpgsqlConnection connection = new(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using NpgsqlCommand command = Command(connection, sql, parameters);
        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        List<string[]> rows = [];
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            string[] row = new string[reader.FieldCount];
            for (int i = 0; i < row.Length; i++)
            {
                row[i] = reader.GetString(i);
            }

            rows.Add(row);
        }

        return rows;
    }

    /// <summary>Reads every row of <c>schema_journal</c>.</summary>
    /// <param name="connectionString">The database whose journal is read.</param>
    /// <returns>The rows, sorted by script name with an ordinal comparison in code.</returns>
    public static async Task<IReadOnlyList<JournalEntry>> JournalAsync(string connectionString)
    {
        await using NpgsqlConnection connection = new(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using NpgsqlCommand command = new("SELECT script_name, applied_at, sha256 FROM schema_journal", connection);
        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        List<JournalEntry> entries = [];
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            entries.Add(new JournalEntry(reader.GetString(0), reader.GetFieldValue<DateTimeOffset>(1), reader.GetString(2)));
        }

        return entries.OrderBy(entry => entry.ScriptName, StringComparer.Ordinal).ToArray();
    }

    // Builds a command with each parameter added by name, with its type set.
    private static NpgsqlCommand Command(
        NpgsqlConnection connection,
        string sql,
        (string Name, NpgsqlDbType Type, object Value)[] parameters)
    {
        NpgsqlCommand command = new(sql, connection);
        foreach ((string name, NpgsqlDbType type, object value) in parameters)
        {
            command.Parameters.Add(new NpgsqlParameter(name, type) { Value = value });
        }

        return command;
    }
}
