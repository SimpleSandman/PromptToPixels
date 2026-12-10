using Npgsql;

using NpgsqlTypes;

using PromptToPixels.Data.TestSupport;

using Xunit;

namespace PromptToPixels.Data.Tests.Schema;

/// <summary>
/// One row of a schema table, built from a valid row of the test data, and inserted with every value as a parameter.
/// </summary>
/// <remarks>
/// <para>
/// A test starts from a valid row and changes one column with <see cref="With"/>, so the row breaks exactly the rule the
/// test is about. A row is never changed in place: <see cref="With"/> returns a copy.
/// </para>
/// <para>
/// Every value goes in as a parameter whose type is set from a fixed map of the 34 columns, so a NULL carries its type
/// like any other value. A <c>jsonb</c> value is a string sent with the type <c>jsonb</c>, and a time is a
/// <see cref="DateTimeOffset"/> at offset zero. Table and column names in the SQL come only from the literals in this
/// file and in test code. A column the map does not know fails the lookup, so a misspelled name cannot pass unnoticed.
/// </para>
/// </remarks>
public sealed class SchemaRow
{
    // The type of every column of the four tables, keyed by table and column name.
    private static readonly Dictionary<string, NpgsqlDbType> ColumnTypes = new(StringComparer.Ordinal)
    {
        ["jobs.id"] = NpgsqlDbType.Uuid,
        ["jobs.status"] = NpgsqlDbType.Text,
        ["jobs.original_prompt"] = NpgsqlDbType.Text,
        ["jobs.seed"] = NpgsqlDbType.Bigint,
        ["jobs.workflow_name"] = NpgsqlDbType.Text,
        ["jobs.requested_by"] = NpgsqlDbType.Text,
        ["jobs.created_at"] = NpgsqlDbType.TimestampTz,
        ["jobs.completed_at"] = NpgsqlDbType.TimestampTz,
        ["jobs.updated_at"] = NpgsqlDbType.TimestampTz,
        ["job_stages.job_id"] = NpgsqlDbType.Uuid,
        ["job_stages.stage_type"] = NpgsqlDbType.Text,
        ["job_stages.sequence"] = NpgsqlDbType.Integer,
        ["job_stages.status"] = NpgsqlDbType.Text,
        ["job_stages.attempt_count"] = NpgsqlDbType.Integer,
        ["job_stages.last_error"] = NpgsqlDbType.Text,
        ["job_stages.out_of_scope_reason"] = NpgsqlDbType.Text,
        ["job_stages.started_at"] = NpgsqlDbType.TimestampTz,
        ["job_stages.completed_at"] = NpgsqlDbType.TimestampTz,
        ["job_stages.engine"] = NpgsqlDbType.Text,
        ["job_stages.engine_version"] = NpgsqlDbType.Text,
        ["job_stages.model_name"] = NpgsqlDbType.Text,
        ["job_stages.input"] = NpgsqlDbType.Jsonb,
        ["job_stages.output"] = NpgsqlDbType.Jsonb,
        ["job_stages.metrics"] = NpgsqlDbType.Jsonb,
        ["job_events.id"] = NpgsqlDbType.Bigint,
        ["job_events.job_id"] = NpgsqlDbType.Uuid,
        ["job_events.stage_type"] = NpgsqlDbType.Text,
        ["job_events.from_status"] = NpgsqlDbType.Text,
        ["job_events.to_status"] = NpgsqlDbType.Text,
        ["job_events.occurred_at"] = NpgsqlDbType.TimestampTz,
        ["job_events.message"] = NpgsqlDbType.Text,
        ["schema_journal.script_name"] = NpgsqlDbType.Text,
        ["schema_journal.applied_at"] = NpgsqlDbType.TimestampTz,
        ["schema_journal.sha256"] = NpgsqlDbType.Text,
    };

    // The row's columns and values, in the order they are inserted. A null value is SQL NULL.
    private readonly (string Column, object? Value)[] _values;

    // Only the factories and With make a row.
    private SchemaRow(string table, (string Column, object? Value)[] values)
    {
        Table = table;
        _values = values;
    }

    /// <summary>The table the row is inserted into.</summary>
    public string Table { get; }

    /// <summary>The valid <c>jobs</c> row of the test data, for the given job id.</summary>
    /// <param name="jobId">The job's id, new for each test.</param>
    /// <returns>A queued job with every column written out, the two optional ones NULL.</returns>
    public static SchemaRow Job(Guid jobId)
    {
        return new SchemaRow(
            "jobs",
            [
                ("id", jobId),
                ("status", "queued"),
                ("original_prompt", "a lighthouse on a cliff at sunset"),
                ("seed", 42L),
                ("workflow_name", "text-to-image"),
                ("requested_by", null),
                ("created_at", FixedTime.Value),
                ("completed_at", null),
                ("updated_at", FixedTime.Value),
            ]);
    }

