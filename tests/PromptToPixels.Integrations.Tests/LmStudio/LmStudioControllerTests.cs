using System.Globalization;

using PromptToPixels.Integrations.LmStudio;
using PromptToPixels.Integrations.Processes;

using Xunit;

namespace PromptToPixels.Integrations.Tests.LmStudio;

/// <summary>
/// Tests LmStudioController against a fake process runner that replays captured <c>lms</c> results and records each
/// call. Nothing here starts a process.
/// </summary>
/// <remarks>
/// Interview angle: testing a CLI wrapper at the process seam. The controller only sees an IProcessRunner, so a fake
/// runner shows exactly which executable, arguments, and timeout each command would get, and answers with output
/// captured from the real tool. That covers the option rules, the exact command lines (including what is never sent,
/// such as --yes), the order of commands, and every failure path, with no mocking library and no LM Studio. Most tests
/// use options with only the model key set and compare against the literal defaults, so the defaults are pinned too.
/// </remarks>
public class LmStudioControllerTests
{
    // The model key used in the capture. It is also the identifier lms_ps.loaded.json lists.
    private const string ModelKey = "qwen/qwen3.5-9b";

    // What the capture's lms load wrote to standard error on success. Exit code 0 plus this text is a success.
    private const string LoadSucceededText = "Model loaded successfully in 4.43s.";

    // What the capture's lms load with an unknown key printed to standard output before it showed its picker.
    private const string UnknownKeyText = "Cannot find a model matching the provided model key";

    // The default timeouts and executable, as literal values, so a changed default fails a test.
    private static readonly TimeSpan DefaultLoadTimeout = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan DefaultCommandTimeout = TimeSpan.FromSeconds(30);
    private const string DefaultLmsCommand = "lms";

    private static readonly string[] PsArguments = ["ps", "--json"];
    private static readonly string[] UnloadArguments = ["unload", "--all"];

    // The load command line with the default Gpu and ContextLength: the same command the capture ran.
    private static readonly string[] DefaultLoadArguments = ["load", ModelKey, "--gpu", "max", "--context-length", "8192"];

    // Reads a saved fixture by file name. The test csproj copies Fixtures\** next to the test binary.
    private static string ReadFixture(string fileName)
    {
        return File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", fileName));
    }

    // Options with only the required key set, so every other value is its default.
    private static LmStudioOptions DefaultOptions()
    {
        return new LmStudioOptions { ModelKey = ModelKey };
    }

    // A run that exited with the given code. The duration is only checked where a test says so.
    private static ProcessResult Exited(int exitCode, string standardOutput = "", string standardError = "", TimeSpan? duration = null)
    {
        return new ProcessResult(exitCode, standardOutput, standardError, TimedOut: false, Duration: duration ?? TimeSpan.FromSeconds(1));
    }

    // A run that was killed at its timeout: no exit code, and the output read before the kill.
    private static ProcessResult TimedOut(string standardOutput = "")
    {
        return new ProcessResult(null, standardOutput, "", TimedOut: true, Duration: DefaultLoadTimeout);
    }

