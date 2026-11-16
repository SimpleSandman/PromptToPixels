namespace PromptToPixels.Integrations.Processes;

/// <summary>
/// Runs an external process to completion and returns what it printed and how it ended.
/// </summary>
/// <remarks>
/// This is the seam between code that drives a command-line tool and the operating system. Callers such as
/// <see cref="LmStudio.LmStudioController"/> are tested with a fake runner that returns canned results, so their logic
/// is tested without starting the real tool. <see cref="SystemProcessRunner"/> is the real implementation.
/// </remarks>
public interface IProcessRunner
{
    /// <summary>Starts <paramref name="fileName"/> with <paramref name="arguments"/> and waits for it to exit or time out.</summary>
    /// <param name="fileName">The executable to start, by name or by path.</param>
    /// <param name="arguments">The arguments, each passed to the process as one argument, unchanged.</param>
    /// <param name="timeout">How long the process may run before it is killed. Must be greater than zero.</param>
    /// <param name="ct">Cancels the run. A running process is killed.</param>
    /// <returns>The exit code (null after a timeout), both output texts, whether it timed out, and how long it ran.</returns>
    Task<ProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken ct);
}
