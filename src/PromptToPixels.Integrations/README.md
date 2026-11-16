# PromptToPixels.Integrations

A class library for code that talks to or parses an external system. Today it holds a ComfyUI HTTP
client with parsers for the responses it reads, the committed ComfyUI workflow graph, a parser for
Windows "GPU Adapter Memory" counter instance names, and the byte and binary GB conversions those
readings use. [PromptToPixels.Harness](../PromptToPixels.Harness/README.md) references it. Its tests
are in [PromptToPixels.Integrations.Tests](../../tests/PromptToPixels.Integrations.Tests/README.md).

## Status

- A ComfyUI client submits a workflow, polls its history until it finishes, frees GPU memory, and
  reads system stats. Nothing calls it yet.
- Parses the JSON bodies of ComfyUI's `POST /prompt`, `GET /history/{prompt_id}`, and
  `GET /system_stats`. A response it can't use throws `FormatException` naming the JSON path.
- Holds one API-format workflow graph and copies it to the build output.
- Parses Windows "GPU Adapter Memory" counter instance names strictly, and sums counter readings
  per adapter.
- Converts between bytes and binary GB, and formats GB the same way on any machine.
- Its only I/O is the client's HTTP calls, through an `HttpClient` the caller supplies. It reads no
  counters and no files.

## What is in here

| Folder | Responsibility | Key types |
|---|---|---|
| `ComfyUi/` | Call ComfyUI's HTTP API and parse its responses | [ComfyUiClient](ComfyUi/ComfyUiClient.cs), [PromptResponseParser](ComfyUi/PromptResponseParser.cs), [HistoryParser](ComfyUi/HistoryParser.cs), [SystemStatsParser](ComfyUi/SystemStatsParser.cs), [HistoryEntry](ComfyUi/HistoryEntry.cs) |
| `ComfyUi/Workflows/` | API-format workflow graphs, copied to the build output | [text-to-image.json](ComfyUi/Workflows/text-to-image.json) |
| `Gpu/` | Parse GPU Adapter Memory counter instance names and sum readings per adapter | [GpuCounterInstanceName](Gpu/GpuCounterInstanceName.cs), [GpuLuid](Gpu/GpuLuid.cs) |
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
project owner.

**GPU counters.** `GpuCounterInstanceName` parses names such as
`luid_0x00000000_0x00017eb1_phys_0` into an adapter LUID and a physical index. One adapter can
appear as several `phys_N` instances, so `SumByLuid` adds readings per LUID.

**Dependency direction.** This project has no project references. The Harness references it, and
nothing here names a Harness type.

## Design decisions

| Decision | Reason | Tradeoff |
|---|---|---|
| No project references | The Harness, and later other projects, can use the parsers without pulling in each other. | Anything both this project and the Harness need, such as `ByteUnits`, has to live here. |
| `ByteUnits` lives here, not in the Harness | `GpuDevice` needs it for its GB helpers, and this project can't reference the Harness. The Harness uses the same class, so GB has one definition. | A units helper sits in a project named for external systems. Its doc comments still describe the harness that uses it. |
| Binary GB (1024^3) | The limits were read from Task Manager, which labels binary units "GB". Decimal GB would put every limit about 7% off. | Anyone used to decimal GB (10^9) has to know these numbers are binary. |
| Parsers take strings, not HTTP responses or counter objects | They can be tested against a saved fixture, with no ComfyUI or GPU. | The client reads each body into a string before parsing it. Counter reads must live somewhere else, and they don't exist yet. |
| The caller owns the `HttpClient` | The caller picks the address and the lifetime (for example through `IHttpClientFactory`), and tests pass one built on a fake handler. | Every caller must set `BaseAddress` before the first call. |
| No interface for the client yet | There is one implementation, and a fake `HttpMessageHandler` tests it at the HTTP seam. | Code that uses the client can't swap in a stub without a fake handler. |
| Completion is detected by polling `GET /history/{prompt_id}` | It uses the same plain HTTP calls as everything else and is tested with the same fake handler. | ComfyUI's documentation shows the WebSocket for detecting completion and does not describe polling `/history`. Polling relies on what one capture showed: an empty object until the job finished, then a complete entry. |
| HTTP 400 from `/prompt` gets its own exception | ComfyUI validates the whole graph before queueing, and its 400 body names the node and the input. A typed exception keeps "the graph is wrong" apart from "the server failed". | A caller that treats every failure alike has to catch several exception types. |
| The workflow is re-serialized with `JsonNode` before sending | It is checked to be a JSON object before any request, and `JsonNode` keeps the raw text of each number, so a large seed is not rounded. | The body is rebuilt rather than sent byte for byte, so its whitespace differs from the input. |
| The workflow file is copied to the build output | Tests read the committed file from the build output, with no duplicate in the test project. | Every project that references this one, directly or not, gets a copy in its output: today the Harness, Harness.Tests, and Integrations.Tests. |
| Response parsing is strict on what it needs and ignores the rest | A broken response fails at the call that read it, with the field named. A run with no GPU device or no version info would be meaningless. Extra fields in newer ComfyUI versions don't break it. | A response missing any required field is rejected outright, even if the rest could be used. |
| Negative VRAM is rejected in the parser, not in `GpuDevice` | The parser already rejects everything else it can't use, naming the JSON path, so a negative byte count fails the same way. `GpuDevice` stays a plain record. | A `GpuDevice` built directly in code, not parsed, can still hold a negative value. |
| Strict instance-name pattern | `[0-9]` instead of `\d`, `\z` instead of `$`, and exactly 8 hex digits per group, so GPU Engine names and other lookalikes can't be miscounted as adapter memory. | If Windows ever changes the format, every name is rejected until the pattern is updated. |
| `SumByLuid` throws on a bad name | Silently dropping a counter would under-report VRAM and could make a failing run pass. | One unexpected instance name stops the whole sum. |
| No LUID is hard-coded | A LUID changes across reboots and driver resets. | The adapter has to be picked at run time from live data, and that code doesn't exist yet. |
| `FromGb` rejects negative, non-finite, and too-large input | A bad limit is a configuration bug. Failing beats comparing against garbage or an undefined cast. | Callers must pass a sane value or handle `ArgumentOutOfRangeException`. |

## Dependencies

- Project references: none.
- NuGet packages: none. Everything used ships with .NET: `System.Net.Http` for the client,
  `System.Text.Json` for the parsers and the request bodies, and the `[GeneratedRegex]` source
  generator for the instance-name pattern.
- The project file copies `ComfyUi\Workflows\**` to the output folder with `PreserveNewest`.
- Targets `net10.0` with nullable reference types and implicit usings on. The SDK is pinned in
  [global.json](../../global.json).

## Build and test

From the repository root:

```shell
dotnet build
dotnet test --filter-not-trait "Category=Benchmark"
```

The tests are described in the
[test project README](../../tests/PromptToPixels.Integrations.Tests/README.md). Toolchain rules are
in [CLAUDE.md](../../CLAUDE.md).

## Not built yet

Nothing in this list exists today.

- Any caller of the ComfyUI client.
- Setting a new seed in the workflow graph.
- Reading the Windows GPU counters and system RAM. This project parses counter names and sums
  values, but reads nothing.
- Choosing which adapter (LUID) to read, at run time from live data.
- Loading and ejecting the LLM through LM Studio's CLI.
- Any caller besides the Harness.
