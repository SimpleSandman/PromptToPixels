# PromptToPixels.Harness

A class library of building blocks for a harness that will measure GPU memory and timing when an
LLM and ComfyUI image generation share one GPU. Nothing measures anything yet: the library parses,
formats, and checks values that later code will collect. Today nothing calls it except its tests in
[PromptToPixels.Harness.Tests](../../tests/PromptToPixels.Harness.Tests/README.md).

## Status

- Parses the JSON body of ComfyUI's `GET /system_stats` into versions and GPU devices. A response
  it can't use throws `FormatException` naming the bad field.
- Parses Windows "GPU Adapter Memory" counter instance names strictly, and sums counter readings
  per adapter.
- Writes measurement rows as CSV with the same numbers, quoting, and line endings on any machine.
- Checks one run's readings against six pass/fail rules and lists every failure.
- Converts between bytes and binary GB.
- Does no I/O of its own: no HTTP, no counter reads, no file writes.

## What is in here

| Folder | Responsibility | Key types |
|---|---|---|
| `ComfyUi/` | Parse ComfyUI's `/system_stats` response | [SystemStatsParser](ComfyUi/SystemStatsParser.cs), [SystemStats](ComfyUi/SystemStats.cs), [GpuDevice](ComfyUi/GpuDevice.cs) |
| `Gpu/` | Parse GPU Adapter Memory counter instance names and sum readings per adapter | [GpuCounterInstanceName](Gpu/GpuCounterInstanceName.cs), [GpuLuid](Gpu/GpuLuid.cs) |
| `Measurements/` | One memory sample per step, CSV output, and the run metadata record | [MeasurementRow](Measurements/MeasurementRow.cs), [CsvMeasurementWriter](Measurements/CsvMeasurementWriter.cs), [RunMetadata](Measurements/RunMetadata.cs) |
| `Thresholds/` | Pass/fail rules for one run | [ThresholdEvaluator](Thresholds/ThresholdEvaluator.cs), [HarnessReadings](Thresholds/HarnessReadings.cs), [HarnessThresholds](Thresholds/HarnessThresholds.cs), [ThresholdRule](Thresholds/ThresholdRule.cs), [ThresholdViolation](Thresholds/ThresholdViolation.cs) |
| `Units/` | Byte and binary GB conversion and formatting | [ByteUnits](Units/ByteUnits.cs) |

## How it works

**Memory is bytes.** Every memory reading and limit is a whole number of bytes in a `long`. GB
shows up only at the edges. The default limits are written in GB and converted once with
`ByteUnits.FromGb`. CSV columns and messages show bytes as GB with three decimals. "GB" means
binary GB (1024^3 bytes), as Windows Task Manager shows it, because the limits came from there.

**Inputs.** `SystemStatsParser.Parse` takes the response body as a string. It returns the ComfyUI
version, the PyTorch version with its ROCm or CUDA suffix, and at least one device with total and
free VRAM in bytes. Fields it doesn't use are ignored. `GpuCounterInstanceName` parses names such
as `luid_0x00000000_0x00017eb1_phys_0` into an adapter LUID and a physical index. One adapter can
appear as several `phys_N` instances, so `SumByLuid` adds readings per LUID.

