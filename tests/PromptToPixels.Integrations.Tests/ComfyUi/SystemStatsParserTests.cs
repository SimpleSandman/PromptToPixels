using System.Text.Json.Nodes;

using PromptToPixels.Integrations.ComfyUi;

using Xunit;

namespace PromptToPixels.Integrations.Tests.ComfyUi;

/// <summary>
/// Tests SystemStatsParser against two sanitized real ComfyUI /system_stats responses (a trimmed sample and
/// the full shape) and against broken responses that would leave the harness with nothing to measure.
/// </summary>
/// <remarks>
/// Interview angle: contract testing against a captured fixture. The happy path uses a real response,
/// not hand-written JSON, so the parser is shown to match what ComfyUI actually sends. The full fixture keeps
/// every field ComfyUI sent, so it proves fields the parser doesn't read can't break it. The failure tests
/// show a bad response fails right away with a message naming the field, instead of a NullReferenceException three layers later.
/// </remarks>
public class SystemStatsParserTests
{
    // The trimmed fixture: fields the parser doesn't read were removed. See the test project README.
    private const string SampleFixture = "system_stats.sample.json";

    // The full-shape fixture: every field ComfyUI sent, with local paths sanitized by substitution.
    private const string FullFixture = "system_stats.full.json";

    // A device entry with every required field, for tests that need one valid entry before a broken one.
    private const string ValidDevice = """{"name":"gpu","vram_total":2,"vram_free":1}""";

    // Reads a saved fixture by file name. The test csproj copies Fixtures\** next to the test binary.
    private static string ReadFixture(string fileName)
    {
        return File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", fileName));
    }

    // A response with a valid "system" object and the given raw JSON as the "devices" value, so a test
    // changes only the devices part. $$ makes single braces literal; {{...}} is the interpolation.
    private static string WithDevices(string devicesJson)
    {
        return $$"""{"system":{"comfyui_version":"0.44.2","pytorch_version":"2.12.0"},"devices":{{devicesJson}}}""";
    }

    // Removes every property of the object except the named ones, and returns how many it removed.
    // The keys are copied to a list first, because a JsonObject can't be changed while it is being enumerated.
    private static int KeepOnly(JsonObject obj, params string[] keep)
    {
        List<string> unread = obj.Select(property => property.Key).Where(key => Array.IndexOf(keep, key) < 0).ToList();
        foreach (string key in unread)
        {
            obj.Remove(key);
        }

        return unread.Count;
    }

