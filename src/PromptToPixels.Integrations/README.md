# PromptToPixels.Integrations

A class library for code that talks to or parses an external system. Today it holds a ComfyUI HTTP
client with parsers for the responses it reads, the committed ComfyUI workflow graph, an LM Studio
controller that drives the `lms` command-line tool through a process runner, a parser for Windows
"GPU Adapter Memory" counter instance names, Windows-only readers for GPU memory and system memory,
and the byte and binary GB conversions those readings use.
[PromptToPixels.Harness](../PromptToPixels.Harness/README.md) references it. Its tests are in
[PromptToPixels.Integrations.Tests](../../tests/PromptToPixels.Integrations.Tests/README.md).

## Status

- A ComfyUI client submits a workflow, polls its history until it finishes, frees GPU memory, and
  reads system stats. Nothing calls it yet.
- Parses the JSON bodies of ComfyUI's `POST /prompt`, `GET /history/{prompt_id}`, and
  `GET /system_stats`. A response it can't use throws `FormatException` naming the JSON path.
- An LM Studio controller loads one model with `lms load`, lists loaded models with
  `lms ps --json`, and unloads them with `lms unload --all`. Nothing calls it yet.
- A process runner starts a command with no shell, collects its output and exit code, and kills
  its process tree at a timeout.
- Holds one API-format workflow graph and copies it to the build output. `TextToImageWorkflow`
  builds its path under an output folder and names its seed node and input.
- Sets a new seed (any number input of any node) in a workflow graph, and refuses a graph where
  that input is missing, null, or not a number. Nothing calls it yet.
- `IComfyUiClient`, `ILmStudioController`, and `IGpuMemoryReader` mirror the public methods of the
  three classes, as test seams for code that calls them.
- Parses Windows "GPU Adapter Memory" counter instance names strictly, and sums counter readings
  per adapter.
- Reads the dedicated and shared GPU memory in use on the one adapter really in use, from the
  "GPU Adapter Memory" counters. Nothing calls it yet.
- Reads total and available physical memory with the Win32 function `GlobalMemoryStatusEx`.
  Nothing calls it yet.
- Both readers are implemented for Windows only. On any other operating system their factory
  methods throw `PlatformNotSupportedException`.
- Converts between bytes and binary GB, and formats GB the same way on any machine.
- Its I/O is the ComfyUI client's HTTP calls, through an `HttpClient` the caller supplies, the
  processes the process runner starts, and on Windows the GPU counter read and the
  `GlobalMemoryStatusEx` call. It reads no files.

## What is in here

| Folder | Responsibility | Key types |
|---|---|---|
| `ComfyUi/` | Call ComfyUI's HTTP API, parse its responses, and set a workflow's seed | [ComfyUiClient](ComfyUi/ComfyUiClient.cs), [IComfyUiClient](ComfyUi/IComfyUiClient.cs), [PromptResponseParser](ComfyUi/PromptResponseParser.cs), [HistoryParser](ComfyUi/HistoryParser.cs), [SystemStatsParser](ComfyUi/SystemStatsParser.cs), [HistoryEntry](ComfyUi/HistoryEntry.cs), [WorkflowSeed](ComfyUi/WorkflowSeed.cs), [TextToImageWorkflow](ComfyUi/TextToImageWorkflow.cs) |
| `ComfyUi/Workflows/` | API-format workflow graphs, copied to the build output | [text-to-image.json](ComfyUi/Workflows/text-to-image.json) |
| `Gpu/` | Parse GPU Adapter Memory counter instance names, read the counters on Windows, and choose the adapter in use | [GpuMemoryReader](Gpu/GpuMemoryReader.cs), [IGpuMemoryReader](Gpu/IGpuMemoryReader.cs), [GpuAdapterSelector](Gpu/GpuAdapterSelector.cs), [IGpuCounterSource](Gpu/IGpuCounterSource.cs), [WindowsGpuCounterSource](Gpu/WindowsGpuCounterSource.cs), [GpuCounterSources](Gpu/GpuCounterSources.cs), [GpuCounterInstanceName](Gpu/GpuCounterInstanceName.cs), [GpuLuid](Gpu/GpuLuid.cs), [GpuCounterDataException](Gpu/GpuCounterDataException.cs) |
| `LmStudio/` | Load, list, and unload models through the `lms` CLI, and parse `lms ps --json` | [LmStudioController](LmStudio/LmStudioController.cs), [ILmStudioController](LmStudio/ILmStudioController.cs), [LmStudioOptions](LmStudio/LmStudioOptions.cs), [LmsPsParser](LmStudio/LmsPsParser.cs), [LmStudioCommandException](LmStudio/LmStudioCommandException.cs) |
| `Processes/` | Run an external process with a timeout, behind an interface | [IProcessRunner](Processes/IProcessRunner.cs), [SystemProcessRunner](Processes/SystemProcessRunner.cs), [ProcessResult](Processes/ProcessResult.cs) |
| `SystemMemory/` | Read total and available physical memory on Windows, behind an interface | [SystemMemoryReading](SystemMemory/SystemMemoryReading.cs), [ISystemMemoryReader](SystemMemory/ISystemMemoryReader.cs), [WindowsSystemMemoryReader](SystemMemory/WindowsSystemMemoryReader.cs), [SystemMemoryReaders](SystemMemory/SystemMemoryReaders.cs) |
| `Units/` | Byte and binary GB conversion and formatting | [ByteUnits](Units/ByteUnits.cs) |

