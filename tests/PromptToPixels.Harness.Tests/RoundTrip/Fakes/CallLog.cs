namespace PromptToPixels.Harness.Tests.RoundTrip.Fakes;

/// <summary>One call a fake received.</summary>
/// <param name="Method">Which method was called, as one of the <see cref="CallNames"/> constants.</param>
/// <param name="Token">The cancellation token the call was given, or null for a method that takes none.</param>
internal sealed record CallEntry(string Method, CancellationToken? Token);

/// <summary>
/// The names the fakes write into the <see cref="CallLog"/>: the interface and the method, or "delay" for the delay
/// function.
/// </summary>
/// <remarks>
/// Constants, so a test can name a call in an <c>[InlineData]</c> attribute and a typo fails the build instead of
/// matching nothing.
/// </remarks>
internal static class CallNames
{
    public const string GpuRead = "IGpuMemoryReader.Read";
    public const string MemoryRead = "ISystemMemoryReader.Read";
    public const string Stats = "IComfyUiClient.GetSystemStatsAsync";
    public const string Submit = "IComfyUiClient.SubmitPromptAsync";
    public const string Wait = "IComfyUiClient.WaitForCompletionAsync";
    public const string Free = "IComfyUiClient.FreeAsync";
    public const string GetHistory = "IComfyUiClient.GetHistoryAsync";
    public const string Load = "ILmStudioController.LoadModelAsync";
    public const string UnloadAll = "ILmStudioController.UnloadAllAsync";
    public const string GetLoadedModels = "ILmStudioController.GetLoadedModelsAsync";
    public const string Delay = "delay";
}

/// <summary>
/// The one log all fakes of a scenario share. It records every call in the order it arrived, across all fakes, and can
/// make the n-th call of a method throw.
/// </summary>
/// <remarks>
/// One shared log, not one list per fake, because the runner's contract is an order across four dependencies and a
/// delay: "unload, then free, then wait, then sample". Separate lists could not show that. The failure plan lives here
/// too, so one line sets up a failure in any fake, and a call that throws is still in the log.
/// </remarks>
internal sealed class CallLog
{
    private readonly List<CallEntry> _entries = [];
    private readonly Dictionary<string, int> _counts = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Method, int Occurrence), Exception> _failures = [];

    /// <summary>Every call so far, in order.</summary>
    public IReadOnlyList<CallEntry> Entries => _entries;

    /// <summary>The method names of every call so far, in order.</summary>
    public IEnumerable<string> Methods => _entries.Select(entry => entry.Method);

    /// <summary>Makes the <paramref name="occurrence"/>-th call of <paramref name="method"/> throw <paramref name="exception"/>.</summary>
    /// <param name="method">One of the <see cref="CallNames"/> constants.</param>
    /// <param name="occurrence">Which call of that method throws, counted from 1.</param>
    /// <param name="exception">The instance to throw, so a test can check that the same instance comes back.</param>
    public void ThrowOn(string method, int occurrence, Exception exception)
    {
        _failures.Add((method, occurrence), exception);
    }

    /// <summary>
    /// Appends one entry, then throws if this call was planned to fail. Every fake method calls this first.
    /// </summary>
    /// <returns>How many times <paramref name="method"/> has been called, this call included.</returns>
    public int Record(string method, CancellationToken? token)
    {
        // The entry is added before the throw, so a failing call shows up in the log like any other.
        _entries.Add(new CallEntry(method, token));

        int count = _counts.GetValueOrDefault(method) + 1;
        _counts[method] = count;

        if (_failures.TryGetValue((method, count), out Exception? planned))
        {
            throw planned;
        }

        return count;
    }
}