    // Proves a null runner fails at construction, naming the parameter, rather than on the first command.
    [Fact]
    public void Constructor_NullRunner_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>("runner", () => new LmStudioController(null!, DefaultOptions()));
    }

    // Proves null options fail at construction, naming the parameter.
    [Fact]
    public void Constructor_NullOptions_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>("options", () => new LmStudioController(new FakeProcessRunner(), null!));
    }

    // Proves a model key that could be misread is rejected before any command runs: empty, a key starting with a dash
    // (which could be read as a flag, such as --yes), a space, a double quote, a semicolon, and a trailing newline. The newline row
    // shows the pattern ends in \z: a pattern ending in $ would accept it, because $ also matches before a final newline.
    [Theory]
    [InlineData("")]
    [InlineData("--yes")]
    [InlineData("qwen qwen3.5-9b")]
    [InlineData("qwen/\"qwen3.5-9b")]
    [InlineData("qwen;qwen3.5-9b")]
    [InlineData("qwen/qwen3.5-9b\n")]
    public void Constructor_InvalidModelKey_ThrowsArgumentException(string modelKey)
    {
        LmStudioOptions options = new() { ModelKey = modelKey };

        Assert.Throws<ArgumentException>("options.ModelKey", () => new LmStudioController(new FakeProcessRunner(), options));
    }

    // Proves real key shapes are accepted: the captured key, its variant form with "@", and a key with dots and dashes.
    // The constructor also runs nothing, so building a controller never starts lms.
    [Theory]
    [InlineData("qwen/qwen3.5-9b")]
    [InlineData("qwen/qwen3.5-9b@q4_k_m")]
    [InlineData("text-embedding-nomic-embed-text-v1.5")]
    public void Constructor_ValidModelKey_RunsNothing(string modelKey)
    {
        FakeProcessRunner runner = new();

        _ = new LmStudioController(runner, new LmStudioOptions { ModelKey = modelKey });

        Assert.Empty(runner.Calls);
    }

    // Proves a Gpu value outside "off", "max", or 0 to 1 written with a dot is rejected: empty, the wrong case, a number
    // above 1, a negative number, a trailing semicolon, a fraction above 1 (which a naive [01](\.\d+)? would accept), and
    // a comma as the decimal separator (what a German number format would produce).
    [Theory]
    [InlineData("")]
    [InlineData("MAX")]
    [InlineData("2")]
    [InlineData("-0.5")]
    [InlineData("max;")]
    [InlineData("1.5")]
    [InlineData("0,5")]
    public void Constructor_InvalidGpu_ThrowsArgumentException(string gpu)
    {
        LmStudioOptions options = DefaultOptions() with { Gpu = gpu };

        Assert.Throws<ArgumentException>("options.Gpu", () => new LmStudioController(new FakeProcessRunner(), options));
    }

    // Proves both words and the numbers at and between the ends of the range are accepted, and nothing runs.
    [Theory]
    [InlineData("max")]
    [InlineData("off")]
    [InlineData("0")]
    [InlineData("0.5")]
    [InlineData("1")]
    public void Constructor_ValidGpu_RunsNothing(string gpu)
    {
        FakeProcessRunner runner = new();

        _ = new LmStudioController(runner, DefaultOptions() with { Gpu = gpu });

        Assert.Empty(runner.Calls);
    }

    // Proves a context length of zero or below is rejected, naming the property. Every other test uses 8192 or 4096,
    // which are accepted: the other side of the boundary.
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Constructor_ContextLengthNotPositive_ThrowsArgumentOutOfRangeException(int contextLength)
    {
        LmStudioOptions options = DefaultOptions() with { ContextLength = contextLength };

        Assert.Throws<ArgumentOutOfRangeException>("options.ContextLength", () => new LmStudioController(new FakeProcessRunner(), options));
    }

    // Proves a zero load timeout and a zero command timeout are each rejected, naming the right property. A zero
    // timeout would kill every command at once.
    [Theory]
    [InlineData(nameof(LmStudioOptions.LoadTimeout))]
    [InlineData(nameof(LmStudioOptions.CommandTimeout))]
    public void Constructor_ZeroTimeout_ThrowsArgumentOutOfRangeException(string property)
    {
        LmStudioOptions options = property == nameof(LmStudioOptions.LoadTimeout)
            ? DefaultOptions() with { LoadTimeout = TimeSpan.Zero }
            : DefaultOptions() with { CommandTimeout = TimeSpan.Zero };

        Assert.Throws<ArgumentOutOfRangeException>("options." + property, () => new LmStudioController(new FakeProcessRunner(), options));
    }

    // Proves an empty lms command is rejected at construction instead of failing to start on the first command.
    [Fact]
    public void Constructor_EmptyLmsCommand_ThrowsArgumentException()
    {
        LmStudioOptions options = DefaultOptions() with { LmsCommand = "" };

        Assert.Throws<ArgumentException>("options.LmsCommand", () => new LmStudioController(new FakeProcessRunner(), options));
    }

    // Proves a listing is one call to lms with exactly "ps --json" and the 30-second default command timeout, and that
    // the captured output comes back parsed.
    [Fact]
    public async Task GetLoadedModelsAsync_LoadedFixture_RunsPsJsonAndParses()
    {
        FakeProcessRunner runner = new();
        runner.Enqueue(Exited(0, ReadFixture("lms_ps.loaded.json")));

        IReadOnlyList<LoadedModel> models = await new LmStudioController(runner, DefaultOptions()).GetLoadedModelsAsync(TestContext.Current.CancellationToken);

        Assert.Equal(new LoadedModel(ModelKey, ModelKey, "idle", 8192, 6_548_927_711L), Assert.Single(models));
        FakeProcessRunner.RecordedCall call = Assert.Single(runner.Calls);
        Assert.Equal(DefaultLmsCommand, call.FileName);
        Assert.Equal(PsArguments, call.Arguments);
        Assert.Equal(DefaultCommandTimeout, call.Timeout);
    }

    // Proves exit code 1 with the captured "Error: Model does not exist." (what a listing during a load returned) throws
    // LmStudioCommandException carrying that exact result and the arguments, instead of parsing the empty output.
    [Fact]
    public async Task GetLoadedModelsAsync_ExitCodeOne_ThrowsWithThatResult()
    {
        FakeProcessRunner runner = new();
        ProcessResult result = Exited(1, standardError: "Error: Model does not exist.");
        runner.Enqueue(result);
        LmStudioController controller = new(runner, DefaultOptions());

        LmStudioCommandException ex = await Assert.ThrowsAsync<LmStudioCommandException>(
            () => controller.GetLoadedModelsAsync(TestContext.Current.CancellationToken));

        Assert.Same(result, ex.Result);
        Assert.Equal(PsArguments, ex.Arguments);
        Assert.StartsWith("Listing the loaded models failed.\n", ex.Message);
    }

    // Proves a listing that timed out throws LmStudioCommandException, and the message says it timed out.
    [Fact]
    public async Task GetLoadedModelsAsync_TimedOut_ThrowsCommandException()
    {
        FakeProcessRunner runner = new();
        ProcessResult result = TimedOut();
        runner.Enqueue(result);
        LmStudioController controller = new(runner, DefaultOptions());

        LmStudioCommandException ex = await Assert.ThrowsAsync<LmStudioCommandException>(
            () => controller.GetLoadedModelsAsync(TestContext.Current.CancellationToken));

        Assert.Same(result, ex.Result);
        Assert.Contains("The command timed out.", ex.Message);
    }

    // Proves exit code 0 with output that is not valid JSON throws the parser's FormatException, unwrapped. The output
    // is the first 100 characters of the captured loaded listing: what a listing cut off by the runner's drain limit
    // would look like. It fails loudly instead of reading as "nothing loaded".
    [Fact]
    public async Task GetLoadedModelsAsync_ExitZeroInvalidJson_ThrowsFormatException()
    {
        FakeProcessRunner runner = new();
        runner.Enqueue(Exited(0, ReadFixture("lms_ps.loaded.json")[..100]));
        LmStudioController controller = new(runner, DefaultOptions());

        FormatException ex = await Assert.ThrowsAsync<FormatException>(
            () => controller.GetLoadedModelsAsync(TestContext.Current.CancellationToken));

        Assert.Equal("lms ps --json output is not valid JSON.", ex.Message);
        Assert.Single(runner.Calls);
    }

    // Proves a successful load runs exactly the captured command line (load, the key, --gpu max, --context-length 8192)
    // with the 60-second default load timeout and never -y or --yes, then lists with ps --json, and returns the load
    // command's own duration. The success text on standard error, with exit code 0, is not treated as an error.
    [Fact]
    public async Task LoadModelAsync_Success_LoadsThenListsAndReturnsLoadDuration()
    {
        FakeProcessRunner runner = new();
        runner.Enqueue(Exited(0, standardError: LoadSucceededText, duration: TimeSpan.FromMilliseconds(4720)));
        runner.Enqueue(Exited(0, ReadFixture("lms_ps.loaded.json")));

        TimeSpan duration = await new LmStudioController(runner, DefaultOptions()).LoadModelAsync(TestContext.Current.CancellationToken);

        Assert.Equal(TimeSpan.FromMilliseconds(4720), duration);
        Assert.Equal(2, runner.Calls.Count);

        FakeProcessRunner.RecordedCall load = runner.Calls[0];
        Assert.Equal(DefaultLmsCommand, load.FileName);
        Assert.Equal(DefaultLoadArguments, load.Arguments);
        Assert.Equal(DefaultLoadTimeout, load.Timeout);
        Assert.DoesNotContain("-y", load.Arguments);
        Assert.DoesNotContain("--yes", load.Arguments);

        FakeProcessRunner.RecordedCall list = runner.Calls[1];
        Assert.Equal(DefaultLmsCommand, list.FileName);
        Assert.Equal(PsArguments, list.Arguments);
        Assert.Equal(DefaultCommandTimeout, list.Timeout);
    }

    // Proves a load that exits with a non-zero code throws with the load's result, and that no listing follows: a
    // failed load has nothing to check.
    [Fact]
    public async Task LoadModelAsync_NonZeroExit_ThrowsWithoutListing()
    {
        FakeProcessRunner runner = new();
        ProcessResult result = Exited(1);
        runner.Enqueue(result);
        LmStudioController controller = new(runner, DefaultOptions());

        LmStudioCommandException ex = await Assert.ThrowsAsync<LmStudioCommandException>(
            () => controller.LoadModelAsync(TestContext.Current.CancellationToken));

        Assert.Same(result, ex.Result);
        Assert.Equal(DefaultLoadArguments, ex.Arguments);
        Assert.StartsWith("Loading the model failed.\n", ex.Message);
        Assert.Single(runner.Calls);
    }

    // Proves the captured unknown-key case: lms printed "Cannot find a model matching..." and then waited at its picker
    // until it was killed. The timed-out result throws, the message holds that text and says it timed out, and no
    // listing follows.
    [Fact]
    public async Task LoadModelAsync_TimedOutAtPicker_ThrowsWithCapturedTextWithoutListing()
    {
        FakeProcessRunner runner = new();
        runner.Enqueue(TimedOut(UnknownKeyText));
        LmStudioController controller = new(runner, DefaultOptions());

        LmStudioCommandException ex = await Assert.ThrowsAsync<LmStudioCommandException>(
            () => controller.LoadModelAsync(TestContext.Current.CancellationToken));

        Assert.Contains(UnknownKeyText, ex.Message);
        Assert.Contains("timed out", ex.Message);
        Assert.Single(runner.Calls);
    }

    // Proves exit code 0 alone is not "ready": when the listing afterwards is empty, the load throws. The exception
    // carries the load's own result (so its output is in the message), and the reason says nothing was listed. The
    // whole message is compared to pin the format.
    [Fact]
    public async Task LoadModelAsync_ExitZeroButNothingListed_Throws()
    {
        FakeProcessRunner runner = new();
        ProcessResult load = Exited(0, standardError: LoadSucceededText);
        runner.Enqueue(load);
        runner.Enqueue(Exited(0, ReadFixture("lms_ps.empty.json")));
        LmStudioController controller = new(runner, DefaultOptions());

        LmStudioCommandException ex = await Assert.ThrowsAsync<LmStudioCommandException>(
            () => controller.LoadModelAsync(TestContext.Current.CancellationToken));

        Assert.Same(load, ex.Result);
        Assert.Equal(
            "The load command exited with code 0, but no listed model has the identifier \"qwen/qwen3.5-9b\". Listed identifiers: none.\n"
            + "Arguments: load qwen/qwen3.5-9b --gpu max --context-length 8192\n"
            + "Exit code: 0\n"
            + "Standard output: (empty)\n"
            + "Standard error: " + LoadSucceededText,
            ex.Message);
        Assert.Equal(2, runner.Calls.Count);
    }

    // Proves the load is only accepted when a listed identifier equals the key exactly. Each row lists one hand-written
    // entry that is not a match: a different model, the same key in upper case (the comparison is ordinal), and an entry
    // whose modelKey field matches but whose identifier differs (the identifier is the field compared). The reason
    // names what was listed.
    [Theory]
    [InlineData("text-embedding-nomic-embed-text-v1.5", "text-embedding-nomic-embed-text-v1.5")]
    [InlineData("QWEN/QWEN3.5-9B", "QWEN/QWEN3.5-9B")]
    [InlineData("qwen/qwen3.5-9b-other", "qwen/qwen3.5-9b")]
    public async Task LoadModelAsync_OnlyOtherIdentifierListed_Throws(string identifier, string modelKey)
    {
        string listing = $$"""[{"identifier":"{{identifier}}","modelKey":"{{modelKey}}","status":"idle","contextLength":8192,"sizeBytes":1}]""";
        FakeProcessRunner runner = new();
        runner.Enqueue(Exited(0, standardError: LoadSucceededText));
        runner.Enqueue(Exited(0, listing));
        LmStudioController controller = new(runner, DefaultOptions());

        LmStudioCommandException ex = await Assert.ThrowsAsync<LmStudioCommandException>(
            () => controller.LoadModelAsync(TestContext.Current.CancellationToken));

        Assert.StartsWith(
            $"The load command exited with code 0, but no listed model has the identifier \"qwen/qwen3.5-9b\". Listed identifiers: \"{identifier}\".\n",
            ex.Message);
        Assert.Equal(2, runner.Calls.Count);
    }

    // Proves the context length is sent as plain digits under de-DE too, where a culture-aware number format would
    // write "8.192". The culture is restored in finally so de-DE doesn't leak into other tests on the same thread.
    [Fact]
    public async Task LoadModelAsync_UnderGermanCulture_StillSendsPlainDigits()
    {
        CultureInfo originalCulture = CultureInfo.CurrentCulture;
        CultureInfo originalUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            CultureInfo.CurrentUICulture = new CultureInfo("de-DE");
            FakeProcessRunner runner = new();
            runner.Enqueue(Exited(0, standardError: LoadSucceededText));
            runner.Enqueue(Exited(0, ReadFixture("lms_ps.loaded.json")));

            await new LmStudioController(runner, DefaultOptions()).LoadModelAsync(TestContext.Current.CancellationToken);

            Assert.Equal("8192", runner.Calls[0].Arguments[5]);
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
            CultureInfo.CurrentUICulture = originalUiCulture;
        }
    }

    // Proves every option reaches the runner: a custom command, Gpu, context length, and both timeouts, each different
    // from its default. Without this, a controller that hard-coded the defaults would pass every other test.
    [Fact]
    public async Task LoadModelAsync_CustomOptions_PassesThemThrough()
    {
        LmStudioOptions options = new()
        {
            ModelKey = ModelKey,
            Gpu = "0.5",
            ContextLength = 4096,
            LmsCommand = "custom-lms",
            LoadTimeout = TimeSpan.FromSeconds(45),
            CommandTimeout = TimeSpan.FromSeconds(5),
        };
        FakeProcessRunner runner = new();
        runner.Enqueue(Exited(0, standardError: LoadSucceededText));
        runner.Enqueue(Exited(0, ReadFixture("lms_ps.loaded.json")));

        await new LmStudioController(runner, options).LoadModelAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, runner.Calls.Count);

        FakeProcessRunner.RecordedCall load = runner.Calls[0];
        string[] expectedLoadArguments = ["load", ModelKey, "--gpu", "0.5", "--context-length", "4096"];
        Assert.Equal("custom-lms", load.FileName);
        Assert.Equal(expectedLoadArguments, load.Arguments);
        Assert.Equal(TimeSpan.FromSeconds(45), load.Timeout);

        FakeProcessRunner.RecordedCall list = runner.Calls[1];
        Assert.Equal("custom-lms", list.FileName);
        Assert.Equal(PsArguments, list.Arguments);
        Assert.Equal(TimeSpan.FromSeconds(5), list.Timeout);
    }

    // Proves that with nothing loaded the unload is skipped: exactly one call (the listing) and a count of 0. How
    // lms unload --all behaves with nothing loaded was not captured, so it is never run then.
    [Fact]
    public async Task UnloadAllAsync_NothingLoaded_ListsOnceAndReturnsZero()
    {
        FakeProcessRunner runner = new();
        runner.Enqueue(Exited(0, ReadFixture("lms_ps.empty.json")));

        int unloaded = await new LmStudioController(runner, DefaultOptions()).UnloadAllAsync(TestContext.Current.CancellationToken);

        Assert.Equal(0, unloaded);
        FakeProcessRunner.RecordedCall call = Assert.Single(runner.Calls);
        Assert.Equal(PsArguments, call.Arguments);
    }

    // Proves the unload order with one model loaded: list, then exactly "unload --all" with the default command timeout,
    // then list again to confirm nothing is left. It returns how many models were listed before.
    [Fact]
    public async Task UnloadAllAsync_OneLoaded_ListsUnloadsListsAndReturnsOne()
    {
        FakeProcessRunner runner = new();
        runner.Enqueue(Exited(0, ReadFixture("lms_ps.loaded.json")));
        runner.Enqueue(Exited(0));
        runner.Enqueue(Exited(0, ReadFixture("lms_ps.empty.json")));

        int unloaded = await new LmStudioController(runner, DefaultOptions()).UnloadAllAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1, unloaded);
        Assert.Equal(3, runner.Calls.Count);
        Assert.Equal(PsArguments, runner.Calls[0].Arguments);
        Assert.Equal(DefaultLmsCommand, runner.Calls[1].FileName);
        Assert.Equal(UnloadArguments, runner.Calls[1].Arguments);
        Assert.Equal(DefaultCommandTimeout, runner.Calls[1].Timeout);
        Assert.Equal(PsArguments, runner.Calls[2].Arguments);
    }

    // Proves an unload that exits with a non-zero code throws with its result, and no confirming listing follows.
    [Fact]
    public async Task UnloadAllAsync_UnloadNonZeroExit_Throws()
    {
        FakeProcessRunner runner = new();
        runner.Enqueue(Exited(0, ReadFixture("lms_ps.loaded.json")));
        ProcessResult unload = Exited(1);
        runner.Enqueue(unload);
        LmStudioController controller = new(runner, DefaultOptions());

        LmStudioCommandException ex = await Assert.ThrowsAsync<LmStudioCommandException>(
            () => controller.UnloadAllAsync(TestContext.Current.CancellationToken));

        Assert.Same(unload, ex.Result);
        Assert.Equal(UnloadArguments, ex.Arguments);
        Assert.StartsWith("Unloading all models failed.\n", ex.Message);
        Assert.Equal(2, runner.Calls.Count);
    }

    // Proves an unload that timed out throws, and no confirming listing follows.
    [Fact]
    public async Task UnloadAllAsync_UnloadTimedOut_Throws()
    {
        FakeProcessRunner runner = new();
        runner.Enqueue(Exited(0, ReadFixture("lms_ps.loaded.json")));
        runner.Enqueue(TimedOut());
        LmStudioController controller = new(runner, DefaultOptions());

        LmStudioCommandException ex = await Assert.ThrowsAsync<LmStudioCommandException>(
            () => controller.UnloadAllAsync(TestContext.Current.CancellationToken));

        Assert.True(ex.Result.TimedOut);
        Assert.Contains("The command timed out.", ex.Message);
        Assert.Equal(2, runner.Calls.Count);
    }

    // Proves exit code 0 from the unload is not taken on trust: if the model is still listed afterwards, it throws with
    // the unload's result, and the reason names what is still listed.
    [Fact]
    public async Task UnloadAllAsync_ModelStillListed_Throws()
    {
        FakeProcessRunner runner = new();
        runner.Enqueue(Exited(0, ReadFixture("lms_ps.loaded.json")));
        ProcessResult unload = Exited(0);
        runner.Enqueue(unload);
        runner.Enqueue(Exited(0, ReadFixture("lms_ps.loaded.json")));
        LmStudioController controller = new(runner, DefaultOptions());

        LmStudioCommandException ex = await Assert.ThrowsAsync<LmStudioCommandException>(
            () => controller.UnloadAllAsync(TestContext.Current.CancellationToken));

        Assert.Same(unload, ex.Result);
        Assert.Equal(UnloadArguments, ex.Arguments);
        Assert.StartsWith("The unload command exited with code 0, but models are still listed: \"qwen/qwen3.5-9b\".\n", ex.Message);
        Assert.Equal(3, runner.Calls.Count);
    }
}