## How it works

**Memory is bytes.** Every memory value is a whole number of bytes in a `long`. GB shows up only
at the edges: `ByteUnits.FromGb` converts a GB value once, rounding to the nearest byte, and
`ByteUnits.FormatGb` shows bytes as GB with three decimals in the invariant culture. "GB" means
binary GB (1024^3 bytes), as Windows Task Manager shows it, because the harness limits came from
there.

**ComfyUI client.** `ComfyUiClient` sends relative URIs through an `HttpClient` whose
`BaseAddress` the caller sets. `SubmitPromptAsync` checks that the workflow is a JSON object, sends
it as `{"prompt": <workflow>}`, and returns the prompt id. HTTP 400 means ComfyUI refused the graph
before queueing it, and becomes `ComfyUiPromptRejectedException` with one line per node error.
`WaitForCompletionAsync` polls `GetHistoryAsync`, first at once and then every interval, until an
entry appears. A successful entry is returned, an unsuccessful one throws
`ComfyUiExecutionFailedException`, and no entry by the timeout throws `TimeoutException`.
`FreeAsync` asks ComfyUI to unload models and free memory. Any other unexpected status becomes an
`HttpRequestException` that carries the status code.

**ComfyUI parsers.** The parsers take a response body as a string and do no HTTP.
`PromptResponseParser` reads the prompt id from an accepted response and the error and node errors
from a rejected one. `HistoryParser` returns null while the job is queued or running, because
ComfyUI answers with an empty object until then, and otherwise returns the status and the saved
images. `SystemStatsParser` returns the ComfyUI version, the PyTorch version with its ROCm or CUDA
suffix, and at least one device with total and free VRAM in bytes. A negative `vram_total` or
`vram_free` is rejected with the field named, and 0 is allowed. Fields the parsers don't use are
ignored. `GpuDevice` also shows its VRAM in GB, for display only.

**Workflow graph.** [text-to-image.json](ComfyUi/Workflows/text-to-image.json) is the API-format
graph read from the metadata of a PNG that ComfyUI saved, re-indented with two spaces. It has 20
nodes. It names model files but contains none. Its prompt text was confirmed in scope by the
project owner. `TextToImageWorkflow` names the file, the seed node `92` (class `SeedNode`), and
its `seed` input. The KSampler, node `90:76`, reads its seed through a link to node `92`.

**Seed.** `WorkflowSeed.Set` parses a graph, replaces one input of one node with a seed written as
plain digits, and returns the graph as JSON text. Every other part of the graph stays equal as
JSON. Node ids and input names match exactly, and ids may contain a colon. A missing node, a node
without an `inputs` object, a missing input, and an input that is not a number literal (a link
array, a string, a boolean, or null) each fail with their own message, naming `workflowJson`. Any
seed from 0 up is accepted, because the project stores seeds as a signed 64-bit value. Whether
ComfyUI answers an unchanged graph from a cache is not verified. Giving each submission its own
seed means no result depends on that answer.

**Test seams.** `IComfyUiClient`, `ILmStudioController`, and `IGpuMemoryReader` declare the same
public methods as `ComfyUiClient`, `LmStudioController`, and `GpuMemoryReader`, which implement
them. Each member has a one-sentence summary; the detailed docs stay on the classes. They let code
that calls the three classes be tested with fakes.

