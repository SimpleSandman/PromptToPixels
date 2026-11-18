# PromptToPixels.Harness

A class library of building blocks for a harness that will measure GPU memory and timing when an
LLM and ComfyUI image generation share one GPU. Nothing measures anything yet: the library formats,
checks, and writes values that later code will collect. Parsing ComfyUI and GPU counter data, and the byte
and GB conversions, live in [PromptToPixels.Integrations](../PromptToPixels.Integrations/README.md),
which this project references. Today nothing calls it except its tests in
[PromptToPixels.Harness.Tests](../../tests/PromptToPixels.Harness.Tests/README.md).

## Status

- Writes measurement rows as CSV with the same numbers, quoting, and line endings on any machine.
- Writes a run summary (run id, start time, software stack, limits, result) as fixed-layout JSON.
- Writes one run's CSV and JSON into a folder, named by run id, and never overwrites a file.
- Maps one run's rows onto the readings the rules check, by step name.
- Checks one run's readings against six pass/fail rules and lists every failure.
- Builds run ids from the start time, and finds the repository root by its solution file.
- Rejects negative readings. `MeasurementRow` and `HarnessReadings` throw
  `ArgumentOutOfRangeException` for a negative byte count, duration, or iteration, naming the
  property. Null still means "not measured".
- Its only file I/O is `RunFileWriter`, which creates the output folder and two new files in it.
  `RepositoryRoot` checks for files only through a function the caller passes.

## What is in here

| Folder | Responsibility | Key types |
|---|---|---|
| `Measurements/` | One memory sample per step, CSV output, the run metadata record, and the JSON run summary | [MeasurementRow](Measurements/MeasurementRow.cs), [CsvMeasurementWriter](Measurements/CsvMeasurementWriter.cs), [RunMetadata](Measurements/RunMetadata.cs), [RunSummary](Measurements/RunSummary.cs), [RunSummaryWriter](Measurements/RunSummaryWriter.cs) |
| `RoundTrip/` | Pieces of a round-trip run: step names, rows to readings, run ids, the repository root, and a run's output files | [RoundTripSteps](RoundTrip/RoundTripSteps.cs), [RoundTripReadingsMapper](RoundTrip/RoundTripReadingsMapper.cs), [RunId](RoundTrip/RunId.cs), [RepositoryRoot](RoundTrip/RepositoryRoot.cs), [RunFileWriter](RoundTrip/RunFileWriter.cs), [RunFiles](RoundTrip/RunFiles.cs) |
| `Thresholds/` | Pass/fail rules for one run | [ThresholdEvaluator](Thresholds/ThresholdEvaluator.cs), [HarnessReadings](Thresholds/HarnessReadings.cs), [HarnessThresholds](Thresholds/HarnessThresholds.cs), [ThresholdRule](Thresholds/ThresholdRule.cs), [ThresholdViolation](Thresholds/ThresholdViolation.cs) |

[NonNegative.cs](NonNegative.cs) sits at the project root, outside the folders. It is the internal
check that both `MeasurementRow` and `HarnessReadings` call to reject negative readings.

## How it works

**Memory is bytes.** Every memory reading and limit is a whole number of bytes in a `long`. GB
shows up only at the edges. The default limits are written in GB and converted once with
`ByteUnits.FromGb`. CSV columns and messages show bytes as GB with three decimals. `ByteUnits`
lives in Integrations, and its README explains why "GB" means binary GB (1024^3 bytes).

**Inputs.** The parsers for ComfyUI's `/system_stats` and the GPU counter instance names are in
Integrations. Nothing here calls them yet.

