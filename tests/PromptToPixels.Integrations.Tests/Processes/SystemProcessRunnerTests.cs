using System.ComponentModel;

using PromptToPixels.Integrations.Processes;

using Xunit;

namespace PromptToPixels.Integrations.Tests.Processes;

/// <summary>
/// Tests SystemProcessRunner with the real <c>dotnet</c> executable, the one program every machine that builds this
/// repository has, plus argument and cancellation guards that start nothing.
/// </summary>
/// <remarks>
/// Interview angle: a thin, honest integration test of the one class that touches the operating system. Everything
/// above the runner is tested with a fake, so these tests only have to show that the real runner starts a process,
/// collects its output and exit code, lets a start failure through, and checks its inputs before starting anything.
/// They assert outcomes only, never durations, so a slow machine can't fail them. The guard tests pass the name of an
/// executable that does not exist: getting the guard's exception instead of a Win32Exception proves nothing was started.
/// </remarks>
public class SystemProcessRunnerTests
{
    // An executable name no machine has. Starting it would throw Win32Exception, so a guard test that sees its own
    // exception instead proves the runner never tried to start anything.
    private const string MissingExecutable = "prompttopixels-no-such-executable-for-test";

    // The .NET CLI reads this variable and sends no telemetry when it is "1".
    private const string TelemetryOptOut = "DOTNET_CLI_TELEMETRY_OPTOUT";

    // Far longer than dotnet needs, so a slow machine can't make a test time out. No test asserts a duration.
    private static readonly TimeSpan GenerousTimeout = TimeSpan.FromMinutes(2);

    // Runs dotnet with DOTNET_CLI_TELEMETRY_OPTOUT set to "1" in this test process for the duration of the call. The
    // child inherits the test process's environment, so it sends no CLI telemetry and the tests stay off the network.
    // The previous value (null when it was unset) is restored in finally, and setting null removes the variable again.
    // Both callers are in this class, so xUnit runs them one after the other and they can't race on the variable.
    private static async Task<ProcessResult> RunDotnetWithoutTelemetryAsync(params string[] arguments)
    {
        string? previous = Environment.GetEnvironmentVariable(TelemetryOptOut);
        try
        {
            Environment.SetEnvironmentVariable(TelemetryOptOut, "1");
            return await new SystemProcessRunner().RunAsync("dotnet", arguments, GenerousTimeout, TestContext.Current.CancellationToken);
        }
        finally
        {
            Environment.SetEnvironmentVariable(TelemetryOptOut, previous);
        }
    }

    // Proves a real process runs to completion: dotnet --version exits with code 0, its standard output is read (it
    // starts with digits and a dot, like "10.0.100"), and the result is not marked as timed out.
    [Fact]
    public async Task RunAsync_DotnetVersion_ExitsZeroWithVersionNumber()
    {
        ProcessResult result = await RunDotnetWithoutTelemetryAsync("--version");

        Assert.Equal(0, result.ExitCode);
        Assert.Matches("^[0-9]+\\.", result.StandardOutput);
        Assert.False(result.TimedOut);
    }

    // Proves a non-zero exit code is reported as it is, not turned into an exception: the runner leaves judging the
    // exit code to its caller. An unknown dotnet command exits with a non-zero code.
    [Fact]
    public async Task RunAsync_UnknownDotnetCommand_ExitsNonZero()
    {
        ProcessResult result = await RunDotnetWithoutTelemetryAsync("no-such-command-for-test");

        Assert.NotNull(result.ExitCode);
        Assert.NotEqual(0, result.ExitCode);
        Assert.False(result.TimedOut);
    }

    // Proves an executable that cannot be started lets the framework's Win32Exception through, instead of returning a
    // made-up result that a caller could mistake for a run.
    [Fact]
    public async Task RunAsync_MissingExecutable_ThrowsWin32Exception()
    {
        SystemProcessRunner runner = new();

        await Assert.ThrowsAsync<Win32Exception>(
            () => runner.RunAsync(MissingExecutable, [], GenerousTimeout, TestContext.Current.CancellationToken));
    }

    // Proves a zero timeout is rejected, naming the parameter, before anything starts. A zero timeout would kill every
    // process at once.
    [Fact]
    public async Task RunAsync_ZeroTimeout_ThrowsArgumentOutOfRangeException()
    {
        SystemProcessRunner runner = new();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            "timeout",
            () => runner.RunAsync(MissingExecutable, [], TimeSpan.Zero, TestContext.Current.CancellationToken));
    }

    // Proves a timeout too long for the timer (TimeSpan.MaxValue) throws ArgumentOutOfRangeException before anything
    // starts: the runner arms the timer before the start, so the timer rejects it first, and with the missing executable
    // an attempted start would have thrown Win32Exception instead. Without that order, a started process would be left
    // running with no timeout. The parameter name is not asserted, because it comes from the framework's timer.
    [Fact]
    public async Task RunAsync_TimeoutTooLongForTimer_ThrowsArgumentOutOfRangeException()
    {
        SystemProcessRunner runner = new();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => runner.RunAsync(MissingExecutable, [], TimeSpan.MaxValue, TestContext.Current.CancellationToken));
    }

    // Proves a null file name is an ArgumentNullException naming the parameter.
    [Fact]
    public async Task RunAsync_NullFileName_ThrowsArgumentNullException()
    {
        SystemProcessRunner runner = new();

        await Assert.ThrowsAsync<ArgumentNullException>(
            "fileName",
            () => runner.RunAsync(null!, [], GenerousTimeout, TestContext.Current.CancellationToken));
    }

    // Proves null arguments are an ArgumentNullException naming the parameter, before anything starts.
    [Fact]
    public async Task RunAsync_NullArguments_ThrowsArgumentNullException()
    {
        SystemProcessRunner runner = new();

        await Assert.ThrowsAsync<ArgumentNullException>(
            "arguments",
            () => runner.RunAsync(MissingExecutable, null!, GenerousTimeout, TestContext.Current.CancellationToken));
    }

    // Proves a token that is already cancelled throws exactly OperationCanceledException and starts nothing: with the
    // missing executable, an attempted start would have thrown Win32Exception instead.
    [Fact]
    public async Task RunAsync_CancelledToken_ThrowsOperationCanceledException()
    {
        SystemProcessRunner runner = new();
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => runner.RunAsync(MissingExecutable, [], GenerousTimeout, cancellation.Token));
    }
}
