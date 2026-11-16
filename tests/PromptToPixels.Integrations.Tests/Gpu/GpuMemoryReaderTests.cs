using PromptToPixels.Integrations.Gpu;

using Xunit;

namespace PromptToPixels.Integrations.Tests.Gpu;

/// <summary>
/// Tests GpuMemoryReader against a fake counter source that returns queued snapshots and counts its calls. Nothing here
/// reads a performance counter.
/// </summary>
/// <remarks>
/// Interview angle: a thin coordinator tested at its seam. The reader only reads once and hands the result to the
/// selector, so these tests pin what it adds: the default floor's exact value, that the floor reaches the selector,
/// that every Read asks the source again instead of returning a cached reading, and that bad arguments fail when the
/// reader is built.
/// </remarks>
public class GpuMemoryReaderTests
{
    // Captured on the developer's machine; see GpuAdapterSelectorTests for the full snapshot.
    private const string CapturedGpu = "luid_0x00000000_0x00017D23_phys_0";
    private const long CapturedGpuDedicated = 2_961_227_776L;
    private const long CapturedGpuShared = 392_667_136L;
    private const string CapturedSecondAdapter = "luid_0x00000000_0x0001A0A5_phys_0";

    private static readonly GpuLuid CapturedGpuLuid = new(0x00000000u, 0x00017D23u);

    // The captured snapshot: both adapters in both lists.
    private static GpuCounterSnapshot CapturedSnapshot()
    {
        return new GpuCounterSnapshot(
            [new(CapturedGpu, CapturedGpuDedicated), new(CapturedSecondAdapter, 0L)],
            [new(CapturedGpu, CapturedGpuShared), new(CapturedSecondAdapter, 8_192L)]);
    }

    // A snapshot with only the captured GPU, at the given dedicated and shared values.
    private static GpuCounterSnapshot GpuOnly(long dedicatedBytes, long sharedBytes)
    {
        return new GpuCounterSnapshot([new(CapturedGpu, dedicatedBytes)], [new(CapturedGpu, sharedBytes)]);
    }

    // Proves the default floor is exactly 256 MiB, written out as a product so a changed constant fails here.
    [Fact]
    public void DefaultMinimumDedicatedBytes_Is256MiB()
    {
        Assert.Equal(256L * 1024 * 1024, GpuMemoryReader.DefaultMinimumDedicatedBytes);
    }

    // Proves Read returns the selector's choice for the source's snapshot and reads the source exactly once.
    [Fact]
    public void Read_CapturedSnapshot_ReturnsSelectionAndReadsSourceOnce()
    {
        FakeGpuCounterSource source = new();
        source.Enqueue(CapturedSnapshot());
        GpuMemoryReader reader = new(source);

        GpuMemoryReading reading = reader.Read();

        Assert.Equal(new GpuMemoryReading(CapturedGpuLuid, CapturedGpuDedicated, CapturedGpuShared), reading);
        Assert.Equal(1, source.CallCount);
    }

    // Proves a reader built without a floor uses the 256 MiB default: an adapter at exactly 268435456 bytes does not
    // qualify, and the message states that floor.
    [Fact]
    public void Read_NoFloorGiven_AdapterAtExactlyDefaultFloorThrows()
    {
        FakeGpuCounterSource source = new();
        source.Enqueue(GpuOnly(268_435_456L, CapturedGpuShared));
        GpuMemoryReader reader = new(source);

        GpuCounterDataException ex = Assert.Throws<GpuCounterDataException>(reader.Read);

        Assert.Equal(
            "No GPU adapter has more than 268435456 bytes of dedicated memory in use, so the adapter in use cannot be chosen. Adapters seen: 0x00000000_0x00017d23=268435456.",
            ex.Message);
    }

    // Proves a custom floor reaches the selector: with a floor of 1000, an adapter at 1001 bytes is chosen, which the
    // default floor would have rejected.
    [Fact]
    public void Read_CustomFloor_ChoosesAdapterOneByteAbove()
    {
        FakeGpuCounterSource source = new();
        source.Enqueue(GpuOnly(1_001L, 0L));
        GpuMemoryReader reader = new(source, minimumDedicatedBytes: 1_000L);

        GpuMemoryReading reading = reader.Read();

        Assert.Equal(new GpuMemoryReading(CapturedGpuLuid, 1_001L, 0L), reading);
    }

    // Proves nothing is cached: two Reads ask the source twice and return the two different readings, in order.
    [Fact]
    public void Read_Twice_ReadsSourceTwiceAndReturnsBothReadings()
    {
        FakeGpuCounterSource source = new();
        source.Enqueue(CapturedSnapshot());
        source.Enqueue(GpuOnly(3_000_000_000L, 400_000_000L));
        GpuMemoryReader reader = new(source);

        GpuMemoryReading first = reader.Read();
        GpuMemoryReading second = reader.Read();

        Assert.Equal(new GpuMemoryReading(CapturedGpuLuid, CapturedGpuDedicated, CapturedGpuShared), first);
        Assert.Equal(new GpuMemoryReading(CapturedGpuLuid, 3_000_000_000L, 400_000_000L), second);
        Assert.Equal(2, source.CallCount);
    }

    // Proves a null source fails at construction, naming the parameter, rather than on the first Read.
    [Fact]
    public void Constructor_NullSource_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>("source", () => new GpuMemoryReader(null!));
    }

    // Proves a negative floor fails at construction, naming the parameter, and reads nothing.
    [Fact]
    public void Constructor_NegativeFloor_ThrowsArgumentOutOfRangeException()
    {
        FakeGpuCounterSource source = new();

        Assert.Throws<ArgumentOutOfRangeException>("minimumDedicatedBytes", () => new GpuMemoryReader(source, -1L));
        Assert.Equal(0, source.CallCount);
    }
}
