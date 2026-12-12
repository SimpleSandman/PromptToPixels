# PromptToPixels.Harness.Tests

Unit tests for [PromptToPixels.Harness](../../src/PromptToPixels.Harness/README.md), plus one
Benchmark test that drives the real round trip. Every test except that one is deterministic and
runs in process, with no GPU, ComfyUI, LM Studio, or network. The Benchmark test is left out of the
everyday run (see "How to run"). Three classes touch the disk in the everyday run:
`RunFileWriterTests` writes and reads files only in its own new folder under the test output
folder, one `RepositoryRootTests` test checks for `PromptToPixels.slnx` with `File.Exists` from the
test output folder upward, and `HandScriptContractTests` reads the hand script as text. The parser
tests and their fixtures are in
[PromptToPixels.Integrations.Tests](../PromptToPixels.Integrations.Tests/README.md).

## How to run

From the repository root:

```shell
dotnet test --filter-not-trait "Category=Benchmark" --max-parallel-test-modules 1
```

xUnit v3 on Microsoft Testing Platform does not accept the VSTest `--filter` syntax, so the trait
filter uses `--filter-not-trait`. The `Benchmark` category is for tests that load and unload models
on the real GPU. One test here has that trait:
`GpuHandoffBenchmarkTests.RoundTrip_OnTheRealMachine_StaysWithinThresholds`. It is guarded twice.
The filter above leaves it out of the everyday run, and it skips itself unless it runs on Windows
with the environment variable `PROMPTTOPIXELS_RUN_BENCHMARK` at exactly `1`. Only the hand script
[scripts/run-gpu-handoff-benchmark.ps1](../../scripts/run-gpu-handoff-benchmark.ps1) sets that
variable. The script is run by hand, never by the everyday command. A run writes one CSV file and
one JSON file to `artifacts/harness` under the repository root, which git ignores. Four real runs
were copied by hand to [measurements/gpu-handoff](../../measurements/gpu-handoff/README.md).

Observed on 2026-11-18 on Windows, in the runs made while this test was added: with the filter
above, the Benchmark test showed neither in the total nor in the skipped list.

## What is covered

