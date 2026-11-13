using PromptToPixels.Harness.ComfyUi;

using Xunit;

namespace PromptToPixels.Harness.Tests.ComfyUi;

/// <summary>
/// Tests SystemStatsParser against a sanitized real ComfyUI /system_stats response and against
/// broken responses that would leave the harness with nothing to measure.
/// </summary>
/// <remarks>
/// Interview angle: contract testing against a captured fixture. The happy path uses a real response,
/// not hand-written JSON, so the parser is shown to match what ComfyUI actually sends. The failure tests
/// show a bad response fails right away with a message naming the field, instead of a NullReferenceException three layers later.
/// </remarks>
public class SystemStatsParserTests
{
    // Reads the saved fixture. The test csproj copies Fixtures\** next to the test binary.
    private static string ReadFixture()
    {
        return File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "system_stats.sample.json"));
    }

    // Proves the real response parses into the versions and the one device, with exact byte values (not rounded GB).
    [Fact]
    public void Parse_Fixture_ReadsVersionsAndDevice()
    {
        SystemStats stats = SystemStatsParser.Parse(ReadFixture());

        Assert.Equal("0.44.2", stats.ComfyUiVersion);
        Assert.Equal("2.12.0+rocm7.14.0", stats.PyTorchVersion);
        GpuDevice device = Assert.Single(stats.Devices);
        Assert.Equal("cuda:0 AMD Radeon RX 9070 XT : native", device.Name);
        Assert.Equal(17_095_983_104L, device.VramTotalBytes);
        Assert.Equal(16_920_805_376L, device.VramFreeBytes);
    }

    // Proves the GB helpers use binary units (1024^3). The thresholds came from Task Manager, which shows binary GB,
    // so ComfyUI's numbers have to be converted the same way to be comparable. The fixture's 17095983104 bytes
    // is exactly 15.921875 GB in binary units (it would be 17.10 in decimal units).
    [Fact]
    public void Parse_Fixture_GbHelpersUseBinaryUnits()
    {
        GpuDevice device = Assert.Single(SystemStatsParser.Parse(ReadFixture()).Devices);

        Assert.Equal(15.921875, device.VramTotalGb);
    }

    // Proves the binary conversion on a round number: 5 GiB of bytes is 5.0 GB, not the 5.37 a 10^9 divisor would give.
    [Fact]
    public void GpuDevice_GbHelpers_DivideBy1024Cubed()
    {
        GpuDevice device = new("test", VramTotalBytes: 5_368_709_120L, VramFreeBytes: 2_684_354_560L);

        Assert.Equal(5.0, device.VramTotalGb);
        Assert.Equal(2.5, device.VramFreeGb);
    }

    // Proves a response with no usable devices fails with a clear message. Missing, null, and empty arrays
    // all mean ComfyUI has no GPU to measure.
    [Theory]
    [InlineData("""{"system":{"comfyui_version":"0.44.2","pytorch_version":"2.12.0"}}""")]
    [InlineData("""{"system":{"comfyui_version":"0.44.2","pytorch_version":"2.12.0"},"devices":null}""")]
    [InlineData("""{"system":{"comfyui_version":"0.44.2","pytorch_version":"2.12.0"},"devices":[]}""")]
    public void Parse_NoDevices_ThrowsClearError(string json)
    {
        FormatException ex = Assert.Throws<FormatException>(() => SystemStatsParser.Parse(json));

        Assert.Contains("contains no devices", ex.Message);
    }

    // Proves a missing or wrongly typed required field is named in the error, so the cause is clear from the message alone.
    [Theory]
    [InlineData("""{"system":{"pytorch_version":"2.12.0"},"devices":[]}""", "system.comfyui_version")]
    [InlineData("""{"system":{"comfyui_version":"0.44.2","pytorch_version":2},"devices":[]}""", "system.pytorch_version")]
    [InlineData("""{"system":{"comfyui_version":"0.44.2","pytorch_version":"2.12.0"},"devices":[{"name":"gpu","vram_free":1}]}""", "devices[0].vram_total")]
    [InlineData("""{"system":{"comfyui_version":"0.44.2","pytorch_version":"2.12.0"},"devices":[{"name":"gpu","vram_total":1.5,"vram_free":1}]}""", "devices[0].vram_total")]
    [InlineData("""{"devices":[]}""", "\"system\"")]
    public void Parse_MissingOrWrongField_NamesTheField(string json, string expectedFieldInMessage)
    {
        FormatException ex = Assert.Throws<FormatException>(() => SystemStatsParser.Parse(json));

        Assert.Contains(expectedFieldInMessage, ex.Message);
    }

    // Proves malformed JSON becomes the same FormatException type, with the JsonException kept as InnerException.
    // Callers handle one exception type.
    [Fact]
    public void Parse_InvalidJson_ThrowsFormatException()
    {
        FormatException ex = Assert.Throws<FormatException>(() => SystemStatsParser.Parse("{not json"));

        Assert.IsAssignableFrom<System.Text.Json.JsonException>(ex.InnerException);
    }
}