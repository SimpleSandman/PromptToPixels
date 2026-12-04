using Npgsql;

using NpgsqlTypes;

using PromptToPixels.Data.Schema;
using PromptToPixels.Data.Scratch;
using PromptToPixels.Data.Tests.Scratch;

using Xunit;

namespace PromptToPixels.Data.Tests.Schema;

/// <summary>
/// Tests SchemaToolCommand: how it picks the connection string, the argument and connection string checks, and the
/// exact lines and exit code of each outcome of apply, against scratch databases. The scaffold command has a test class
/// of its own, SchemaToolScaffoldCommandTests.
/// </summary>
/// <remarks>
/// Interview angle: a console program tested without starting a process. Program.cs only reads the configuration and
/// the clock, and everything else is here, so each test passes in the arguments, a connection string, the fixed time, and
/// a StringWriter, then compares every line written with literal lines. Each database here is a scratch database made
/// with <c>await using</c>, so the development database is never touched. The wrong-password test checks that neither
/// password reaches the output before it compares any line, because a failed comparison prints its arguments.
/// </remarks>
public class SchemaToolCommandTests
{
    // A connection string that leads nowhere: no server listens on port 1, and it holds no password.
    private const string NowhereConnectionString = "Host=127.0.0.1;Port=1;Database=prompttopixels;Username=nobody";

    // The fixed lines, written out as literals.
    private const string UsageLine =
        "Usage: dotnet run --project src/PromptToPixels.SchemaTool -- <command>, where <command> is apply or scaffold";
    private const string MissingConnectionStringLine =
        "No connection string was found. Set the user secret ConnectionStrings:PromptToPixels, or the environment"
        + " variable ConnectionStrings__PromptToPixels.";
    private const string UnreachableLine = "Failed: the database could not be reached, or it refused the connection.";

    // The start folder every test here passes: the root of the filesystem the tests run from. apply does not use it.
    // This rests on one assumption: the filesystem root holds no file named PromptToPixels.slnx, so even a scaffold
    // started from here could not find a repository root.
    private static readonly string FilesystemRoot = Path.GetPathRoot(AppContext.BaseDirectory)!;

    // Proves any arguments other than the one argument apply or the one argument scaffold, compared ordinally, give the
    // usage line alone and exit code 2: no argument, an unknown command, each command in another case, and each command
    // with an extra argument.
    [Theory]
    [InlineData("NoArgument")]
    [InlineData("UnknownCommand")]
    [InlineData("ApplyInOtherCase")]
    [InlineData("ApplyAndExtra")]
    [InlineData("ScaffoldInOtherCase")]
    [InlineData("ScaffoldAndExtra")]
    public async Task RunAsync_ArgumentsOtherThanACommand_WritesUsageAndReturns2(string caseName)
    {
        string[] args = caseName switch
        {
            "NoArgument" => [],
            "UnknownCommand" => ["status"],
            "ApplyInOtherCase" => ["Apply"],
            "ApplyAndExtra" => ["apply", "extra"],
            "ScaffoldInOtherCase" => ["Scaffold"],
            "ScaffoldAndExtra" => ["scaffold", "extra"],
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case."),
        };

        (int exitCode, string output) = await RunAsync(args, NowhereConnectionString);

        string[] expected = [UsageLine];
        Assert.Equal(expected, Lines(output));
        Assert.Equal(2, exitCode);
    }

    // Proves the command is checked before the connection string: another command with no connection string gives the
    // usage line, not the line for a missing connection string.
    [Fact]
    public async Task RunAsync_UnknownCommandAndNoConnectionString_ChecksCommandFirst()
    {
        (int exitCode, string output) = await RunAsync(["status"], null);

        string[] expected = [UsageLine];
        Assert.Equal(expected, Lines(output));
        Assert.Equal(2, exitCode);
    }

    // Proves apply with a connection string that is null, empty, or one space gives the line for a missing connection
    // string alone and exit code 2.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public async Task RunAsync_ApplyWithoutConnectionString_WritesMissingLineAndReturns2(string? connectionString)
    {
        (int exitCode, string output) = await RunAsync(["apply"], connectionString);

        string[] expected = [MissingConnectionStringLine];
        Assert.Equal(expected, Lines(output));
        Assert.Equal(2, exitCode);
    }

    // Proves apply in an empty database writes one line for each applied script and exits with 0, and that a second
    // call writes that nothing is left to apply and exits with 0.
    [Fact]
    public async Task RunAsync_EmptyDatabase_AppliesBothThenNothing()
    {
        await using ScratchDatabase database = await ScratchDatabase.CreateAsync(
            ServerConnectionString(),
            TestContext.Current.CancellationToken);

        (int firstExitCode, string firstOutput) = await RunAsync(["apply"], database.ConnectionString);
        (int secondExitCode, string secondOutput) = await RunAsync(["apply"], database.ConnectionString);

        string[] expectedFirst = ["Applied 0001-create-schema-journal.sql", "Applied 0002-create-job-tables.sql"];
        Assert.Equal(expectedFirst, Lines(firstOutput));
        Assert.Equal(0, firstExitCode);
        string[] expectedSecond = ["Nothing to apply."];
        Assert.Equal(expectedSecond, Lines(secondOutput));
        Assert.Equal(0, secondExitCode);
    }