| Test class | Covers | Notable cases |
|---|---|---|
| [CsvMeasurementWriterTests](Measurements/CsvMeasurementWriterTests.cs) | `CsvMeasurementWriter` | Exact header and row text. Null values become empty fields. RFC 4180 quoting of commas, quotes, CR, and LF, in the notes and in the run id and step name. CRLF after every line. A non-UTC timestamp is converted to UTC. The same output under de-DE. Stream output starts with `run_id` (no BOM), encodes `é` as UTF-8, and leaves the stream open. `elapsed_ms` rounds to the nearest microsecond: 4 ticks prints `0` and 6 ticks prints `0.001`. Exact ties are not pinned. The timestamp is truncated to the millisecond, so the last instant of a day stays on that day. Null arguments throw `ArgumentNullException` with the parameter name, and null rows throw before anything is written. |
| [ThresholdEvaluatorTests](Thresholds/ThresholdEvaluatorTests.cs) | `ThresholdEvaluator` and `HarnessThresholds.Default` | The defaults match the spec. Each of the six rules at its limit, 1 unit under, and 1 unit over (1 byte or 1 tick). Shared memory shrinking passes. Ejecting far below the baseline passes. Each missing reading fails exactly the rules that need it. An empty run fails every rule. A run over by one on every rule reports all six, in rule order. Exact message text. Custom thresholds are used. Null readings or thresholds throw `ArgumentNullException`. |
| [MeasurementRowTests](Measurements/MeasurementRowTests.cs) | Rejecting negative values in `MeasurementRow` | Each of the six checked fields (iteration, the four byte counts, and elapsed time) at -1 throws `ArgumentOutOfRangeException` naming the field, through the constructor and through `with`. Each at 0 is accepted and stored. Null `ComfyUiFreeVramBytes` and `Elapsed` are still accepted by the constructor. |
| [HarnessReadingsTests](Thresholds/HarnessReadingsTests.cs) | Rejecting negative values in `HarnessReadings` | Each of the seven readings at -1 throws `ArgumentOutOfRangeException` naming the property, and each at 0 is accepted and stored. A `with` that sets a reading to -1 throws with the same parameter name. |
| [RunMetadataTests](Measurements/RunMetadataTests.cs) | `RunMetadata.NotRecorded` | The text is exactly `not recorded`. |
| [RunSummaryWriterTests](Measurements/RunSummaryWriterTests.cs) | `RunSummaryWriter` | A fixed sample summary gives the expected text character for character. Each variation changes exactly one line of that text: `forced_failure` and `llm_load_skipped` true, an error type, and a 1.5 ms limit written as `1.5`. A start time at +01:00 and one 9,999 ticks past the millisecond both give the sample text. Violations keep their order. A `+` and an `é` come out as ASCII escapes, pinned as observed, and read back equal. A de-DE culture with its time separator changed to `.` gives the same text, after two preconditions show that culture would change both. Null summary, run id, stack, thresholds, and violations each fail. Stream output starts with `{` (no BOM), equals `Format` as UTF-8, and leaves the stream open. |
| [RoundTripStepsTests](RoundTrip/RoundTripStepsTests.cs) | `RoundTripSteps` | The seven names in run order, as literals and as the constants. |
| [RoundTripReadingsMapperTests](RoundTrip/RoundTripReadingsMapperTests.cs) | `RoundTripReadingsMapper` | A full run with a different value in every field maps all seven readings. Each missing mapped row nulls only its readings. A null elapsed time nulls only that time. No rows give all nulls. A null sequence, a null row, two run ids that differ only in case, two iterations, and a repeated step (used, unused, or unknown) each fail. An unknown step is ignored. `After_Free` beside `after_free` is neither matched nor a duplicate, and in its place leaves the two after-free readings null. Reversed rows give the same readings. The full run passes `ThresholdEvaluator`, and no rows fail all six rules as not measured. |
| [RunIdTests](RoundTrip/RunIdTests.cs) | `RunId.FromUtc` | The exact text for a fixed instant, an offset converted to UTC, and 23:59:59.9999999 staying in that second. |
| [RepositoryRootTests](RoundTrip/RepositoryRootTests.cs) | `RepositoryRoot.Find` | With a fake probe over path strings: the marker in the start folder, two levels up, the nearest of two, in the filesystem root, and nowhere (the exact message). A trailing separator is accepted and not returned. Null and empty arguments fail. One test finds the real repository from the test output folder with `File.Exists`. |
| [RunFileWriterTests](RoundTrip/RunFileWriterTests.cs) | `RunFileWriter` | Both files are named by run id and hold the same bytes as the two writers. No rows give a header-only CSV. A missing folder is created. An existing CSV or JSON stops the write with the exact message and leaves both sides unchanged. Five unsafe run ids (including `../x` and a trailing newline), a summary the JSON writer refuses, and a null row each fail with no folder or file created. Null and empty arguments fail. Rows with another run id than the summary's are written unchanged. |
| [RoundTripOptionsTests](RoundTrip/RoundTripOptionsTests.cs) | `RoundTripOptions` | The four defaults: the default limits, a 250 ms poll interval, a 120 s generation timeout, and a 2 s settle delay. |
| [RoundTripRunnerTests](RoundTrip/RoundTripRunnerTests.cs) | `RoundTripRunner` | Each null constructor argument, null options, a null workflow, stack, or thresholds, and an out-of-range time fail, the last two groups with nothing called. A zero settle delay is allowed. A graph without the seed node throws with nothing called. A full run: seven rows in run order, the whole 33-call sequence across all fakes, the run id and start time, both seed graphs, each row's four memory values, the seven timestamps, and every elapsed time (24 s and 16 s for the generations, 300 ms and 1 s without the delay, and 4.72 s for a load during which the clock moved 6 s). The options reach both waits and all three delays, each wait gets its own prompt id, the stack takes the versions of the first stats, and the token reaches all 19 calls that take one. The capacity limit at the limit, one byte over, and with a lower limit in the options. Eleven failing calls each return the error with the rows so far and exactly one unload after it. The cleanup gets `CancellationToken.None`, a failing cleanup is kept beside the first error, a cancellation is returned and not thrown, two devices give the exact message, and a failed first read leaves the stack unchanged. |
| [RoundTripVerdictTests](RoundTrip/RoundTripVerdictTests.cs) | `RoundTripVerdict` | A run passes only with no error and no violation. A warm time one tick over its limit, and no rows at all, give the evaluator's own messages. An error with rows inside every limit fails and records the type's full name. The skipped-load flag, the forced-failure flag, the run id, start time, stack, and thresholds are copied. Null arguments fail. |
| [BenchmarkEnvironmentTests](Benchmark/BenchmarkEnvironmentTests.cs) | [BenchmarkEnvironment](Benchmark/BenchmarkEnvironment.cs) | The opt-in is on only for Windows with exactly `1`: not for a missing or empty value, a space on either side, `true`, `0`, or a trailing line feed. The forced failure needs exactly `1` too. Each text variable, missing or empty, gives `not recorded`, and a set one is kept with its spaces. Only the five variables are read, and their names are pinned. |
| [BenchmarkThresholdsTests](Benchmark/BenchmarkThresholdsTests.cs) | [BenchmarkThresholds](Benchmark/BenchmarkThresholds.cs) | The defaults when not forced. Forced: a warm limit of zero, the other five limits unchanged, and one tick of warm time is an over-limit violation. |
| [HandScriptContractTests](Benchmark/HandScriptContractTests.cs) | The texts the hand script shares with the Benchmark test | The five variable names and `not recorded`, each in single quotes, the test project path, and the trait filter are found in the script's text. The script is never run. |
| [GpuHandoffBenchmarkTests](Benchmark/GpuHandoffBenchmarkTests.cs) | The real round trip (Benchmark category) | Wiring only: the real clients and readers, `RoundTripRunner`, `RoundTripVerdict`, `RunFileWriter`, then one assertion. Not part of the everyday run. |