**Outputs.** Each sample is a `MeasurementRow`: run id, iteration, step name, timestamp, dedicated
VRAM, shared GPU memory, system RAM, free-text notes, and two optional values (ComfyUI's free VRAM
and the step's elapsed time). `CsvMeasurementWriter` writes a fixed header and one line per row,
either to a `Stream` (UTF-8 without a BOM, left open) or to a `TextWriter`. The caller owns the
file. A null optional value becomes an empty field. `elapsed_ms` is rounded to the nearest
microsecond, and the timestamp is truncated to the millisecond, never rounded up.

**Valid readings.** A reading that is present is never negative. `MeasurementRow` checks its
iteration, byte counts, and elapsed time, and `HarnessReadings` checks all seven readings. A
negative value throws `ArgumentOutOfRangeException` naming the property, whether the record comes
from a constructor, an object initializer, or `with`. `MeasurementRow` is a positional record, so
each checked property has two checks. Its initializer covers the constructor, because an
initializer writes the backing field directly. Its init accessor covers `with`, which never runs
the initializer.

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

**Mapping.** `RoundTripReadingsMapper.Map` turns the rows of one run and one iteration into
`HarnessReadings`. `after_free` gives dedicated and shared memory after `/free`. `llm_loaded` gives
both with the LLM loaded, and its elapsed time is the load time. `llm_ejected` gives dedicated
memory after the eject, and `generate_warm`'s elapsed time is the warm generation time. A missing
row or a null elapsed time leaves that reading null, so its rules report "not measured". A null
row, rows from two runs or two iterations, or any step name twice are refused. Names match
ordinally, case included, and other names are ignored. `RoundTripSteps` holds the seven names.

**Run files.** `RunId.FromUtc` writes the UTC start time as `yyyyMMddTHHmmssZ`, dropping the
fraction. `RunSummaryWriter` writes a `RunSummary` as four JSON objects (run, stack, thresholds,
result) with two-space indents, `\n` line ends on every OS, and one final `\n`. Byte limits are
whole numbers, time limits are milliseconds, and `started_utc` is truncated to the millisecond.
Text goes through `Utf8JsonWriter`'s default encoder, so every byte is ASCII, and `+` or a
non-ASCII letter is written as a JSON escape. `RunFileWriter.Write` accepts only a run id of
exactly that shape, refuses when `<run id>.csv` or `<run id>.json` exists, builds both outputs in
memory, then creates the folder and each file as a new file. `RunMetadata.NotRecorded` is the text
a stack field holds when it was not collected.

**Repository root.** `RepositoryRoot.Find` walks from a start folder up through its parents and
returns the first one for which the caller's `fileExists` function finds `PromptToPixels.slnx`.
The result has no trailing separator unless it is a filesystem root.

## Design decisions

| Decision | Reason | Tradeoff |
|---|---|---|
| Memory in whole bytes, time as `TimeSpan` | Inclusive limits compare exactly with no floating-point tolerance. Boundary tests can step by 1 byte or 1 tick. | GB values must be converted at the edges. `FromGb` rounds to the nearest byte (ties away from zero) and rejects negative, non-finite, or too-large input. |
| The CSV and JSON writers take a caller-owned stream | They can be tested with in-memory streams, with no disk. | File handling lives in a separate class, `RunFileWriter`, with its own disk tests. |
| Parsing and units live in Integrations | Code that talks to an external system sits in one project with no project references, so other projects can use it later. | This project depends on Integrations for `ByteUnits`, and a reader has to look in two places. |
| Every rule is checked, and missing readings fail | One run shows all its problems at once, and a run that crashed can't pass by accident. | A run that stops early produces a long list of `NotMeasured` violations. |
| One-sided eject rule | Only memory still held above the baseline is a problem. | An eject reading far below the baseline is never flagged. |
| `HarnessReadings` is separate from `MeasurementRow` | The rules don't depend on step names. | `RoundTripReadingsMapper` maps rows by step name, so a row with a misspelled name leaves its readings "not measured". |
| The mapper refuses duplicate steps and mixed runs or iterations | Picking one of two rows would hide a bug in the code that produced them. | One stray row fails the whole mapping, even when the readings could still be computed. |
| CSV uses the invariant culture, RFC 4180 quoting, CRLF, and UTF-8 without a BOM | Numbers and lines read the same on any machine. A de-DE machine still writes `5.500`, not `5,500`. Without a BOM, the first column name is plain `run_id`, and plain ASCII opens the same everywhere. | Non-ASCII text may be misread by a spreadsheet app that opens the file directly. Notes are ASCII in practice. |
| The JSON summary uses `\n`, two-space indents, and the default encoder | It reads and diffs the same on every OS, and every byte is ASCII, so a value with `+` or a non-ASCII letter still reads back exactly. | Escaped text, such as the `+` in a PyTorch version, is harder to read by eye. |
| `RunFileWriter` never overwrites and accepts only a run id of the exact form | A run's files are evidence, and the run id becomes a file name, so `../x` must never reach a path. | Two runs started in the same second get the same id, and the second fails with "already has output files". |
| Both run outputs are built in memory before any file is created | A refused row or summary leaves nothing behind that would block a rerun with the same id. | The whole CSV is held in memory once. |
| `RepositoryRoot` takes the file check as a function | It is tested on plain path strings, with no disk, on any OS. | The caller must pass `File.Exists`. |
| Thresholds are an init-only record with a `Default` | A run can override one limit with `with` and keep the rest. | The defaults live in code. There is no config file, so changing one means a rebuild. |
| Negative readings are rejected in the records, not in `ThresholdEvaluator` | A negative reading is a measuring bug, not a failed rule, so it fails where it is created, naming the property. The evaluator computes negative differences on purpose (shared memory that shrank, an eject below the baseline), so a sign check there would mix input validation into the rules. | A negative reading throws instead of showing up in the violation list next to the other problems. The explicit properties on `MeasurementRow` also move its six checked fields to the end of `ToString()`, which nothing depends on. |

## Dependencies

- Project references: [PromptToPixels.Integrations](../PromptToPixels.Integrations/README.md), for
  `ByteUnits`, which `CsvMeasurementWriter`, `HarnessThresholds`, and `ThresholdEvaluator` use to
  convert between bytes and binary GB.
- NuGet packages: no direct package reference. `System.Diagnostics.PerformanceCounter` arrives through `PromptToPixels.Integrations`.
- Everything else ships with .NET: `System.Text.Json` for the run summary, and the
  `[GeneratedRegex]` source generator for the run id check.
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

- A runner. Nothing here starts ComfyUI or an LLM runtime, loads or ejects models, or times a step.
- Collecting `RunMetadata` values. Nothing fills the stack fields, and outside the tests nothing
  calls `RunFileWriter`, `RunSummaryWriter`, `RoundTripReadingsMapper`, or `RepositoryRoot`.