    // Proves a script that fails is reported after the scripts applied before it, with the rule and the PostgreSQL error
    // code, and exit code 1. With the journal dropped, the journal script applies again and the job tables fail.
    [Fact]
    public async Task RunAsync_JournalDropped_WritesAppliedThenScriptFailed()
    {
        await using ScratchDatabase database = await CreateWithSchemaAsync();
        await SchemaQuery.ExecuteAsync(database.ConnectionString, "DROP TABLE schema_journal");

        (int exitCode, string output) = await RunAsync(["apply"], database.ConnectionString);

        string[] expected =
        [
            "Applied 0001-create-schema-journal.sql",
            "Failed at 0002-create-job-tables.sql: ScriptFailed. PostgreSQL error 42P07.",
        ];
        Assert.Equal(expected, Lines(output));
        Assert.Equal(1, exitCode);
    }

    // Proves a journal row the list does not hold is reported with its name and the rule alone, and exit code 1.
    [Fact]
    public async Task RunAsync_UnknownJournalRow_WritesJournalRowUnknown()
    {
        await using ScratchDatabase database = await CreateWithSchemaAsync();
        await SchemaRow.JournalRow().With("script_name", "0003-later.sql").InsertAsync(database.ConnectionString);

        (int exitCode, string output) = await RunAsync(["apply"], database.ConnectionString);

        string[] expected = ["Failed at 0003-later.sql: JournalRowUnknown."];
        Assert.Equal(expected, Lines(output));
        Assert.Equal(1, exitCode);
    }

    // Proves a journal hash that differs from the script's is reported with the script and the rule alone, and exit
    // code 1.
    [Fact]
    public async Task RunAsync_ChangedHash_WritesAppliedScriptChanged()
    {
        await using ScratchDatabase database = await CreateWithSchemaAsync();
        await SchemaQuery.ExecuteAsync(
            database.ConnectionString,
            "UPDATE schema_journal SET sha256 = @sha256 WHERE script_name = @script_name",
            ("sha256", NpgsqlDbType.Text, new string('0', 64)),
            ("script_name", NpgsqlDbType.Text, "0001-create-schema-journal.sql"));

        (int exitCode, string output) = await RunAsync(["apply"], database.ConnectionString);

        string[] expected = ["Failed at 0001-create-schema-journal.sql: AppliedScriptChanged."];
        Assert.Equal(expected, Lines(output));
        Assert.Equal(1, exitCode);
    }

    // Proves a pending script that sorts before an applied one is reported with both names, and exit code 1.
    [Fact]
    public async Task RunAsync_JournalRowDeleted_WritesAppliedOutOfOrderWithRelatedName()
    {
        await using ScratchDatabase database = await CreateWithSchemaAsync();
        await SchemaQuery.ExecuteAsync(
            database.ConnectionString,
            "DELETE FROM schema_journal WHERE script_name = @script_name",
            ("script_name", NpgsqlDbType.Text, "0001-create-schema-journal.sql"));

        (int exitCode, string output) = await RunAsync(["apply"], database.ConnectionString);

        string[] expected =
        [
            "Failed at 0001-create-schema-journal.sql: AppliedOutOfOrder, see 0002-create-job-tables.sql.",
        ];
        Assert.Equal(expected, Lines(output));
        Assert.Equal(1, exitCode);
    }

    // Proves a wrong password gives the refused line with the error code 28P01 alone and exit code 1, and that the output
    // holds neither the wrong password nor the real one. The connection string names an empty scratch database, so the
    // command can never reach the development database. Both passwords are checked into local bools before any line is
    // compared, so a failed assertion cannot print them.
    [Fact]
    public async Task RunAsync_WrongPassword_WritesRefusedLineWithoutPasswords()
    {
        TestDatabaseSettings settings = TestDatabaseSettings.Read();
        string realPassword = new NpgsqlConnectionStringBuilder(settings.ConnectionString).Password ?? "";
        await using ScratchDatabase database = await ScratchDatabase.CreateAsync(
            settings.ConnectionString,
            TestContext.Current.CancellationToken);
        string wrongPassword = "wrong-" + Guid.NewGuid().ToString("N");
        NpgsqlConnectionStringBuilder wrongBuilder = new(database.ConnectionString) { Password = wrongPassword };

        (int exitCode, string output) = await RunAsync(["apply"], wrongBuilder.ConnectionString);

        // A missing real password cannot leak, and Contains with an empty text would always be true.
        bool holdsWrongPassword = output.Contains(wrongPassword, StringComparison.Ordinal);
        bool holdsRealPassword = realPassword.Length > 0 && output.Contains(realPassword, StringComparison.Ordinal);
        Assert.False(holdsWrongPassword);
        Assert.False(holdsRealPassword);
        string[] expected = [UnreachableLine + " PostgreSQL error 28P01."];
        Assert.Equal(expected, Lines(output));
        Assert.Equal(1, exitCode);
    }

