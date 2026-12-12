# PromptToPixels.Integrations.Tests

Unit tests for [PromptToPixels.Integrations](../../src/PromptToPixels.Integrations/README.md). Every
test is deterministic except two live tests, which read the real machine and assert by contract,
never exact values: `WindowsGpuCounterSourceTests` reads the "GPU Adapter Memory" counters, and
`WindowsSystemMemoryReaderTests` calls `GlobalMemoryStatusEx`. Both only read; they run only on
Windows. All tests run in process except two in `SystemProcessRunnerTests`, which start the real
`dotnet` executable. No test starts `lms`. None needs ComfyUI, LM Studio, or a network: the ComfyUI
client is tested through a fake `HttpMessageHandler`, the LM Studio controller through a fake
process runner, and the GPU memory reader through a fake counter source. The two `dotnet` tests
set `DOTNET_CLI_TELEMETRY_OPTOUT` to `1` in the test process before the call and restore the
previous value in a `finally` block. The child inherits it, so the .NET CLI sends no telemetry
and the tests stay off the network. The only files tests read are the fixtures in `Fixtures/`
and the committed workflow graph, which the build copies next to the test binary.

## How to run

From the repository root:

```shell
dotnet test --filter-not-trait "Category=Benchmark" --max-parallel-test-modules 1
```

xUnit v3 on Microsoft Testing Platform does not accept the VSTest `--filter` syntax, so the trait
filter uses `--filter-not-trait`. The `Benchmark` category is for tests that load and unload models
on the real GPU. They run only when the user asks. No test in this project has that trait yet, so
today the filter excludes nothing.

Six tests depend on the operating system, and xUnit reports each one that cannot apply as skipped,
with its reason. `GpuCounterSourcesTests` and `SystemMemoryReadersTests` each have one test that
runs only on Windows and one that runs only off Windows, because each factory returns a Windows
reader on Windows and throws everywhere else. The two live tests run only on Windows, because the
counters and `GlobalMemoryStatusEx` exist only there. So a Windows run reports 2 skipped tests, the
two off-Windows ones, and a run on any other operating system skips the four Windows-only tests.
The live GPU test also skips itself on a Windows machine without the "GPU Adapter Memory" category.

## What is covered