**GPU counters.** `GpuCounterInstanceName` parses names such as
`luid_0x00000000_0x00017eb1_phys_0` into an adapter LUID and a physical index. One adapter can
appear as several `phys_N` instances, so `SumByLuid` adds readings per LUID.

**GPU memory.** `GpuMemoryReader.Read` asks an `IGpuCounterSource` for one snapshot and passes it
to `GpuAdapterSelector`, caching nothing. `WindowsGpuCounterSource` makes one `ReadCategory()` call
on the "GPU Adapter Memory" category and returns every instance's "Dedicated Usage" and "Shared
Usage" raw values, unfiltered. It finds each counter by `CounterName`, ignoring case, and takes
names from `InstanceName`: in a probe on the developer's machine, run on .NET Framework, the
dictionary keys were lower case while those two properties kept their real case. The selector
rejects negative values, sums each counter per LUID, and picks the one adapter whose dedicated sum
is strictly greater than a floor (256 MiB by default). No qualifying adapter, several, or a
qualifying adapter with no shared value throws `GpuCounterDataException`. The message lists every
adapter seen, ordered by LUID. A missing shared value is never read as zero.

**System memory.** `WindowsSystemMemoryReader` calls `GlobalMemoryStatusEx` from `kernel32.dll`
through `LibraryImport`, with a hand-declared `MEMORYSTATUSEX` structure whose `dwLength` is set
before the call. A failed call throws `Win32Exception` with the last error. Total and available
physical memory are converted to `long` with `checked` and returned as a `SystemMemoryReading`,
which rejects a total of zero or less and available memory below zero or above total. "Used" means
total minus available physical memory. In one sample it read about 0.1 GB above Task Manager's "In
use" figure at the same moment, and the reason was not established.

**Platforms.** The project still targets plain `net10.0`. The Windows-only classes carry
`[SupportedOSPlatform("windows")]`, and `GpuCounterSources` and `SystemMemoryReaders` return them
behind an `OperatingSystem.IsWindows()` check. On any other operating system the factories throw
`PlatformNotSupportedException`; Linux readers are not built. CA1416, the platform compatibility
analyzer, is an error in [.editorconfig](../../.editorconfig), so an unguarded Windows-only call
fails the build.

**Process runner.** `SystemProcessRunner` starts an executable with each argument in
`ArgumentList`, no shell, and no window. It closes standard input right after the start and reads
standard output and standard error at the same time, as UTF-8. At its timeout it kills the whole
process tree and returns a result with `TimedOut` set and no exit code. Cancelling kills it the
same way and throws. It never judges the exit code; the caller does.

**LM Studio controller.** `LmStudioController` runs `lms` through an `IProcessRunner`. What it
relies on comes from one capture on 2026-11-16 (UTC) against the LM Studio CLI at commit
`43d4b26`: observations, not documented behavior. `LoadModelAsync` runs
`lms load <key> --gpu <gpu> --context-length <n>`, waits for it to exit, then runs
`lms ps --json` once and requires an entry whose identifier equals the key. "Ready" means both:
the load exited with code 0 and the model is then listed. It returns the load's duration.
`UnloadAllAsync` lists, runs `lms unload --all` only when something is listed, and lists again to
confirm nothing is left. A timeout, a non-zero exit code, or a failed check throws
`LmStudioCommandException`, whose message holds the reason, the arguments, the exit code or "timed
out", and up to 300 characters of each output with ANSI escape sequences removed. `LmsPsParser`
reads `identifier`, `modelKey`, `status`, `contextLength`, and `sizeBytes`, and ignores the rest.

**Dependency direction.** This project has no project references. The Harness references it, and
nothing here names a Harness type.

## Design decisions

