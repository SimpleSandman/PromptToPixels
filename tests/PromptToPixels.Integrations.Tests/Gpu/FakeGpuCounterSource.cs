using PromptToPixels.Integrations.Gpu;

namespace PromptToPixels.Integrations.Tests.Gpu;

/// <summary>
/// An <see cref="IGpuCounterSource"/> that returns queued snapshots and counts its calls, so
/// <see cref="GpuMemoryReader"/> can be tested without reading any performance counter.
/// </summary>
/// <remarks>
/// Snapshots are returned in the order they were queued. A call with nothing left in the queue throws, so a reader that
/// reads more often than a test expects fails loudly instead of getting a made-up answer.
/// </remarks>
internal sealed class FakeGpuCounterSource : IGpuCounterSource
{
    private readonly Queue<GpuCounterSnapshot> _snapshots = new();

    /// <summary>How many times <see cref="Read"/> has been called, including a call that threw.</summary>
    public int CallCount { get; private set; }

    /// <summary>Queues the snapshot the next call returns.</summary>
    public void Enqueue(GpuCounterSnapshot snapshot)
    {
        _snapshots.Enqueue(snapshot);
    }

    // Counts the call before answering, so an unexpected extra call is visible in CallCount as well as in the exception.
    public GpuCounterSnapshot Read()
    {
        CallCount++;

        if (!_snapshots.TryDequeue(out GpuCounterSnapshot? next))
        {
            throw new InvalidOperationException($"No queued GPU counter snapshot left for call {CallCount}.");
        }

        return next;
    }
}
