using PromptToPixels.Data.Scratch;

using Xunit;

namespace PromptToPixels.Data.Tests.Scratch;

/// <summary>
/// Tests the argument checks of ScratchDatabase.CreateAsync and ScratchDatabase.DropAsync, none of which needs a server.
/// </summary>
/// <remarks>
/// Interview angle: proving a guard runs before any side effect. Every test passes a connection string that leads to a
/// port where no server listens, so a guard that let a call through would end in a connection error instead of the
/// expected argument exception. The order of the checks in DropAsync is tested too: with a bad name and a null
/// connection string, the name is what gets refused, which shows the name is looked at first.
/// </remarks>
public class ScratchDatabaseGuardTests
{
    // A connection string that leads nowhere: no server listens on port 1, and it holds no password.
    private const string NowhereConnectionString = "Host=127.0.0.1;Port=1;Database=prompttopixels;Username=nobody";

    // A name of the exact scratch shape.
    private const string ValidName = "p2p_test_0123456789abcdef0123456789abcdef";

    // Proves DropAsync refuses the development database's name with exactly ArgumentException naming the parameter name,
    // so the development database cannot be dropped through this class.
    [Fact]
    public async Task DropAsync_DevelopmentDatabaseName_ThrowsArgumentExceptionNamingName()
    {
        await Assert.ThrowsAsync<ArgumentException>(
            "name",
            () => ScratchDatabase.DropAsync(NowhereConnectionString, "prompttopixels", TestContext.Current.CancellationToken));
    }

    // Proves DropAsync refuses a null name, an empty name, the server's own databases, and the bare prefix in the same
    // way, before it tries to connect.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("postgres")]
    [InlineData("template1")]
    [InlineData("p2p_test_")]
    public async Task DropAsync_NameOfOtherShape_ThrowsArgumentExceptionNamingName(string? name)
    {
        await Assert.ThrowsAsync<ArgumentException>(
            "name",
            () => ScratchDatabase.DropAsync(NowhereConnectionString, name!, TestContext.Current.CancellationToken));
    }

    // Proves CreateAsync refuses a null connection string with ArgumentNullException naming it.
    [Fact]
    public async Task CreateAsync_NullConnectionString_ThrowsArgumentNullException()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(
            "serverConnectionString",
            () => ScratchDatabase.CreateAsync(null!, TestContext.Current.CancellationToken));
    }

    // Proves CreateAsync refuses an empty connection string, and one of only a space, with exactly ArgumentException
    // naming it.
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public async Task CreateAsync_EmptyOrBlankConnectionString_ThrowsArgumentException(string serverConnectionString)
    {
        await Assert.ThrowsAsync<ArgumentException>(
            "serverConnectionString",
            () => ScratchDatabase.CreateAsync(serverConnectionString, TestContext.Current.CancellationToken));
    }

    // Proves DropAsync checks the name before the connection string: with a null connection string and the development
    // database's name, the exception names the name, not the connection string.
    [Fact]
    public async Task DropAsync_NullConnectionStringAndInvalidName_ChecksNameFirst()
    {
        await Assert.ThrowsAsync<ArgumentException>(
            "name",
            () => ScratchDatabase.DropAsync(null!, "prompttopixels", TestContext.Current.CancellationToken));
    }

    // Proves DropAsync, given a valid name, refuses a null connection string with ArgumentNullException naming it.
    [Fact]
    public async Task DropAsync_NullConnectionStringAndValidName_ThrowsArgumentNullException()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(
            "serverConnectionString",
            () => ScratchDatabase.DropAsync(null!, ValidName, TestContext.Current.CancellationToken));
    }

    // Proves DropAsync, given a valid name, refuses an empty connection string, and one of only a space, with exactly
    // ArgumentException naming it, the same check CreateAsync makes.
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public async Task DropAsync_EmptyOrBlankConnectionStringAndValidName_ThrowsArgumentException(string serverConnectionString)
    {
        await Assert.ThrowsAsync<ArgumentException>(
            "serverConnectionString",
            () => ScratchDatabase.DropAsync(serverConnectionString, ValidName, TestContext.Current.CancellationToken));
    }
}
