using PromptToPixels.Integrations.Gpu;

using Xunit;

namespace PromptToPixels.Integrations.Tests.Gpu;

/// <summary>
/// Tests GpuAdapterSelector, which picks the one adapter in use from a "GPU Adapter Memory" counter snapshot, using the
/// instance names and byte values captured on the developer's machine plus hand-built edge cases.
/// </summary>
/// <remarks>
/// Interview angle: keeping the decision out of the I/O. The selector is plain code, so every rule runs on any operating
/// system with no counters: the strict floor on both sides, summing phys instances in either hex case, refusing to guess
/// when no adapter or several adapters qualify, never reading a missing shared value as zero, and the order of the
/// guards. Error messages are compared whole, so their fixed adapter order and invariant numbers are pinned too. The
/// LUIDs here are test data only; src never hard-codes one, because a LUID changes between boots.
/// </remarks>
public class GpuAdapterSelectorTests
{
    // Captured on the developer's machine: the GPU and the second listed adapter, with the hex digits in upper case as
    // the .NET API returned them, and their "Dedicated Usage" and "Shared Usage" values in bytes.
    private const string CapturedGpu = "luid_0x00000000_0x00017D23_phys_0";
    private const long CapturedGpuDedicated = 2_961_227_776L;
    private const long CapturedGpuShared = 392_667_136L;
    private const string CapturedSecondAdapter = "luid_0x00000000_0x0001A0A5_phys_0";
    private const long CapturedSecondAdapterDedicated = 0L;
    private const long CapturedSecondAdapterShared = 8_192L;

    // 256 MiB, the reader's default floor.
    private const long Floor = 268_435_456L;

    private static readonly GpuLuid CapturedGpuLuid = new(0x00000000u, 0x00017D23u);

    // The captured shared values of both adapters.
    private static readonly KeyValuePair<string, long>[] CapturedShared =
    [
        new(CapturedGpu, CapturedGpuShared),
        new(CapturedSecondAdapter, CapturedSecondAdapterShared),
    ];

    // The whole captured snapshot: both adapters in both lists.
    private static GpuCounterSnapshot CapturedSnapshot()
    {
        return new GpuCounterSnapshot(
            [new(CapturedGpu, CapturedGpuDedicated), new(CapturedSecondAdapter, CapturedSecondAdapterDedicated)],
            CapturedShared);
    }

    // Proves the captured snapshot gives the GPU: its LUID, its dedicated bytes, and its own shared bytes. The second
    // adapter's shared value (8192) is ignored, not added.
    [Fact]
    public void Select_CapturedSnapshot_ReturnsCapturedGpu()
    {
        GpuMemoryReading reading = GpuAdapterSelector.Select(CapturedSnapshot(), Floor);

        Assert.Equal(new GpuMemoryReading(new GpuLuid(0x00000000u, 0x00017D23u), 2_961_227_776L, 392_667_136L), reading);
    }

    // Proves two phys instances of one LUID are added together for dedicated and for shared, even when one name has
    // upper-case hex and the other lower-case: the case of the hex does not make a different adapter.
    [Fact]
    public void Select_TwoPhysInstancesOfOneLuid_SumsDedicatedAndShared()
    {
        GpuCounterSnapshot snapshot = new(
            [
                new(CapturedGpu, CapturedGpuDedicated),
                new("luid_0x00000000_0x00017d23_phys_1", 1_000L),
                new(CapturedSecondAdapter, CapturedSecondAdapterDedicated),
            ],
            [
                new(CapturedGpu, CapturedGpuShared),
                new("luid_0x00000000_0x00017d23_phys_1", 2_000L),
                new(CapturedSecondAdapter, CapturedSecondAdapterShared),
            ]);

        GpuMemoryReading reading = GpuAdapterSelector.Select(snapshot, Floor);

        Assert.Equal(new GpuMemoryReading(CapturedGpuLuid, 2_961_228_776L, 392_669_136L), reading);
    }

    // Proves the floor is strict: an adapter at exactly the floor does not qualify, so no adapter is chosen.
    [Fact]
    public void Select_DedicatedExactlyAtFloor_Throws()
    {
        GpuCounterSnapshot snapshot = new([new(CapturedGpu, Floor)], [new(CapturedGpu, CapturedGpuShared)]);

        GpuCounterDataException ex = Assert.Throws<GpuCounterDataException>(() => GpuAdapterSelector.Select(snapshot, Floor));

        Assert.Equal(
            "No GPU adapter has more than 268435456 bytes of dedicated memory in use, so the adapter in use cannot be chosen. Adapters seen: 0x00000000_0x00017d23=268435456.",
            ex.Message);
    }

