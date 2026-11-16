# PromptToPixels.Harness

A class library of building blocks for a harness that will measure GPU memory and timing when an
LLM and ComfyUI image generation share one GPU. Nothing measures anything yet: the library formats
and checks values that later code will collect. Parsing ComfyUI and GPU counter data, and the byte
and GB conversions, live in [PromptToPixels.Integrations](../PromptToPixels.Integrations/README.md),
which this project references. Today nothing calls it except its tests in
[PromptToPixels.Harness.Tests](../../tests/PromptToPixels.Harness.Tests/README.md).

## Status

- Writes measurement rows as CSV with the same numbers, quoting, and line endings on any machine.
- Checks one run's readings against six pass/fail rules and lists every failure.
- Rejects negative readings. `MeasurementRow` and `HarnessReadings` throw
  `ArgumentOutOfRangeException` for a negative byte count, duration, or iteration, naming the
  property. Null still means "not measured".
- Does no I/O of its own: it writes no files.

## What is in here

| Folder | Responsibility | Key types |
|---|---|---|
| `Measurements/` | One memory sample per step, CSV output, and the run metadata record | [MeasurementRow](Measurements/MeasurementRow.cs), [CsvMeasurementWriter](Measurements/CsvMeasurementWriter.cs), [RunMetadata](Measurements/RunMetadata.cs) |
| `Thresholds/` | Pass/fail rules for one run | [ThresholdEvaluator](Thresholds/ThresholdEvaluator.cs), [HarnessReadings](Thresholds/HarnessReadings.cs), [HarnessThresholds](Thresholds/HarnessThresholds.cs), [ThresholdRule](Thresholds/ThresholdRule.cs), [ThresholdViolation](Thresholds/ThresholdViolation.cs) |

[NonNegative.cs](NonNegative.cs) sits at the project root, outside both folders. It is the internal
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

## Design decisions

| Decision | Reason | Tradeoff |
|---|---|---|
| Memory in whole bytes, time as `TimeSpan` | Inclusive limits compare exactly with no floating-point tolerance. Boundary tests can step by 1 byte or 1 tick. | GB values must be converted at the edges. `FromGb` rounds to the nearest byte (ties away from zero) and rejects negative, non-finite, or too-large input. |
| The CSV writer takes a caller-owned stream or writer | It can be tested with in-memory streams, with no disk. | File handling must live somewhere else, and it doesn't exist yet. |
| Parsing and units live in Integrations | Code that talks to an external system sits in one project with no project references, so other projects can use it later. | This project depends on Integrations for `ByteUnits`, and a reader has to look in two places. |
| Every rule is checked, and missing readings fail | One run shows all its problems at once, and a run that crashed can't pass by accident. | A run that stops early produces a long list of `NotMeasured` violations. |
| One-sided eject rule | Only memory still held above the baseline is a problem. | An eject reading far below the baseline is never flagged. |
| `HarnessReadings` is separate from `MeasurementRow` | The rules don't depend on step names. | Rows have to be mapped onto readings, and that mapping doesn't exist yet. |
| CSV uses the invariant culture, RFC 4180 quoting, CRLF, and UTF-8 without a BOM | Numbers and lines read the same on any machine. A de-DE machine still writes `5.500`, not `5,500`. Without a BOM, the first column name is plain `run_id`, and plain ASCII opens the same everywhere. | Non-ASCII text may be misread by a spreadsheet app that opens the file directly. Notes are ASCII in practice. |
| Thresholds are an init-only record with a `Default` | A run can override one limit with `with` and keep the rest. | The defaults live in code. There is no config file, so changing one means a rebuild. |
| Negative readings are rejected in the records, not in `ThresholdEvaluator` | A negative reading is a measuring bug, not a failed rule, so it fails where it is created, naming the property. The evaluator computes negative differences on purpose (shared memory that shrank, an eject below the baseline), so a sign check there would mix input validation into the rules. | A negative reading throws instead of showing up in the violation list next to the other problems. The explicit properties on `MeasurementRow` also move its six checked fields to the end of `ToString()`, which nothing depends on. |

## Dependencies

- Project references: [PromptToPixels.Integrations](../PromptToPixels.Integrations/README.md), for
  `ByteUnits`, which `CsvMeasurementWriter`, `HarnessThresholds`, and `ThresholdEvaluator` use to
  convert between bytes and binary GB.
- NuGet packages: no direct package reference. `System.Diagnostics.PerformanceCounter` arrives through `PromptToPixels.Integrations`.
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

- Mapping `MeasurementRow`s onto `HarnessReadings`.
- Writing `RunMetadata` next to the CSV. Today it is only a record.
- A runner. Nothing here starts ComfyUI or an LLM runtime, loads or ejects models, or times a step.