| Decision | Reason | Tradeoff |
|---|---|---|
| No project references | The Harness, and later other projects, can use the parsers without pulling in each other. | Anything both this project and the Harness need, such as `ByteUnits`, has to live here. |
| `ByteUnits` lives here, not in the Harness | `GpuDevice` needs it for its GB helpers, and this project can't reference the Harness. The Harness uses the same class, so GB has one definition. | A units helper sits in a project named for external systems. Its doc comments still describe the harness that uses it. |
| Binary GB (1024^3) | The limits were read from Task Manager, which labels binary units "GB". Decimal GB would put every limit about 7% off. | Anyone used to decimal GB (10^9) has to know these numbers are binary. |
| Parsers take strings, not HTTP responses or counter objects | They can be tested against a saved fixture, with no ComfyUI, LM Studio, or GPU. | The client reads each body into a string before parsing it. The counter read lives in `WindowsGpuCounterSource`, which turns counter objects into plain name and value pairs first. |
| The caller owns the `HttpClient` | The caller picks the address and the lifetime (for example through `IHttpClientFactory`), and tests pass one built on a fake handler. | Every caller must set `BaseAddress` before the first call. |
| Interfaces for the client, the controller, and the GPU reader, as test seams | Code that calls them can be tested with fakes. The classes themselves are still tested at their own seams (fake HTTP handler, fake process runner, fake counter source). | Each interface must change with its class. `InterfaceSurfaceTests` fails until the class's public methods and the interface's methods match. |
| The seed setter refuses an input that is not a number literal | Replacing a link array with a number would silently rewire the graph, and an absent input means the graph is not the expected one. | A graph whose seed is a link must be edited by hand before it can be used. |
| Completion is detected by polling `GET /history/{prompt_id}` | It uses the same plain HTTP calls as everything else and is tested with the same fake handler. | ComfyUI's documentation shows the WebSocket for detecting completion and does not describe polling `/history`. Polling relies on what one capture showed: an empty object until the job finished, then a complete entry. |
| HTTP 400 from `/prompt` gets its own exception | ComfyUI validates the whole graph before queueing, and its 400 body names the node and the input. A typed exception keeps "the graph is wrong" apart from "the server failed". | A caller that treats every failure alike has to catch several exception types. |
| The workflow is re-serialized with `JsonNode` before sending | It is checked to be a JSON object before any request, and `JsonNode` keeps the raw text of each number, so a large seed is not rounded. | The body is rebuilt rather than sent byte for byte, so its whitespace differs from the input. |
| The workflow file is copied to the build output | Tests read the committed file from the build output, with no duplicate in the test project. | Every project that references this one, directly or not, gets a copy in its output: today the Harness, Harness.Tests, and Integrations.Tests. |
| Response parsing is strict on what it needs and ignores the rest | A broken response fails at the call that read it, with the field named. A run with no GPU device or no version info would be meaningless. Extra fields in newer ComfyUI versions don't break it. | A response missing any required field is rejected outright, even if the rest could be used. |
| Negative VRAM is rejected in the parser, not in `GpuDevice` | The parser already rejects everything else it can't use, naming the JSON path, so a negative byte count fails the same way. `GpuDevice` stays a plain record. | A `GpuDevice` built directly in code, not parsed, can still hold a negative value. |
| Strict instance-name pattern | `[0-9]` instead of `\d`, `\z` instead of `$`, and exactly 8 hex digits per group, so GPU Engine names and other lookalikes can't be miscounted as adapter memory. | If Windows ever changes the format, every name is rejected until the pattern is updated. |
| `SumByLuid` throws on a bad name | Silently dropping a counter would under-report VRAM and could make a failing run pass. | One unexpected instance name stops the whole sum. |
| No LUID is hard-coded | A LUID changes across reboots and driver resets. | `GpuAdapterSelector` has to pick the adapter at run time from live data, so a read can fail when that data does not point to one adapter. |
| Exactly one adapter above a floor of 256 MiB | On the developer's machine a second adapter is listed beside the GPU. It read 0 bytes of dedicated memory in every capture, and the floor keeps it from counting as in use if it ever reports a small non-zero value. Two qualifying adapters are never guessed between. | The read fails when no adapter or several adapters are above the floor, for example while the GPU itself has 256 MiB or less in use. |
| One `ReadCategory()` call per GPU read | It returns "Dedicated Usage" and "Shared Usage" from the same snapshot, so the two values describe the same moment. | Each read also fetches "Total Committed" for every instance, which nothing uses. |
| Windows-only classes carry `[SupportedOSPlatform("windows")]`, factories choose at run time, and CA1416 is an error | The project keeps one `net10.0` target that builds and tests on Linux, and the analyzer fails the build on any Windows-only call outside a platform check. | The package and its dependencies are referenced on every operating system, where a separate Windows project would have kept them out. |
| `LibraryImport` for `GlobalMemoryStatusEx` | It is Microsoft's guidance for platform invokes on .NET 7 and later: the marshalling code is generated at compile time. | The project must set `AllowUnsafeBlocks`, because the generated code needs it. No hand-written unsafe code exists. |
| `FromGb` rejects negative, non-finite, and too-large input | A bad limit is a configuration bug. Failing beats comparing against garbage or an undefined cast. | Callers must pass a sane value or handle `ArgumentOutOfRangeException`. |
| "Ready" means `lms load` exited with code 0 and the model is then listed | The capture showed the model listed about 4 seconds before the load finished, with status "idle" while it was still loading. So neither being listed nor `status` means loaded. | One extra `lms ps` call after every load. It relies on `lms load` waiting for the load, which the capture showed once. |
| No `lms ps` while a load runs | In the capture, one `lms ps --json` call during a load failed with exit code 1 and "Error: Model does not exist." | No progress can be reported during a load. |
| `-y` and `--yes` are never passed | `lms load --help` lists them as approving prompts and loading the first matching model, so a wrong key could load the wrong model. | A wrong model key fails only when the load timeout is reached: in the capture, a load with an unknown key showed an interactive picker and did not exit. |
| The exit code decides success, not standard error | In the capture, `lms` wrote its success messages to standard error. | A failure that still exits 0 is caught only by the listing after a load or unload, or by the parser. |
| Standard input is closed, every command has a timeout, and a timeout kills the process tree | A process that reads a key press gets end of input instead of waiting. That was not enough for `lms`: its picker did not exit with input closed, so the timeout ends it. The code calls `Kill(entireProcessTree: true)`, which asks .NET to stop the process and its descendants. | A load slower than `LoadTimeout` (60 s by default) is killed and reported as a failure. The kill path has no automated test. |
| 5-second limit on waiting for output after an exit or a kill | A pipe that never closes, such as one a child process keeps open, can't hang the call. After a kill, the wait for the process to exit shares the same 5 seconds. | A stream that stays open loses any output after 5 seconds. For `lms ps --json` this surfaces as a `FormatException`, not as wrong data. |
| Unload is skipped when nothing is listed | How `lms unload --all` behaves with nothing loaded was not captured, so the controller never runs it then. | A listing before every unload, plus one after it to confirm. |
| Options are checked in the controller's constructor | A bad option fails before any process starts. The key pattern forbids a leading "-", spaces, and quotes, so a key is never read as a flag, and patterns end in `\z`, so a trailing newline fails too. | `LmStudioOptions` can hold invalid values until a controller is built from it. A key with any other character is rejected. |
| The runner sits behind `IProcessRunner` | The controller is tested with a fake runner and captured `lms` output, so no test runs `lms`. | The real runner is tested only by starting `dotnet`. |
| Error messages strip ANSI sequences and cut each output to 300 characters | Escape sequences would garble a log line, and long output would bury the reason. | The message shows only the start of each output. The full text stays on the exception's `Result`. |