    // Proves a server that cannot be reached gives the refused line alone, with no error code because no server
    // answered, and exit code 1. It really tries to connect, to a port where nothing listens.
    [Fact]
    public async Task RunAsync_NoServer_WritesUnreachableLine()
    {
        (int exitCode, string output) = await RunAsync(["apply"], NowhereConnectionString);

        string[] expected = [UnreachableLine];
        Assert.Equal(expected, Lines(output));
        Assert.Equal(1, exitCode);
    }

    // Proves null arguments are refused with ArgumentNullException naming them.
    [Fact]
    public async Task RunAsync_NullArgs_ThrowsArgumentNullException()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(
            "args",
            () => SchemaToolCommand.RunAsync(
                null!,
                NowhereConnectionString,
                FixedTime.Value,
                FilesystemRoot,
                new StringWriter(),
                TestContext.Current.CancellationToken));
    }

    // Proves a null output is refused with ArgumentNullException naming it.
    [Fact]
    public async Task RunAsync_NullOutput_ThrowsArgumentNullException()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(
            "output",
            () => SchemaToolCommand.RunAsync(
                ["apply"],
                NowhereConnectionString,
                FixedTime.Value,
                FilesystemRoot,
                null!,
                TestContext.Current.CancellationToken));
    }

    // Proves a null start folder is refused with ArgumentNullException naming it, also for apply, which does not use it.
    [Fact]
    public async Task RunAsync_NullStartDirectory_ThrowsArgumentNullException()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(
            "startDirectory",
            () => SchemaToolCommand.RunAsync(
                ["apply"],
                NowhereConnectionString,
                FixedTime.Value,
                null!,
                new StringWriter(),
                TestContext.Current.CancellationToken));
    }

    // Proves an empty start folder is refused with exactly ArgumentException naming it, also for apply: an empty string
    // names no folder.
    [Fact]
    public async Task RunAsync_EmptyStartDirectory_ThrowsArgumentException()
    {
        await Assert.ThrowsAsync<ArgumentException>(
            "startDirectory",
            () => SchemaToolCommand.RunAsync(
                ["apply"],
                NowhereConnectionString,
                FixedTime.Value,
                string.Empty,
                new StringWriter(),
                TestContext.Current.CancellationToken));
    }

    // Proves the environment value wins as given, untrimmed, when it is set, the user secret is used when the
    // environment value is null or blank, and null comes back when neither is set. The values are plain words.
    [Theory]
    [InlineData(" from-environment ", null, " from-environment ")]
    [InlineData("from-environment", "from-secrets", "from-environment")]
    [InlineData(null, "from-secrets", "from-secrets")]
    [InlineData("  ", "from-secrets", "from-secrets")]
    [InlineData("", " ", null)]
    public void ChooseConnectionString_Pair_ReturnsListedValue(
        string? fromEnvironmentVariable,
        string? fromUserSecrets,
        string? expected)
    {
        Assert.Equal(expected, SchemaToolCommand.ChooseConnectionString(fromEnvironmentVariable, fromUserSecrets));
    }

    // Proves the configuration key is the literal the README and the user secret use.
    [Fact]
    public void ConfigurationKey_Value_IsLiteral()
    {
        Assert.Equal("ConnectionStrings:PromptToPixels", SchemaToolCommand.ConfigurationKey);
    }

    // Runs the command with the fixed time, the filesystem root as the start folder, and a new StringWriter, and returns
    // the exit code and everything written.
    private static async Task<(int ExitCode, string Output)> RunAsync(
        IReadOnlyList<string> args,
        string? connectionString)
    {
        using StringWriter writer = new();
        int exitCode = await SchemaToolCommand.RunAsync(
            args,
            connectionString,
            FixedTime.Value,
            FilesystemRoot,
            writer,
            TestContext.Current.CancellationToken);
        return (exitCode, writer.ToString());
    }

    // Cuts the output into its lines, whatever line ending WriteLine used.
    private static string[] Lines(string output)
    {
        List<string> lines = [];
        using StringReader reader = new(output);
        while (reader.ReadLine() is { } line)
        {
            lines.Add(line);
        }

        return lines.ToArray();
    }

    // The server connection string, read the way the fixtures read it.
    private static string ServerConnectionString()
    {
        return TestDatabaseSettings.Read().ConnectionString;
    }

    // Creates a scratch database with the schema, applied with the fixed time.
    private static Task<ScratchDatabase> CreateWithSchemaAsync()
    {
        return ScratchDatabase.CreateWithSchemaAsync(
            ServerConnectionString(),
            FixedTime.Value,
            TestContext.Current.CancellationToken);
    }
}