| Test class | Covers | Notable cases |
|---|---|---|
| [SystemStatsParserTests](ComfyUi/SystemStatsParserTests.cs) | `SystemStatsParser` and the `GpuDevice` GB helpers | Both fixtures parse to exact byte values. The full fixture with every unread field removed parses to the same result, so unread fields are ignored. GB helpers divide by 1024^3 (the fixture's total VRAM is 15.921875 GB). Missing, null, and empty `devices` all fail. A root that is not an object, a `devices` value that is not an array, and a device entry that is not an object each fail with their own message, and the entry's index is named. A missing or wrongly typed field is named in the error, including a missing `name`, `vram_total`, or `vram_free`, a fractional `vram_total`, and a `vram_total` of `long.MaxValue` + 1. `long.MaxValue` itself parses. A negative `vram_total` or `vram_free` fails with its own message naming the field, and 0 for both parses. A null argument is an `ArgumentNullException`. Invalid JSON becomes a `FormatException` with the `JsonException` inside. |
| [PromptResponseParserTests](ComfyUi/PromptResponseParserTests.cs) | `PromptResponseParser` | The accepted fixture returns its prompt id. Both HTTP 400 fixtures read their type and exact message, and the failed-validation one gives exactly one node error line. A missing, null, numeric, or empty `prompt_id` fails. A missing or wrongly typed `error`, `error.type`, or `node_errors`, and each level inside `node_errors` (including `details: null`), fails with the path named. No `node_errors` means no node errors. Missing or empty `details` gives no suffix, and lines keep the response order. A root that is not an object, invalid JSON, and a null argument each fail. |
| [HistoryParserTests](ComfyUi/HistoryParserTests.cs) | `HistoryParser` and `HistoryEntry.Succeeded` | The pending fixture is null. The completed fixture reads as succeeded with its one image, and asked about another id it is null. A hand-written entry with `completed` false and `status_str` `error` is not succeeded. An output node without `images` is skipped while the node beside it is read. Ten malformed shapes fail with the path named, including `images: null`. Invalid JSON, a null body, and an empty prompt id each fail. |
| [ComfyUiClientTests](ComfyUi/ComfyUiClientTests.cs) | `ComfyUiClient` and its two exceptions | The method, URI, and body of every request are checked, with bodies compared as JSON. 2^64 - 1 in a workflow is sent digit for digit. HTTP 400 becomes `ComfyUiPromptRejectedException` with the parsed fixture, every 500 becomes an `HttpRequestException` with the status code, and `/free` accepts 204. A workflow that is not an object, not JSON, or null, an empty prompt id, and a null `HttpClient` each fail before any request. The history id is escaped (`a b/c` becomes `a%20b%2Fc`). Polling returns after pending, pending, completed (three requests). An unsuccessful entry throws after one request. No entry within 30 ms throws `TimeoutException` with the exact message. A cancelled token sends nothing, and zero durations are rejected. |
| [WorkflowPolicyTests](ComfyUi/WorkflowPolicyTests.cs) | The committed `text-to-image.json`, read from the build output | The seed node, both prompt encoders, and the image saver exist with their class types. The seed is a non-negative whole number that fits in 64 bits. The positive prompt has the `safe` tag and none of `sensitive`, `nsfw`, and `explicit`. The negative prompt has all three and not `safe`. Tags are the comma-separated parts of the prompt text, trimmed, compared exactly. |
| [TextToImageWorkflowTests](ComfyUi/TextToImageWorkflowTests.cs) | `TextToImageWorkflow` | `GetPath` from the test output folder finds the copied graph. Node `92` is a `SeedNode` whose `seed` input is a JSON number. A null base directory is an `ArgumentNullException` and an empty one an `ArgumentException`, both naming `baseDirectory`. |
| [WorkflowSeedTests](ComfyUi/WorkflowSeedTests.cs) | `WorkflowSeed.Set` | On the committed graph the seed is written and every other node is equal by `JsonNode.DeepEquals`, with the node ids compared as a set. 0, 1, and `long.MaxValue` are written digit for digit (raw text compared). -1 and `long.MinValue` are refused. Null and empty arguments name their parameter. Invalid JSON keeps the `JsonException` inside. A non-object root, a missing node, four kinds of missing `inputs` object, a missing input, and four kinds of non-number input (link array, string, true, null) each give their own message, so an absent input and a null one differ. A fractional number is replaced. A node id with a colon and another input name work, and a second node is untouched. |
| [InterfaceSurfaceTests](InterfaceSurfaceTests.cs) | `IComfyUiClient`, `ILmStudioController`, `IGpuMemoryReader` | For each pair, the class implements the interface, and the public instance methods the class declares and the interface's methods are the same set, compared by return type, name, and parameter types. |
| [GpuCounterInstanceNameTests](Gpu/GpuCounterInstanceNameTests.cs) | `GpuCounterInstanceName` (`Parse`, `TryParse`, `SumByLuid`) and `GpuLuid.ToString` | Real captured names. Uppercase hex. A synthetic non-zero high group with the top bit set (`0x8000abcd`) is read into `High` and formats back. Near-miss names such as a GPU Engine counter name, a trailing newline, a leading space, an Arabic-Indic digit, 7 hex digits, and a negative index. A phys index past `int.MaxValue` is a `FormatException`, not an `OverflowException`, and `int.MaxValue` itself parses. Sums add the `phys` instances of one LUID and keep adapters apart. A bad name makes the sum throw. |
| [GpuAdapterSelectorTests](Gpu/GpuAdapterSelectorTests.cs) | `GpuAdapterSelector` | The captured snapshot gives the GPU with its own shared bytes, ignoring the other adapter's 8192. `phys_0` in upper-case hex and `phys_1` in lower-case hex add up for both counters. An adapter at exactly the floor does not qualify and one byte above does. A 100 MiB second adapter beside the GPU is not counted. No adapter above the floor, an empty dedicated list (`none`), and two above the floor each throw, with the whole message compared. The two-adapter input is in descending order with a synthetic high group of 1, so the message shows adapters are ordered by `High` and then `Low`. A missing shared value throws instead of reading as zero. A negative dedicated or shared value names the counter and the instance. A malformed name in either list is a `FormatException`. A null snapshot, a null list (named `snapshot.DedicatedUsage` or `snapshot.SharedUsage`), and a negative floor fail. A floor of 0 chooses a 1-byte adapter and returns its shared value of 0. |
| [GpuMemoryReaderTests](Gpu/GpuMemoryReaderTests.cs) | `GpuMemoryReader` | `DefaultMinimumDedicatedBytes` is 256 * 1024 * 1024. One `Read` returns the selection and reads the source once. With no floor given, an adapter at exactly 268435456 bytes throws. A floor of 1000 chooses an adapter at 1001 bytes. Two reads ask the source twice and return both readings, so nothing is cached. A null source and a negative floor fail at construction. |
| [GpuCounterSourcesTests](Gpu/GpuCounterSourcesTests.cs) | `GpuCounterSources.CreateForCurrentPlatform` | On Windows it returns a `WindowsGpuCounterSource`. Off Windows it throws `PlatformNotSupportedException` with the exact message. Each test is skipped on the other kind of operating system. |
| [WindowsGpuCounterSourceTests](Gpu/WindowsGpuCounterSourceTests.cs) | `WindowsGpuCounterSource`, live, Windows only | Reads the real counters and checks the contract the selector relies on: at least one dedicated entry, every instance name in both lists parses, no value is negative, and both lists hold the same instance names. Skipped off Windows, and skips itself when the counter category does not exist. |
| [LmsPsParserTests](LmStudio/LmsPsParserTests.cs) | `LmsPsParser` | The empty fixture is an empty list. The loaded fixture reads as one model with its exact identifier, key, status, context length, and size, while its twenty unread fields are ignored. Two hand-written entries in reverse alphabetical order keep their order. Twelve malformed shapes each fail with the exact message and path, including a root object, a non-object element at `[1]`, a fractional or negative `contextLength`, and a quoted `sizeBytes`. `not json` and an empty string become a `FormatException` with the `JsonException` inside. A null argument is an `ArgumentNullException`. |
| [LmStudioControllerTests](LmStudio/LmStudioControllerTests.cs) | `LmStudioController` and `LmStudioOptions` | Each option rule fails with `ParamName` `options.<Property>`: six bad keys (including `--yes` and a trailing newline, which shows the `\z` anchor), seven bad GPU values (including `MAX`, `1.5`, and `0,5`), a context length of 0 or -1, zero timeouts, and an empty command. Valid keys and GPU values build a controller that runs nothing. Executables, argument lists, and timeouts are checked exactly, against the literal defaults, and one test sets all five settings to custom values. A load never sends `-y` or `--yes`, lists only after it exits, and returns the load's duration. A failed or timed-out load runs no listing. Exit code 0 is not ready when nothing is listed, another model is listed, the key is listed in upper case, or only the `modelKey` field matches. A listing that exits 0 with cut-off JSON throws `FormatException`. Unload runs only when something is listed and checks the listing afterwards. de-DE still sends `8192`. |
| [LmStudioCommandExceptionTests](LmStudio/LmStudioCommandExceptionTests.cs) | `LmStudioCommandException` | The whole five-line message is compared. Trailing newlines are trimmed and empty output shows as `(empty)`. Color, cursor, and erase-line sequences are removed. Output longer than 300 characters is cut to 300, after escape sequences are removed, not before. A timed-out result says "The command timed out." and has no exit code line. A result with no exit code that did not time out shows `Exit code: none`. |
| [SystemProcessRunnerTests](Processes/SystemProcessRunnerTests.cs) | `SystemProcessRunner` | `dotnet --version` exits 0 with a version on standard output. An unknown `dotnet` command exits non-zero without an exception. A missing executable throws `Win32Exception`. A zero timeout, a `TimeSpan.MaxValue` timeout (too long for the timer, rejected with `ArgumentOutOfRangeException`), a null file name, null arguments, and a cancelled token throw before anything starts: these tests name a missing executable, so an attempted start would have thrown `Win32Exception` instead. |
| [SystemMemoryReadingTests](SystemMemory/SystemMemoryReadingTests.cs) | `SystemMemoryReading` | The captured values give used 16188608512. Available equal to total gives used 0, and available 0 gives used equal to total. A total of 0 or -1 names `totalBytes`. Available of -1 or one byte above total names `availableBytes`. Equal numbers make equal readings with equal hash codes. Reflection shows no property has a set or `init` accessor, so a `with` expression cannot skip the checks. |
| [SystemMemoryReadersTests](SystemMemory/SystemMemoryReadersTests.cs) | `SystemMemoryReaders.CreateForCurrentPlatform` | On Windows it returns a `WindowsSystemMemoryReader`. Off Windows it throws `PlatformNotSupportedException` with the exact message. Each test is skipped on the other kind of operating system. |
| [WindowsSystemMemoryReaderTests](SystemMemory/WindowsSystemMemoryReaderTests.cs) | `WindowsSystemMemoryReader`, live, Windows only | Calls the real `GlobalMemoryStatusEx` and checks bounds a correct read always meets: total at least 1 GiB, available from 0 to total, and used equal to total minus available. A wrong structure layout would read other fields' values into these. Skipped off Windows. |
| [ByteUnitsTests](Units/ByteUnitsTests.cs) | `ByteUnits` | `BytesPerGb` is 1024^3. The default harness limits convert to exact byte counts. 0.1 GB rounds to the nearest byte. Half-byte ties round away from zero. Negative, NaN, infinite, and 2^63-byte inputs throw. `FormatGb` always shows three decimals, also under de-DE. |
| [FixturePrivacyTests](FixturePrivacyTests.cs) | Every file in `Fixtures/` | No fixture contains a user profile path other than `C:\Users\example\`, on any drive, in JSON-escaped, plain, or forward-slash form, in any letter case. The detector is checked against known paths that use the placeholder name `someone`, so a broken pattern can't pass by finding nothing. A failure names the file, never the username. |

## Conventions

- **Names**: PascalCase segments joined by underscores. Most names are
  `Member_Condition_Expected`, for example `Parse_NoDevices_ThrowsClearError`. The variations in use:
  - A segment is left out when it adds nothing. `Parse_MultiDigitPhys` has no expected result, and
    `ToGb_UsesBinaryUnits` has no condition.
  - The first segment can be a type and then a member: `Luid_ToString_IsLowercaseWindowsFormat`
    and `GpuDevice_GbHelpers_DivideBy1024Cubed`.
  - `FixtureFiles_HaveNoUserFolderOtherThanExample` in `FixturePrivacyTests` names a scenario, not
    a member.
  - A test that checks both `TryParse` and `Parse` names both results:
    `MalformedName_TryParseFalse_ParseThrowsFormatException`.
- **Layout**: test folders and namespaces mirror the source project. `ComfyUi/` here tests
  `ComfyUi/` there, in the namespace `PromptToPixels.Integrations.Tests.ComfyUi`.
  `FixturePrivacyTests` sits at the project root because it checks the fixtures, not a source type.
  `InterfaceSurfaceTests` sits there too, because it covers types in three folders.
  `FakeHttpMessageHandler` sits in `ComfyUi/` beside the client tests that use it,
  `FakeProcessRunner` sits in `LmStudio/` beside the controller tests, and `FakeGpuCounterSource`
  sits in `Gpu/` beside the reader tests.
- **Fake HTTP**: `FakeHttpMessageHandler` answers from a queue of canned responses, in order, and
  records each request's method, URI, and body text. A request with nothing left in the queue
  throws, so an extra request fails the test. Client tests use the base address
  `http://comfy.test/`.
- **Fake process runner**: `FakeProcessRunner` returns queued `ProcessResult` values in order and
  records each call's executable, a copy of its arguments, and its timeout. A call with nothing
  left in the queue throws, so an extra command fails the test.
- **Fake GPU counter source**: `FakeGpuCounterSource` returns queued `GpuCounterSnapshot` values in
  order and counts the calls. A call with nothing left in the queue throws, so an extra read fails
  the test.
- **Operating-system skips**: a test that runs on only one kind of operating system uses xUnit v3's
  `[Fact(Skip = "<reason>", SkipUnless = nameof(IsWindows))]`, or `SkipWhen` for the opposite. Each
  such class has its own public static `IsWindows` property. A test that names a Windows-only type
  also carries `[SupportedOSPlatform("windows")]`, so CA1416, an error in this repository, is met
  without any suppression. The live GPU test also calls `Assert.SkipUnless` when the counter
  category is missing.
- **Live tests**: the two live tests assert by contract, such as "no value is negative" or "total is
  at least 1 GiB", never exact values, because the numbers change on every run.
- **Timing**: the timeout test asserts the exception and at least one request, never a number of
  polls, because how many fit in 30 ms depends on the machine. The pending, pending, completed test
  shows that polling repeats. `SystemProcessRunnerTests` give `dotnet` a 2-minute timeout and assert
  outcomes, never durations. The live tests assert no timing either.
- **Comments**: every test class has a summary and an "Interview angle" remark that says what the
  class shows a reviewer. Every test has a comment that starts with "Proves" and says what it
  proves and why. See rule 4 in [CLAUDE.md](../../CLAUDE.md).
- **Boundary tests**: numeric limits are tested on both sides. `long.MaxValue` bytes parses and
  `long.MaxValue` + 1 fails. 0 bytes parses and -1 fails. A phys index of `int.MaxValue` parses
  and one past it fails. An adapter at exactly the GPU floor does not qualify and one byte above
  does. Available memory of 0 and equal to total is allowed, while -1 and one byte above total fail.
- **Exact assertions**: most tests compare whole strings or exact numbers instead of checking that
  the output looks right. `ArgumentException` may append the parameter name to its message, so
  `WorkflowSeedTests` compares messages with `Assert.StartsWith` and the parameter name separately.
- **Culture-sensitive tests**: `ByteUnitsTests.FormatGb_UnderGermanCulture_StillUsesDot` sets
  `CurrentCulture` and `CurrentUICulture` to de-DE, where "," is the decimal separator. It restores
  both in a `finally` block so de-DE doesn't leak into other tests.
  `LmStudioControllerTests.LoadModelAsync_UnderGermanCulture_StillSendsPlainDigits` does the same
  and checks that the context length is still sent as `8192`.

## Fixtures

- [Fixtures/system_stats.sample.json](Fixtures/system_stats.sample.json), used by
  `SystemStatsParserTests`. It is trimmed from a real `GET /system_stats` response captured on
  2026-11-08 from ComfyUI 0.44.2 on the developer's machine.
  - Removed: `argv` (the launch command line, which contained local paths and a username),
    `deploy_environment`, `comfy_package_versions`, `required_frontend_version`,
    `installed_templates_version`, and `required_templates_version`.
  - Shortened: `python_version` to `3.13.12` (build details dropped).
  - Kept as captured: `os`, `ram_total`, `ram_free`, `comfyui_version`, `pytorch_version`,
    `embedded_python`, and the whole `devices` list with its real byte values.
  - Reformatted onto one line.
- [Fixtures/system_stats.full.json](Fixtures/system_stats.full.json), used by
  `SystemStatsParserTests`. It is the complete `GET /system_stats` response captured on 2026-11-13
  from ComfyUI 0.44.2 on the developer's machine, sanitized by substitution only:
  - The user profile folder is replaced with `C:\Users\example\` everywhere. It appeared in three
    `argv` paths.
  - The digits in the `inst-<digits>.yaml` file name are replaced with zeros, keeping the count.
  - Nothing else changed. Every field, the `argv` shape, and ComfyUI's own formatting (one line,
    with a space after each `:` and `,`, and no final newline) are as captured.
  - The raw response was never written to disk. It was fetched and sanitized in memory, and only
    the sanitized text was saved.
- Five `POST /prompt` and `GET /history/{prompt_id}` responses, used by
  `PromptResponseParserTests`, `HistoryParserTests`, and `ComfyUiClientTests`. They were captured
  on 2026-11-16 (UTC) from ComfyUI 0.44.2 on the developer's machine, by a PowerShell script that
  sanitized each response in memory before writing it. No substitution was needed, because no
  response contained a user profile path. Each file is byte for byte what ComfyUI sent: one line,
  no final newline. Only the file names were chosen by hand.
  - [Fixtures/prompt.accepted.json](Fixtures/prompt.accepted.json): the HTTP 200 answer that
    accepted a workflow.
  - [Fixtures/prompt.missing_node_type.json](Fixtures/prompt.missing_node_type.json): from a graph
    naming a node type that does not exist. Rejected with HTTP 400 before anything was queued.
  - [Fixtures/prompt.failed_validation.json](Fixtures/prompt.failed_validation.json): from the real
    graph with an invalid sampler name. Rejected with HTTP 400 before anything was queued.
  - [Fixtures/history.pending.json](Fixtures/history.pending.json): the answer while the job was
    still queued or running: an empty object.
  - [Fixtures/history.completed.json](Fixtures/history.completed.json): the answer after the job
    finished.
- Two `lms ps --json` outputs, used by `LmsPsParserTests` and `LmStudioControllerTests`. They were
  captured on 2026-11-16 (UTC) against the LM Studio CLI at commit `43d4b26`. Each file holds the
  text `lms ps --json` printed, ending in one newline. Git manages that newline like any other text
  file's line ending, so it is LF in the repository and can be CRLF in a Windows working copy.
  No substitution was needed, because neither held a user profile path. Only the file names were
  chosen by hand.
  - [Fixtures/lms_ps.empty.json](Fixtures/lms_ps.empty.json): the output with nothing loaded, `[]`.
  - [Fixtures/lms_ps.loaded.json](Fixtures/lms_ps.loaded.json): the output with one model listed.
- `POST /free` answered HTTP 200 with an empty body. That answer is not a file; the `FreeAsync`
  test queues an empty 200 body to match it.
- The workflow graph is not a fixture. It lives in the source project as
  [text-to-image.json](../../src/PromptToPixels.Integrations/ComfyUi/Workflows/text-to-image.json),
  described in that project's README, and reaches the test output through the project reference.
  `FixturePrivacyTests` scans only `Fixtures/`, so it does not scan the graph.
- Hand-written JSON: the unsuccessful history entries, the malformed responses, the two-node
  rejection, the malformed and two-entry `lms ps` outputs, the listings with another identifier, and
  the small graphs in `WorkflowSeedTests` are written inside the tests. None of them contains prompt
  text.
- Inline `lms` texts: the controller and exception tests reuse texts and numbers from the `lms`
  capture, inside results built in the tests: "Model loaded successfully in 4.43s." on standard
  error with a 4.72 s load, "Error: Model does not exist." from a listing during a load, and
  "Cannot find a model matching the provided model key" from a load with an unknown key.
- The project file copies `Fixtures\**` next to the test binary, and the tests read the fixtures
  from `AppContext.BaseDirectory`. `FixturePrivacyTests` scans every one of them for user profile
  paths.
- Inline captured data: `GpuCounterInstanceNameTests` uses two real instance names and their
  "Dedicated Usage" values from the developer's machine. The LUIDs in them are test data only. A
  LUID changes across reboots, so the source project never hard-codes one.
- Inline probe data: `GpuAdapterSelectorTests` and `GpuMemoryReaderTests` use the two instance
  names `luid_0x00000000_0x00017D23_phys_0` and `luid_0x00000000_0x0001A0A5_phys_0`, with the
  upper-case hex the .NET API returned, and their "Dedicated Usage" (2961227776 and 0) and "Shared
  Usage" (392667136 and 8192) values. `SystemMemoryReadingTests` uses total and available physical
  memory of 33993306112 and 17804697600 bytes. All of these come from a read-only PowerShell probe
  on the developer's machine on 2026-11-16 (UTC). The LUIDs are test data only. The high group of 1
  in one selector test is synthetic, and so are the other byte values the tests build.

## Toolchain

- `xunit.v3` 4.0.3 is the only package reference. It runs on Microsoft Testing Platform.
- `<OutputType>Exe</OutputType>`: xUnit v3 on Microsoft Testing Platform builds the test project as
  its own executable.
- [global.json](../../global.json) sets `"test": { "runner": "Microsoft.Testing.Platform" }`. That
  setting is what makes `dotnet test` use Microsoft Testing Platform instead of VSTest.
- No VSTest packages (`Microsoft.NET.Test.Sdk`, `xunit.runner.visualstudio`).
  [CLAUDE.md](../../CLAUDE.md) explains why.
- One project reference, to `PromptToPixels.Integrations`. Through it, the build also copies
  `ComfyUi/Workflows/text-to-image.json` next to the test binary, and the package
  `System.Diagnostics.PerformanceCounter` arrives, which `WindowsGpuCounterSourceTests` uses to
  check whether the counter category exists.
- The project file copies `Fixtures\**` to the output folder with `PreserveNewest`.
- Targets `net10.0` with nullable reference types and implicit usings on.

## Not covered yet

These gaps exist today. Nothing in this list is tested.

- Nothing runs against a live ComfyUI, and there are no `Benchmark` tests. The real GPU counters
  and `GlobalMemoryStatusEx` are read only by the two live tests, which check a contract, not
  exact values.
- Four branches of the Windows classes have no automated test: the "GPU Adapter Memory" category
  not existing, a "Dedicated Usage" or "Shared Usage" counter missing, `GlobalMemoryStatusEx`
  failing, and a byte count too large for `long`.
- The two off-Windows tests never run on Windows, so a Windows run does not check the
  `PlatformNotSupportedException` messages.
- No capture of a job that failed during execution exists. The unsuccessful-entry tests use
  hand-written JSON, so that shape is an assumption.
- Cancellation is tested only with a token cancelled before the first poll, not during a delay
  between polls.
- Nothing runs `lms` or a live LM Studio. No capture with more than one model loaded exists, so
  the two-entry tests use hand-written JSON.
- `SystemProcessRunner`'s timeout-and-kill path has no automated test, and neither has cancelling
  while a process runs. No test shows that standard input is closed, that arguments with spaces or
  quotes reach the process unchanged through `ArgumentList`, or that non-ASCII output is decoded as
  UTF-8: the two `dotnet` commands read no input, take one plain argument, and print ASCII.