    // Proves one byte above the floor qualifies, so the boundary sits exactly between the floor and the floor plus one.
    [Fact]
    public void Select_DedicatedOneByteAboveFloor_Qualifies()
    {
        GpuCounterSnapshot snapshot = new([new(CapturedGpu, Floor + 1)], [new(CapturedGpu, CapturedGpuShared)]);

        GpuMemoryReading reading = GpuAdapterSelector.Select(snapshot, Floor);

        Assert.Equal(new GpuMemoryReading(CapturedGpuLuid, 268_435_457L, CapturedGpuShared), reading);
    }

    // Proves a second adapter with a small non-zero dedicated value (100 MiB, below the floor) does not count as in
    // use, so the adapter above the floor is chosen instead of the request failing as ambiguous.
    [Fact]
    public void Select_SmallSecondAdapterBesideOneAboveFloor_ChoosesTheOneAbove()
    {
        GpuCounterSnapshot snapshot = new(
            [new(CapturedGpu, CapturedGpuDedicated), new(CapturedSecondAdapter, 104_857_600L)],
            CapturedShared);

        GpuMemoryReading reading = GpuAdapterSelector.Select(snapshot, Floor);

        Assert.Equal(new GpuMemoryReading(CapturedGpuLuid, CapturedGpuDedicated, CapturedGpuShared), reading);
    }

    // Proves that with no adapter above the floor the selector throws instead of guessing, and the message states the
    // floor and lists every adapter with its dedicated bytes, ascending by LUID although the input lists them the other
    // way round.
    [Fact]
    public void Select_NoAdapterAboveFloor_ThrowsListingEveryAdapter()
    {
        GpuCounterSnapshot snapshot = new(
            [new(CapturedSecondAdapter, CapturedSecondAdapterDedicated), new(CapturedGpu, 104_857_600L)],
            CapturedShared);

        GpuCounterDataException ex = Assert.Throws<GpuCounterDataException>(() => GpuAdapterSelector.Select(snapshot, Floor));

        Assert.Equal(
            "No GPU adapter has more than 268435456 bytes of dedicated memory in use, so the adapter in use cannot be chosen. Adapters seen: 0x00000000_0x00017d23=104857600, 0x00000000_0x0001a0a5=0.",
            ex.Message);
    }

    // Proves an empty dedicated list is the same "no adapter" error, with the list shown as "none", not an empty string
    // or a crash on an empty sequence.
    [Fact]
    public void Select_EmptyDedicatedList_ThrowsWithNone()
    {
        GpuCounterSnapshot snapshot = new([], CapturedShared);

        GpuCounterDataException ex = Assert.Throws<GpuCounterDataException>(() => GpuAdapterSelector.Select(snapshot, Floor));

        Assert.Equal(
            "No GPU adapter has more than 268435456 bytes of dedicated memory in use, so the adapter in use cannot be chosen. Adapters seen: none.",
            ex.Message);
    }

    // Proves two adapters above the floor are an error, not a pick, and that the message lists adapters ascending by
    // High and then Low. The input is in descending order, and the first adapter has the larger High (synthetic, 1) but
    // the smaller Low, so keeping the input order or sorting by Low first would both give the wrong text.
    [Fact]
    public void Select_TwoAdaptersAboveFloor_ThrowsListingThemAscending()
    {
        GpuCounterSnapshot snapshot = new(
            [new("luid_0x00000001_0x00017D23_phys_0", CapturedGpuDedicated), new(CapturedSecondAdapter, 314_572_800L)],
            [new("luid_0x00000001_0x00017D23_phys_0", CapturedGpuShared), new(CapturedSecondAdapter, CapturedSecondAdapterShared)]);

        GpuCounterDataException ex = Assert.Throws<GpuCounterDataException>(() => GpuAdapterSelector.Select(snapshot, Floor));

        Assert.Equal(
            "More than one GPU adapter has more than 268435456 bytes of dedicated memory in use, so the adapter in use cannot be chosen. Adapters seen: 0x00000000_0x0001a0a5=314572800, 0x00000001_0x00017d23=2961227776.",
            ex.Message);
    }

    // Proves a missing shared value for the chosen adapter throws instead of being read as zero. The other adapter's
    // shared value is present and is not used in its place.
    [Fact]
    public void Select_QualifyingAdapterHasNoSharedValue_Throws()
    {
        GpuCounterSnapshot snapshot = new(
            [new(CapturedGpu, CapturedGpuDedicated), new(CapturedSecondAdapter, CapturedSecondAdapterDedicated)],
            [new(CapturedSecondAdapter, CapturedSecondAdapterShared)]);

        GpuCounterDataException ex = Assert.Throws<GpuCounterDataException>(() => GpuAdapterSelector.Select(snapshot, Floor));

        Assert.Equal(
            "GPU adapter 0x00000000_0x00017d23 has 2961227776 bytes of dedicated memory in use but no \"Shared Usage\" value.",
            ex.Message);
    }