    // Proves the real response parses into the versions and the one device, with exact byte values (not rounded GB).
    [Fact]
    public void Parse_Fixture_ReadsVersionsAndDevice()
    {
        SystemStats stats = SystemStatsParser.Parse(ReadFixture(SampleFixture));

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
        GpuDevice device = Assert.Single(SystemStatsParser.Parse(ReadFixture(SampleFixture)).Devices);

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
    [InlineData("""{"system":{"comfyui_version":"0.44.2","pytorch_version":"2.12.0"},"devices":[{"vram_total":1,"vram_free":1}]}""", "devices[0].name")]
    [InlineData("""{"system":{"comfyui_version":"0.44.2","pytorch_version":"2.12.0"},"devices":[{"name":"gpu","vram_total":1}]}""", "devices[0].vram_free")]
    [InlineData("""{"system":{"comfyui_version":"0.44.2","pytorch_version":"2.12.0"},"devices":[{"name":"gpu","vram_total":9223372036854775808,"vram_free":1}]}""", "devices[0].vram_total")] // long.MaxValue + 1.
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

    // Proves valid JSON that is not an object (an array, a string, a number, or the null literal) is rejected with a
    // clear message. Without the check, TryGetProperty would throw InvalidOperationException on a non-object.
    [Theory]
    [InlineData("[]")]
    [InlineData("\"text\"")]
    [InlineData("42")]
    [InlineData("null")]
    public void Parse_RootNotObject_ThrowsClearError(string json)
    {
        FormatException ex = Assert.Throws<FormatException>(() => SystemStatsParser.Parse(json));

        Assert.Equal("ComfyUI /system_stats response is not a JSON object.", ex.Message);
    }

    // Proves a "devices" value that is present but not an array (an object, a string, a number) is reported as a
    // type error, not mistaken for "no devices". Missing and null are the no-devices case, tested above.
    [Theory]
    [InlineData("{}")]
    [InlineData("\"gpu\"")]
    [InlineData("1")]
    public void Parse_DevicesNotArray_ThrowsClearError(string devicesJson)
    {
        FormatException ex = Assert.Throws<FormatException>(() => SystemStatsParser.Parse(WithDevices(devicesJson)));

        Assert.Equal("ComfyUI /system_stats field \"devices\" is not an array.", ex.Message);
    }

    // Proves a "devices" entry that is not an object is rejected, and the message names its index. The second case
    // puts a valid entry first, so the index is shown to be the bad entry's own and not always 0.
    [Theory]
    [InlineData("[1]", "devices[0]")]
    [InlineData("[" + ValidDevice + ",null]", "devices[1]")]
    public void Parse_DeviceEntryNotObject_NamesItsIndex(string devicesJson, string expectedPath)
    {
        FormatException ex = Assert.Throws<FormatException>(() => SystemStatsParser.Parse(WithDevices(devicesJson)));

        Assert.Equal($"ComfyUI /system_stats field \"{expectedPath}\" is not an object.", ex.Message);
    }

    // Proves long.MaxValue bytes still parses, so the "too large for a long" check sits exactly at the long boundary.
    // The long.MaxValue + 1 row in Parse_MissingOrWrongField_NamesTheField is the other side of it.
    [Fact]
    public void Parse_ByteCountAtLongMaxValue_Succeeds()
    {
        SystemStats stats = SystemStatsParser.Parse(WithDevices("""[{"name":"gpu","vram_total":9223372036854775807,"vram_free":1}]"""));

        Assert.Equal(long.MaxValue, Assert.Single(stats.Devices).VramTotalBytes);
    }

    // Proves a negative byte count is rejected and the message names the field. No amount of memory is below zero, so
    // -1 can only be a broken response. The whole message is compared, not just the path, because the "missing or not a
    // whole number" message names the path too; matching it exactly shows the throw comes from the negative check.
    [Theory]
    [InlineData("""[{"name":"gpu","vram_total":-1,"vram_free":1}]""", "devices[0].vram_total")]
    [InlineData("""[{"name":"gpu","vram_total":2,"vram_free":-1}]""", "devices[0].vram_free")]
    public void Parse_NegativeByteCount_NamesTheField(string devicesJson, string expectedPath)
    {
        FormatException ex = Assert.Throws<FormatException>(() => SystemStatsParser.Parse(WithDevices(devicesJson)));

        Assert.Equal($"ComfyUI /system_stats field \"{expectedPath}\" is a negative number of bytes.", ex.Message);
    }

    // Proves 0 bytes is accepted for both fields and stored as 0, so the negative check sits exactly at zero.
    // The -1 rows in Parse_NegativeByteCount_NamesTheField are the other side of it.
    [Fact]
    public void Parse_ZeroByteCounts_Succeeds()
    {
        SystemStats stats = SystemStatsParser.Parse(WithDevices("""[{"name":"gpu","vram_total":0,"vram_free":0}]"""));

        GpuDevice device = Assert.Single(stats.Devices);
        Assert.Equal(0L, device.VramTotalBytes);
        Assert.Equal(0L, device.VramFreeBytes);
    }

    // Proves a null argument is an ArgumentNullException naming "json", not a FormatException. Null is a caller bug,
    // while a FormatException means ComfyUI sent something the harness can't use.
    [Fact]
    public void Parse_Null_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>("json", () => SystemStatsParser.Parse(null!));
    }

    // Proves the full real response parses, with every field ComfyUI sent still in it (argv, package versions,
    // deploy_environment, torch_vram_*), to the exact versions and byte values in the file.
    [Fact]
    public void Parse_FullFixture_ReadsVersionsAndDevice()
    {
        SystemStats stats = SystemStatsParser.Parse(ReadFixture(FullFixture));

        Assert.Equal("0.44.2", stats.ComfyUiVersion);
        Assert.Equal("2.12.0+rocm7.14.0", stats.PyTorchVersion);
        GpuDevice device = Assert.Single(stats.Devices);
        Assert.Equal("cuda:0 AMD Radeon RX 9070 XT : native", device.Name);
        Assert.Equal(17_095_983_104L, device.VramTotalBytes);
        Assert.Equal(16_920_805_376L, device.VramFreeBytes);
    }

    // Proves every field the parser doesn't read is ignored. A copy of the full fixture with only the five read fields
    // left (two versions, plus name, vram_total, and vram_free per device) parses to the same values as the original.
    // Both levels must lose at least one field, or the comparison would pass without proving anything.
    [Fact]
    public void Parse_FullFixture_IgnoresUnreadFields()
    {
        string fullJson = ReadFixture(FullFixture);
        JsonObject trimmed = JsonNode.Parse(fullJson)!.AsObject();
        JsonArray devices = trimmed["devices"]!.AsArray();

        Assert.True(KeepOnly(trimmed["system"]!.AsObject(), "comfyui_version", "pytorch_version") > 0);
        Assert.NotEmpty(devices);
        Assert.All(devices, device => Assert.True(KeepOnly(device!.AsObject(), "name", "vram_total", "vram_free") > 0));

        SystemStats fromFull = SystemStatsParser.Parse(fullJson);
        SystemStats fromTrimmed = SystemStatsParser.Parse(trimmed.ToJsonString());

        Assert.Equal(fromTrimmed.ComfyUiVersion, fromFull.ComfyUiVersion);
        Assert.Equal(fromTrimmed.PyTorchVersion, fromFull.PyTorchVersion);
        Assert.Equal(fromTrimmed.Devices, fromFull.Devices);
    }
}