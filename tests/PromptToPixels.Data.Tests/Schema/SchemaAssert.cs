using Npgsql;

using Xunit;

namespace PromptToPixels.Data.Tests.Schema;

/// <summary>Asserts that PostgreSQL refused a statement, and which rule refused it.</summary>
/// <remarks>
/// A refusal is asserted by its error code and by the constraint or column the server names, never by the wording of
/// its message. None of these values is a secret, so they go to the assert methods directly.
/// </remarks>
public static class SchemaAssert
{
    /// <summary>Asserts that the action is refused with the error code and the constraint name.</summary>
    /// <param name="sqlState">The expected error code, such as <c>23514</c>.</param>
    /// <param name="constraintName">The constraint the server is expected to name.</param>
    /// <param name="action">The statement to run.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    public static async Task RefusedByConstraintAsync(string sqlState, string constraintName, Func<Task> action)
    {
        PostgresException refusal = await Assert.ThrowsAnyAsync<PostgresException>(action);

        Assert.Equal(sqlState, refusal.SqlState);
        Assert.Equal(constraintName, refusal.ConstraintName);
    }

    /// <summary>Asserts that the action is refused with <c>23502</c>, not_null_violation, naming the column.</summary>
    /// <param name="columnName">The column the server is expected to name.</param>
    /// <param name="action">The statement to run.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    public static async Task RefusedForColumnAsync(string columnName, Func<Task> action)
    {
        PostgresException refusal = await Assert.ThrowsAnyAsync<PostgresException>(action);

        Assert.Equal("23502", refusal.SqlState);
        Assert.Equal(columnName, refusal.ColumnName);
    }

    /// <summary>Asserts that the action is refused with the error code, and nothing more.</summary>
    /// <param name="sqlState">The expected error code.</param>
    /// <param name="action">The statement to run.</param>
    /// <returns>A task that completes when the assertion has run.</returns>
    public static async Task RefusedWithCodeAsync(string sqlState, Func<Task> action)
    {
        PostgresException refusal = await Assert.ThrowsAnyAsync<PostgresException>(action);

        Assert.Equal(sqlState, refusal.SqlState);
    }
}