    /// <summary>The valid <c>job_stages</c> row of the test data: the pending refine stage of the given job.</summary>
    /// <param name="jobId">The id of a job the test has inserted.</param>
    /// <returns>A stage with every column written out, the ten optional ones NULL.</returns>
    public static SchemaRow Stage(Guid jobId)
    {
        return new SchemaRow(
            "job_stages",
            [
                ("job_id", jobId),
                ("stage_type", "refine"),
                ("sequence", 1),
                ("status", "pending"),
                ("attempt_count", 0),
                ("last_error", null),
                ("out_of_scope_reason", null),
                ("started_at", null),
                ("completed_at", null),
                ("engine", null),
                ("engine_version", null),
                ("model_name", null),
                ("input", null),
                ("output", null),
                ("metrics", null),
            ]);
    }

    /// <summary>The valid <c>job_events</c> entry about the job itself, with an empty stage type.</summary>
    /// <param name="jobId">The id of a job the test has inserted.</param>
    /// <returns>An entry from <c>queued</c> to <c>running</c>, with no <c>id</c>, which the database gives.</returns>
    public static SchemaRow JobEntry(Guid jobId)
    {
        return new SchemaRow(
            "job_events",
            [
                ("job_id", jobId),
                ("stage_type", null),
                ("from_status", "queued"),
                ("to_status", "running"),
                ("occurred_at", FixedTime.Value),
                ("message", "Work on the job began."),
            ]);
    }

    /// <summary>The valid <c>job_events</c> entry about the refine stage of the given job.</summary>
    /// <param name="jobId">The id of a job whose refine stage the test has inserted.</param>
    /// <returns>An entry from <c>pending</c> to <c>running</c>, with no <c>id</c>, which the database gives.</returns>
    public static SchemaRow StageEntry(Guid jobId)
    {
        return new SchemaRow(
            "job_events",
            [
                ("job_id", jobId),
                ("stage_type", "refine"),
                ("from_status", "pending"),
                ("to_status", "running"),
                ("occurred_at", FixedTime.Value),
                ("message", "Attempt 1 of 2 started."),
            ]);
    }

    /// <summary>The valid <c>schema_journal</c> row of the test data.</summary>
    /// <returns>A row for <c>0003-example.sql</c> with the fixed time and a hash of the right shape.</returns>
    public static SchemaRow JournalRow()
    {
        return new SchemaRow(
            "schema_journal",
            [
                ("script_name", "0003-example.sql"),
                ("applied_at", FixedTime.Value),
                ("sha256", "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef"),
            ]);
    }

    /// <summary>Returns a copy of the row with one column set to a new value.</summary>
    /// <param name="column">The column. When the row does not hold it yet, it is added at the end.</param>
    /// <param name="value">The new value, or null for SQL NULL.</param>
    /// <returns>The changed copy. This row is not changed.</returns>
    public SchemaRow With(string column, object? value)
    {
        List<(string Column, object? Value)> values = [.. _values];
        int index = values.FindIndex(pair => string.Equals(pair.Column, column, StringComparison.Ordinal));
        if (index >= 0)
        {
            values[index] = (column, value);
        }
        else
        {
            values.Add((column, value));
        }

        return new SchemaRow(Table, values.ToArray());
    }

    /// <summary>Inserts the row.</summary>
    /// <param name="connectionString">The database to insert into.</param>
    /// <returns>The number of rows inserted.</returns>
    public async Task<int> InsertAsync(string connectionString)
    {
        await using NpgsqlConnection connection = new(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using NpgsqlCommand command = BuildInsert(connection, "");
        return await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Inserts the row and returns the <c>id</c> the database gave it.</summary>
    /// <param name="connectionString">The database to insert into.</param>
    /// <returns>The new row's <c>id</c>.</returns>
    public async Task<long> InsertReturningIdAsync(string connectionString)
    {
        await using NpgsqlConnection connection = new(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using NpgsqlCommand command = BuildInsert(connection, " RETURNING id");
        object? scalar = await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
        return (long)scalar!;
    }

    // Builds the INSERT: the table and the columns from literals, and one typed parameter for each value.
    private NpgsqlCommand BuildInsert(NpgsqlConnection connection, string suffix)
    {
        string[] columns = new string[_values.Length];
        string[] placeholders = new string[_values.Length];
        for (int i = 0; i < _values.Length; i++)
        {
            columns[i] = _values[i].Column;
            placeholders[i] = "@p" + i;
        }

        string sql = "INSERT INTO " + Table + " (" + string.Join(", ", columns) + ") VALUES ("
            + string.Join(", ", placeholders) + ")" + suffix;
        NpgsqlCommand command = new(sql, connection);
        for (int i = 0; i < _values.Length; i++)
        {
            NpgsqlDbType type = ColumnTypes[Table + "." + _values[i].Column];
            command.Parameters.Add(new NpgsqlParameter("p" + i, type) { Value = _values[i].Value ?? DBNull.Value });
        }

        return command;
    }
}