**Outputs.** Each sample is a `MeasurementRow`: run id, iteration, step name, timestamp, dedicated
VRAM, shared GPU memory, system RAM, free-text notes, and two optional values (ComfyUI's free VRAM
and the step's elapsed time). `CsvMeasurementWriter` writes a fixed header and one line per row,
either to a `Stream` (UTF-8 without a BOM, left open) or to a `TextWriter`. The caller owns the
file. A null optional value becomes an empty field. `elapsed_ms` is rounded to the nearest
microsecond, and the timestamp is truncated to the millisecond, never rounded up.

**Thresholds.** `ThresholdEvaluator.Evaluate` checks a `HarnessReadings` against a
`HarnessThresholds` and returns every violation in `ThresholdRule` order. An empty list means the
run passed. Limits are inclusive: a reading equal to the limit passes. Two rules are measured from
the post-`/free` baseline: shared memory growth when the LLM loads, and dedicated VRAM left after
the LLM is ejected. The eject rule is one-sided, so ending below the baseline passes. A missing
reading gives a `NotMeasured` violation for every rule that needs it. Over-limit messages show GB
or seconds plus the exact bytes or ticks.

The defaults in `HarnessThresholds.Default`:

| Rule | Default limit |
|---|---|
| Dedicated VRAM after ComfyUI's `/free` | 5.5 GB |
| Dedicated VRAM with the LLM loaded | 12.5 GB |
| Shared memory growth when the LLM loads | 0.5 GB |
| Dedicated VRAM after eject, above the post-`/free` reading | 0.5 GB |
| LLM load time | 8 s |
| Warm image generation time | 22 s |

## Design decisions

| Decision | Reason | Tradeoff |
|---|---|---|
| Memory in whole bytes, time as `TimeSpan` | Inclusive limits compare exactly with no floating-point tolerance. Boundary tests can step by 1 byte or 1 tick. | GB values must be converted at the edges. `FromGb` rounds to the nearest byte (ties away from zero) and rejects negative, non-finite, or too-large input. |
| Binary GB (1024^3) | The limits were read from Task Manager, which labels binary units "GB". Decimal GB would put every limit about 7% off. | Anyone used to decimal GB (10^9) has to know these numbers are binary. |
| Parsers and writer take strings and caller-owned streams | They can be tested against a saved fixture and in-memory streams, with no ComfyUI, GPU, or disk. | HTTP calls, counter reads, and file handling must live somewhere else, and they don't exist yet. |
| `/system_stats` parsing is strict on what it needs and ignores the rest | A run with no GPU device or no version info would be meaningless, so it fails at the start with the field named. Extra fields in newer ComfyUI versions don't break it. | A response missing any required field is rejected outright, even if the rest could be used. |
| Strict instance-name pattern | `[0-9]` instead of `\d`, `\z` instead of `$`, and exactly 8 hex digits per group, so GPU Engine names and other lookalikes can't be miscounted as adapter memory. | If Windows ever changes the format, every name is rejected until the pattern is updated. |
| `SumByLuid` throws on a bad name | Silently dropping a counter would under-report VRAM and could make a failing run pass. | One unexpected instance name stops the whole sum. |
| No LUID is hard-coded | A LUID changes across reboots and driver resets. | The adapter has to be picked at run time from live data, and that code doesn't exist yet. |
| Every rule is checked, and missing readings fail | One run shows all its problems at once, and a run that crashed can't pass by accident. | A run that stops early produces a long list of `NotMeasured` violations. |
| One-sided eject rule | Only memory still held above the baseline is a problem. | An eject reading far below the baseline is never flagged. |
| `HarnessReadings` is separate from `MeasurementRow` | The rules don't depend on step names. | Rows have to be mapped onto readings, and that mapping doesn't exist yet. |
| CSV uses the invariant culture, RFC 4180 quoting, CRLF, and UTF-8 without a BOM | Numbers and lines read the same on any machine. A de-DE machine still writes `5.500`, not `5,500`. Without a BOM, the first column name is plain `run_id`, and plain ASCII opens the same everywhere. | Non-ASCII text may be misread by a spreadsheet app that opens the file directly. Notes are ASCII in practice. |
| Thresholds are an init-only record with a `Default` | A run can override one limit with `with` and keep the rest. | The defaults live in code. There is no config file, so changing one means a rebuild. |

## Dependencies

- Project references: none.
- NuGet packages: none. Everything used ships with .NET: `System.Text.Json` for the parser, and
  the `[GeneratedRegex]` source generator for the instance-name pattern.
- Targets `net10.0` with nullable reference types and implicit usings on. The SDK is pinned in
  [global.json](../../global.json).

## Build and test

From the repository root:

```shell
dotnet build
dotnet test --filter-not-trait "Category=Benchmark"
```

The tests are described in the
[test project README](../../tests/PromptToPixels.Harness.Tests/README.md). Toolchain rules are in
[CLAUDE.md](../../CLAUDE.md).

## Not built yet

Nothing in this list exists today.

- Calling ComfyUI's `/system_stats` over HTTP. The parser only takes a string.
- Reading the Windows GPU counters and system RAM. The library parses counter names and sums
  values, but reads nothing.
- Choosing which adapter (LUID) to read, at run time from live data.
- Mapping `MeasurementRow`s onto `HarnessReadings`.
- Writing `RunMetadata` next to the CSV. Today it is only a record.
- Loading and ejecting the LLM through LM Studio's CLI.
- A runner. Nothing here starts ComfyUI or an LLM runtime, loads or ejects models, or times a step.
