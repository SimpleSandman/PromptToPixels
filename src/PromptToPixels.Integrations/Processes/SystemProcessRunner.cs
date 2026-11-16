using System.Diagnostics;
using System.Text;

namespace PromptToPixels.Integrations.Processes;

/// <summary>
/// Runs an external process with <see cref="Process"/>: no shell, no window, all three standard streams redirected,
/// and a timeout after which the whole process tree is killed.
/// </summary>
/// <remarks>
/// Arguments go through <see cref="ProcessStartInfo.ArgumentList"/>, so each one reaches the process unchanged and no
/// shell ever parses them. Standard input is closed right after the start, so a process that asks a question reads
/// end of input instead of waiting for a key press. Standard output and standard error are read at the same time, as
/// UTF-8, so neither pipe can fill up and block the process. The runner never interprets the output or the exit code;
/// the caller decides what counts as success. Waiting for the pipes to close (and, after a kill, for the process to
/// exit) is limited to 5 seconds, so a pipe that a child process keeps open can't hang the call; any output after that
/// limit is lost.
/// </remarks>
public sealed class SystemProcessRunner : IProcessRunner
{
    // The most time spent waiting for both output pipes to close, plus the process exit after a kill. It applies after a
    // normal exit too, because a child of the process can inherit a pipe and keep it open after the process itself ends.
    private static readonly TimeSpan DrainLimit = TimeSpan.FromSeconds(5);

    // How many characters each read from an output pipe takes at most.
    private const int ReadChunkSize = 4096;

    /// <summary>Starts <paramref name="fileName"/> with <paramref name="arguments"/> and waits for it to exit or time out.</summary>
    /// <param name="fileName">The executable to start, by name (searched for the way the operating system does) or by path.</param>
    /// <param name="arguments">The arguments, each passed to the process as one argument, unchanged.</param>
    /// <param name="timeout">How long the process may run before its process tree is killed. Must be greater than zero.</param>
    /// <param name="ct">Cancels the run. A running process tree is killed before the exception is thrown.</param>
    /// <returns>
    /// The exit code and both output texts. After a timeout, <see cref="ProcessResult.ExitCode"/> is null,
    /// <see cref="ProcessResult.TimedOut"/> is true, and the output is what was read before the kill.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="fileName"/> or <paramref name="arguments"/> is null. Nothing is started.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="timeout"/> is zero or negative, or too long for the timer (such as <see cref="TimeSpan.MaxValue"/>). Nothing is started.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled, before the start (nothing is started) or while the process ran (it is killed).</exception>
    /// <exception cref="System.ComponentModel.Win32Exception">The executable could not be started, for example because it does not exist.</exception>
    public async Task<ProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(timeout, TimeSpan.Zero);

        // Checked after the arguments and before anything starts, so a cancelled token never starts a process.
        ct.ThrowIfCancellationRequested();

        using Process process = new() { StartInfo = CreateStartInfo(fileName, arguments) };

        // The timer is armed before the start, so a timeout too long for the timer throws here, with nothing started,
        // instead of leaving a started process behind.
        using CancellationTokenSource runLimit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        runLimit.CancelAfter(timeout);

        StringBuilder standardOutput = new();
        StringBuilder standardError = new();

        long start = Stopwatch.GetTimestamp();

        // With UseShellExecute false, Start either starts a new process or throws (Win32Exception when the executable
        // can't be started), so its return value carries no information.
        process.Start();
        CloseInput(process);

        // Both pipes are read at once. Reading one to its end before the other could deadlock: a process blocked on a
        // full standard error pipe never closes standard output.
        Task pumps = Task.WhenAll(
            PumpAsync(process.StandardOutput, standardOutput),
            PumpAsync(process.StandardError, standardError));

        try
        {
            await process.WaitForExitAsync(runLimit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Decided now, before the waits below, so a caller cancellation that arrives during the drain doesn't turn
            // a timeout into a cancellation. Anything Kill throws (it failed to end the tree) passes through.
            bool cancelledByCaller = ct.IsCancellationRequested;
            process.Kill(entireProcessTree: true);
            TimeSpan killedAfter = Stopwatch.GetElapsedTime(start);
            await DrainAsync(process, pumps, waitForExit: true).ConfigureAwait(false);

            if (cancelledByCaller)
            {
                throw new OperationCanceledException(ct);
            }

            return new ProcessResult(null, Snapshot(standardOutput), Snapshot(standardError), TimedOut: true, killedAfter);
        }

        TimeSpan duration = Stopwatch.GetElapsedTime(start);
        await DrainAsync(process, pumps, waitForExit: false).ConfigureAwait(false);
        return new ProcessResult(process.ExitCode, Snapshot(standardOutput), Snapshot(standardError), TimedOut: false, duration);
    }

    // No shell (so nothing parses the arguments), no console window, every stream redirected, and UTF-8 output. Each
    // argument goes into ArgumentList, which quotes it for the operating system, instead of one concatenated string.
    private static ProcessStartInfo CreateStartInfo(string fileName, IReadOnlyList<string> arguments)
    {
        ProcessStartInfo startInfo = new()
        {
            FileName = fileName,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        return startInfo;
    }

    // Closes the child's standard input right after the start, so a process that reads a key press gets end of input
    // instead of waiting. Nothing is ever written to it. If the child has already exited, closing can fail with an
    // IOException, which is ignored for the same reason.
    private static void CloseInput(Process process)
    {
        try
        {
            process.StandardInput.Close();
        }
        catch (IOException)
        {
            // The child already closed its end. There was nothing to send anyway.
        }
    }

    // Copies one output pipe into a StringBuilder until the pipe ends. Appends happen under a lock on the builder, so
    // Snapshot can read it while a read is still running (when a pipe outlives the drain limit), which is how a timed-out
    // result gets the output collected so far. A broken pipe, or a reader disposed with the Process, ends the copy like
    // end of stream, so the task never faults and leaves no unobserved exception.
    private static async Task PumpAsync(StreamReader reader, StringBuilder sink)
    {
        char[] buffer = new char[ReadChunkSize];
        try
        {
            int read;
            while ((read = await reader.ReadAsync(buffer.AsMemory(), CancellationToken.None).ConfigureAwait(false)) > 0)
            {
                lock (sink)
                {
                    sink.Append(buffer, 0, read);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            // Treated as end of stream. What was read before stays in the sink.
        }
    }

    // Waits at most DrainLimit in total. After a kill it first waits for the process to exit, because Kill only requests
    // termination and returns before the process is gone. Then it waits for both pipes to reach their end. Running out of
    // time is not an error: the caller takes a snapshot of whatever was read.
    private static async Task DrainAsync(Process process, Task pumps, bool waitForExit)
    {
        using CancellationTokenSource budget = new(DrainLimit);
        try
        {
            if (waitForExit)
            {
                await process.WaitForExitAsync(budget.Token).ConfigureAwait(false);
            }

            await pumps.WaitAsync(budget.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (budget.IsCancellationRequested)
        {
            // Out of time. The output read before the limit is still returned.
        }
    }

    // Reads the builder under the same lock the pump appends under, so the text is never read mid-append.
    private static string Snapshot(StringBuilder sink)
    {
        lock (sink)
        {
            return sink.ToString();
        }
    }
}