    // Proves a negative dedicated value is rejected, naming the counter and the instance, even on an adapter that would
    // not have been chosen: a negative byte count means the read is broken.
    [Fact]
    public void Select_NegativeDedicatedValue_ThrowsNamingCounterAndInstance()
    {
        GpuCounterSnapshot snapshot = new(
            [new(CapturedGpu, CapturedGpuDedicated), new(CapturedSecondAdapter, -1L)],
            CapturedShared);

        GpuCounterDataException ex = Assert.Throws<GpuCounterDataException>(() => GpuAdapterSelector.Select(snapshot, Floor));

        Assert.Equal(
            "GPU counter \"Dedicated Usage\" reported a negative value for instance \"luid_0x00000000_0x0001A0A5_phys_0\": -1.",
            ex.Message);
    }

    // Proves a negative shared value is rejected the same way, naming the "Shared Usage" counter and the instance.
    [Fact]
    public void Select_NegativeSharedValue_ThrowsNamingCounterAndInstance()
    {
        GpuCounterSnapshot snapshot = new(
            [new(CapturedGpu, CapturedGpuDedicated), new(CapturedSecondAdapter, CapturedSecondAdapterDedicated)],
            [new(CapturedGpu, CapturedGpuShared), new(CapturedSecondAdapter, -1L)]);

        GpuCounterDataException ex = Assert.Throws<GpuCounterDataException>(() => GpuAdapterSelector.Select(snapshot, Floor));

        Assert.Equal(
            "GPU counter \"Shared Usage\" reported a negative value for instance \"luid_0x00000000_0x0001A0A5_phys_0\": -1.",
            ex.Message);
    }

    // Proves a malformed instance name in the dedicated list surfaces as SumByLuid's FormatException, unwrapped, so a
    // broken name is not mistaken for unusable values.
    [Fact]
    public void Select_MalformedDedicatedName_ThrowsFormatException()
    {
        GpuCounterSnapshot snapshot = new(
            [new(CapturedGpu, CapturedGpuDedicated), new("not_a_counter_name", 0L)],
            CapturedShared);

        Assert.Throws<FormatException>(() => GpuAdapterSelector.Select(snapshot, Floor));
    }

    // Proves a malformed instance name in the shared list is a FormatException too, even though the chosen adapter's
    // own shared value is present: every name is checked, not only the ones that end up used.
    [Fact]
    public void Select_MalformedSharedName_ThrowsFormatException()
    {
        GpuCounterSnapshot snapshot = new(
            [new(CapturedGpu, CapturedGpuDedicated), new(CapturedSecondAdapter, CapturedSecondAdapterDedicated)],
            [new(CapturedGpu, CapturedGpuShared), new("not_a_counter_name", 8_192L)]);

        Assert.Throws<FormatException>(() => GpuAdapterSelector.Select(snapshot, Floor));
    }

    // Proves a null snapshot is an ArgumentNullException naming the parameter.
    [Fact]
    public void Select_NullSnapshot_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>("snapshot", () => GpuAdapterSelector.Select(null!, Floor));
    }

    // Proves a snapshot with a null dedicated list is an ArgumentNullException naming that list, not a
    // NullReferenceException from deep inside the summing.
    [Fact]
    public void Select_NullDedicatedUsage_ThrowsArgumentNullException()
    {
        GpuCounterSnapshot snapshot = new(null!, CapturedShared);

        Assert.Throws<ArgumentNullException>("snapshot.DedicatedUsage", () => GpuAdapterSelector.Select(snapshot, Floor));
    }

    // Proves a snapshot with a null shared list is an ArgumentNullException naming that list.
    [Fact]
    public void Select_NullSharedUsage_ThrowsArgumentNullException()
    {
        GpuCounterSnapshot snapshot = new([new(CapturedGpu, CapturedGpuDedicated)], null!);

        Assert.Throws<ArgumentNullException>("snapshot.SharedUsage", () => GpuAdapterSelector.Select(snapshot, Floor));
    }

    // Proves a negative floor is rejected, naming the parameter, before the snapshot is looked at.
    [Fact]
    public void Select_NegativeFloor_ThrowsArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>("minimumDedicatedBytes", () => GpuAdapterSelector.Select(CapturedSnapshot(), -1L));
    }

    // Proves a floor of zero is allowed: an adapter at 1 byte is chosen, while the second adapter at 0 bytes still does
    // not qualify (0 is not greater than 0). Its shared value of 0 is returned as a real reading, not treated as missing.
    [Fact]
    public void Select_ZeroFloorAndOneByteAdapter_ChoosesIt()
    {
        GpuCounterSnapshot snapshot = new(
            [new(CapturedGpu, 1L), new(CapturedSecondAdapter, CapturedSecondAdapterDedicated)],
            [new(CapturedGpu, 0L), new(CapturedSecondAdapter, CapturedSecondAdapterShared)]);

        GpuMemoryReading reading = GpuAdapterSelector.Select(snapshot, 0L);

        Assert.Equal(new GpuMemoryReading(CapturedGpuLuid, 1L, 0L), reading);
    }
}