## Conventions

- **Names**: PascalCase segments joined by underscores. Most names are
  `Member_Condition_Expected`, for example `FormatRow_NullOptionalValues_WritesEmptyFields`. The
  variations in use:
  - A segment is left out when it adds nothing. `Default_MatchesSpecLimits` has no condition.
  - `ThresholdEvaluatorTests` leaves out the method because every test calls `Evaluate`, as in
    `SharedMemoryShrinksOnLlmLoad_Passes`.
  - `HarnessReadingsTests` leaves out the member for the object-initializer tests, as in
    `MinusOne_ThrowsNamingTheProperty`.
  - Boundary theories are named `<Rule>_Boundary`.
- **Layout**: test folders and namespaces mirror the source project. `Thresholds/` here tests
  `Thresholds/` there, in the namespace `PromptToPixels.Harness.Tests.Thresholds`.
- **Comments**: every test class has a summary and an "Interview angle" remark that says what the
  class shows a reviewer. Every test has a comment that starts with "Proves" and says what it
  proves and why. See rule 4 in [CLAUDE.md](../../CLAUDE.md).
- **Boundary tests**: each inclusive limit is tested at offsets -1, 0, and +1 in the smallest unit,
  which is 1 byte or 1 tick. The expected limits are written as literals from the spec, not read
  from `HarnessThresholds`, so a wrong default can't pass by checking itself.
- **Negative-value tests**: each checked field is tested at -1 and 0 in its smallest unit (1, 1 byte,
  or 1 tick). The theories pick the field by `nameof`, and an unknown name throws, so a typo can't
  pass without testing anything.
- **One change per test**: tests start from a passing baseline (the `AllGood` readings or
  `SampleRow()`) and change one field with `with`, so any failure comes from that field.
- **Exact assertions**: most tests compare whole strings, byte arrays, or exact numbers instead of
  checking that the output looks right.
- **Culture-sensitive tests**: `CsvMeasurementWriterTests.Write_UnderGermanCulture_KeepsDotDecimals`
  sets `CurrentCulture` and `CurrentUICulture` to de-DE, where "," is the decimal separator. It
  restores both in a `finally` block so de-DE doesn't leak into other tests.
  `RunSummaryWriterTests.Format_UnderGermanCulture_SameText` does the same with a de-DE copy whose
  time separator is `.`, and first asserts that this culture formats `15.30` and `1,5`.
