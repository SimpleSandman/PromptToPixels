namespace PromptToPixels.Integrations.Processes;

/// <summary>
/// How one run of an external process ended, as <see cref="IProcessRunner.RunAsync"/> reports it.
/// </summary>
/// <remarks>
/// The runner only reports. It never decides whether the run succeeded, because that depends on the tool: some tools
/// write success messages to standard error, so the caller decides from <see cref="ExitCode"/> and
/// <see cref="TimedOut"/>.
/// </remarks>
/// <param name="ExitCode">The process exit code, or null when the process was killed because it hit its timeout.</param>
/// <param name="StandardOutput">Everything read from standard output, decoded as UTF-8.</param>
/// <param name="StandardError">Everything read from standard error, decoded as UTF-8.</param>
/// <param name="TimedOut">True when the process did not exit within its timeout and was killed.</param>
/// <param name="Duration">The time from just before the process started until its exit was seen or it was killed.</param>
public sealed record ProcessResult(int? ExitCode, string StandardOutput, string StandardError, bool TimedOut, TimeSpan Duration);