## Dependencies

- Project references: none.
- NuGet packages: `System.Diagnostics.PerformanceCounter` 10.0.15, used only by
  `WindowsGpuCounterSource` to read the "GPU Adapter Memory" counters. Its README on NuGet says the
  assembly is only supported on Windows. Restore also brings in its dependencies
  `System.Configuration.ConfigurationManager`, `System.Diagnostics.EventLog`, and
  `System.Security.Cryptography.ProtectedData` (all 10.0.15), which nothing here calls.
- Everything else ships with .NET: `System.Net.Http` for the client, `System.Text.Json` for the
  parsers and the request bodies, `System.Diagnostics.Process` for the process runner, the
  `[GeneratedRegex]` source generator for the instance-name, model key, GPU value, and ANSI escape
  patterns, and the `LibraryImport` source generator for `GlobalMemoryStatusEx`.
- The project file sets `AllowUnsafeBlocks` for the `LibraryImport` stub, and copies
  `ComfyUi\Workflows\**` to the output folder with `PreserveNewest`.
- Targets `net10.0` with nullable reference types and implicit usings on. The SDK is pinned in
  [global.json](../../global.json).

## Build and test

From the repository root:

```shell
dotnet build
dotnet test --filter-not-trait "Category=Benchmark" --max-parallel-test-modules 1
```

The tests are described in the
[test project README](../../tests/PromptToPixels.Integrations.Tests/README.md). Toolchain rules are
in [CLAUDE.md](../../CLAUDE.md).

## Not built yet

Nothing in this list exists today.

- Any caller of the ComfyUI client or the seed setter.
- Any caller of the GPU memory or system memory reader.
- Readers for Linux or any other operating system besides Windows.
- Any caller of the LM Studio controller.
- Sending prompts to the model loaded in LM Studio.
- Any caller besides the Harness.