- **Exception messages**: `ArgumentException` may append the parameter name to its message, so
  tests compare its message with `Assert.StartsWith` and check the parameter name separately.
- **Expected JSON text**: the sample in `RunSummaryWriterTests` is a raw string literal passed
  through `ReplaceLineEndings("\n")`, so it does not depend on whether git checked the file out
  with LF or CRLF. Variations replace one line of it, and fail if that line is not found once.
- **Files on disk**: `RunFileWriterTests` gives each test instance its own folder,
  `run-file-writer-<GUID>` under the test output folder, and deletes it in `Dispose`. Refusal tests
  check that no folder or file was created.
- **Fakes**: [RoundTrip/Fakes](RoundTrip/Fakes) holds one fake for each interface the runner drives,
  a fake delay, and `RoundTripScenario`, which builds the standard set. Every sample returns its
  own numbers in all four row fields, so a row built from the wrong sample fails a test. Expected
  values are written as literals in the tests, not read back from the fakes.
- **Shared call log**: every fake and the fake delay write each call to one `CallLog`, so a test
  checks the order of calls across all of them. `ThrowOn(method, n, exception)` makes the n-th call
  of a method throw. A call that throws is still in the log.
- **Fake clock**: the runner tests use `FakeTimeProvider`, started at 2026-11-18T12:00:00.500Z. Each
  fake moves it by a fixed amount per call, and the fake delay by the amount it was asked for. So
  no test waits in real time, and no assertion depends on how fast the machine is.
- **Injected environment**: `BenchmarkEnvironment` takes the operating system check and the
  variable lookup as arguments, so its tests set no environment variable.

## Fixtures

None of its own. Every value is written in the tests. Two classes read files that belong to other
parts of the repository: `HandScriptContractTests` reads the hand script, and the Benchmark test
reads the workflow graph that the Integrations project copies to the output folder. The captured
ComfyUI fixtures are described in the
[Integrations.Tests README](../PromptToPixels.Integrations.Tests/README.md#fixtures).

## Toolchain

- `xunit.v3` 4.0.3 runs the tests, on Microsoft Testing Platform.
- `Microsoft.Extensions.TimeProvider.Testing` 10.11.0 provides `FakeTimeProvider`, the fake clock
  of the runner tests. It is the second and last package reference.
- `<OutputType>Exe</OutputType>`: xUnit v3 on Microsoft Testing Platform builds the test project as
  its own executable.
- [global.json](../../global.json) sets `"test": { "runner": "Microsoft.Testing.Platform" }`. That
  setting is what makes `dotnet test` use Microsoft Testing Platform instead of VSTest.
- No VSTest packages (`Microsoft.NET.Test.Sdk`, `xunit.runner.visualstudio`).
  [CLAUDE.md](../../CLAUDE.md) explains why.
- One project reference, to `PromptToPixels.Harness`. `PromptToPixels.Integrations` comes in through
  it, which is how `ThresholdEvaluatorTests` uses `ByteUnits.BytesPerGb` and how the fakes and the
  Benchmark test use the Integrations interfaces and clients.
- Targets `net10.0` with nullable reference types and implicit usings on.

## Not covered yet

These gaps exist today. Nothing in this list is tested.

- The body of the Benchmark test never runs in the everyday run. Its only record is the four real
  runs in [measurements/gpu-handoff](../../measurements/gpu-handoff/README.md).
- That `RoundTripRunner` reads the clock exactly once for the start time and the run id is not
  tested. Only the resulting values are.
- Which check wins when several options of a run are bad at once is not tested.
- The stack a run returns when its first sample fails the device-count check is not tested.
- A delay function that throws is not tested.
- That the runner does no file I/O, uses no clock or wait of its own, and calls
  `ConfigureAwait(false)` on every await is checked by reading the code, not by a test.
- `RunId.FromUtc` has no culture test. The code passes the invariant culture explicitly.
- `RunFileWriter` refusing a file that appears between its existence check and its write is not
  tested.
- `RepositoryRoot.Find` with a relative start folder is not tested.
- Which error wins when several inputs are bad at once is not tested for the mapper, the writers,
  or `RepositoryRoot`.
