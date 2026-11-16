using PromptToPixels.Integrations.Processes;

namespace PromptToPixels.Integrations.Tests.LmStudio;

/// <summary>
/// An <see cref="IProcessRunner"/> that returns queued results and records every call, so
/// <see cref="Integrations.LmStudio.LmStudioController"/> can be tested without starting <c>lms</c> or any other process.
/// </summary>
/// <remarks>
/// Results are returned in the order they were queued. A call with nothing left in the queue throws, so a controller
/// that runs more commands than a test expects fails loudly instead of getting a made-up answer.
/// </remarks>
internal sealed class FakeProcessRunner : IProcessRunner
{
    private readonly Queue<ProcessResult> _results = new();
    private readonly List<RecordedCall> _calls = [];

    /// <summary>One call as the controller made it.</summary>
    /// <param name="FileName">The executable the controller asked for.</param>
    /// <param name="Arguments">A copy of the arguments, taken when the call arrived.</param>
    /// <param name="Timeout">The timeout the controller passed.</param>
    public sealed record RecordedCall(string FileName, IReadOnlyList<string> Arguments, TimeSpan Timeout);

    /// <summary>Every call received so far, in order.</summary>
    public IReadOnlyList<RecordedCall> Calls => _calls;

    /// <summary>Queues the result the next call returns.</summary>
    public void Enqueue(ProcessResult result)
    {
        _results.Enqueue(result);
    }

    // Records the call before answering. The arguments are copied, so a caller that reuses or changes its list later
    // can't change what the test sees.
    public Task<ProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken ct)
    {
        _calls.Add(new RecordedCall(fileName, arguments.ToArray(), timeout));

        if (!_results.TryDequeue(out ProcessResult? next))
        {
            throw new InvalidOperationException($"No queued result left for {fileName} {string.Join(" ", arguments)}.");
        }

        return Task.FromResult(next);
    }
}
