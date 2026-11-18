# PromptToPixels.Harness.Tests

Unit tests for [PromptToPixels.Harness](../../src/PromptToPixels.Harness/README.md). Every test is
deterministic and runs in process. None needs a GPU, ComfyUI, or a network. Two classes touch the
disk: `RunFileWriterTests` writes and reads files only in its own new folder under the test output
folder, and one `RepositoryRootTests` test checks for `PromptToPixels.slnx` with `File.Exists`
from the test output folder upward. The parser tests and their fixtures are in
[PromptToPixels.Integrations.Tests](../PromptToPixels.Integrations.Tests/README.md).

## How to run

From the repository root:

```shell
dotnet test --filter-not-trait "Category=Benchmark"
```

xUnit v3 on Microsoft Testing Platform does not accept the VSTest `--filter` syntax, so the trait
filter uses `--filter-not-trait`. The `Benchmark` category is for tests that load and unload models
on the real GPU. They run only when the user asks. No test in this project has that trait yet, so
today the filter excludes nothing.

## What is covered

| Test class | Covers | Notable cases |
|---|---|---|
| [CsvMeasurementWriterTests](Measurements/CsvMeasurementWriterTests.cs) | `CsvMeasurementWriter` | Exact header and row text. Null values become empty fields. RFC 4180 quoting of commas, quotes, CR, and LF, in the notes and in the run id and step name. CRLF after every line. A non-UTC timestamp is converted to UTC. The same output under de-DE. Stream output starts with `run_id` (no BOM), encodes `é` as UTF-8, and leaves the stream open. `elapsed_ms` rounds to the nearest microsecond: 4 ticks prints `0` and 6 ticks prints `0.001`. Exact ties are not pinned. The timestamp is truncated to the millisecond, so the last instant of a day stays on that day. Null arguments throw `ArgumentNullException` with the parameter name, and null rows throw before anything is written. |
| [ThresholdEvaluatorTests](Thresholds/ThresholdEvaluatorTests.cs) | `ThresholdEvaluator` and `HarnessThresholds.Default` | The defaults match the spec. Each of the six rules at its limit, 1 unit under, and 1 unit over (1 byte or 1 tick). Shared memory shrinking passes. Ejecting far below the baseline passes. Each missing reading fails exactly the rules that need it. An empty run fails every rule. A run over by one on every rule reports all six, in rule order. Exact message text. Custom thresholds are used. Null readings or thresholds throw `ArgumentNullException`. |
| [MeasurementRowTests](Measurements/MeasurementRowTests.cs) | Rejecting negative values in `MeasurementRow` | Each of the six checked fields (iteration, the four byte counts, and elapsed time) at -1 throws `ArgumentOutOfRangeException` naming the field, through the constructor and through `with`. Each at 0 is accepted and stored. Null `ComfyUiFreeVramBytes` and `Elapsed` are still accepted by the constructor. |
| [HarnessReadingsTests](Thresholds/HarnessReadingsTests.cs) | Rejecting negative values in `HarnessReadings` | Each of the seven readings at -1 throws `ArgumentOutOfRangeException` naming the property, and each at 0 is accepted and stored. A `with` that sets a reading to -1 throws with the same parameter name. |
| [RunMetadataTests](Measurements/RunMetadataTests.cs) | `RunMetadata.NotRecorded` | The text is exactly `not recorded`. |
| [RunSummaryWriterTests](Measurements/RunSummaryWriterTests.cs) | `RunSummaryWriter` | The task's sample summary gives the expected text character for character. Each variation changes exactly one line of that text: `forced_failure` and `llm_load_skipped` true, an error type, and a 1.5 ms limit written as `1.5`. A start time at +01:00 and one 9,999 ticks past the millisecond both give the sample text. Violations keep their order. A `+` and an `é` come out as ASCII escapes, pinned as observed, and read back equal. A de-DE culture with its time separator changed to `.` gives the same text, after two preconditions show that culture would change both. Null summary, run id, stack, thresholds, and violations each fail. Stream output starts with `{` (no BOM), equals `Format` as UTF-8, and leaves the stream open. |
| [RoundTripStepsTests](RoundTrip/RoundTripStepsTests.cs) | `RoundTripSteps` | The seven names in run order, as literals and as the constants. |
| [RoundTripReadingsMapperTests](RoundTrip/RoundTripReadingsMapperTests.cs) | `RoundTripReadingsMapper` | A full run with a different value in every field maps all seven readings. Each missing mapped row nulls only its readings. A null elapsed time nulls only that time. No rows give all nulls. A null sequence, a null row, two run ids that differ only in case, two iterations, and a repeated step (used, unused, or unknown) each fail. An unknown step is ignored. `After_Free` beside `after_free` is neither matched nor a duplicate, and in its place leaves the two after-free readings null. Reversed rows give the same readings. The full run passes `ThresholdEvaluator`, and no rows fail all six rules as not measured. |
| [RunIdTests](RoundTrip/RunIdTests.cs) | `RunId.FromUtc` | The exact text for a fixed instant, an offset converted to UTC, and 23:59:59.9999999 staying in that second. |
| [RepositoryRootTests](RoundTrip/RepositoryRootTests.cs) | `RepositoryRoot.Find` | With a fake probe over path strings: the marker in the start folder, two levels up, the nearest of two, in the filesystem root, and nowhere (the exact message). A trailing separator is accepted and not returned. Null and empty arguments fail. One test finds the real repository from the test output folder with `File.Exists`. |
| [RunFileWriterTests](RoundTrip/RunFileWriterTests.cs) | `RunFileWriter` | Both files are named by run id and hold the same bytes as the two writers. No rows give a header-only CSV. A missing folder is created. An existing CSV or JSON stops the write with the exact message and leaves both sides unchanged. Five unsafe run ids (including `../x` and a trailing newline), a summary the JSON writer refuses, and a null row each fail with no folder or file created. Null and empty arguments fail. |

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

## Fixtures

None. Every value is written in the tests. The captured ComfyUI fixtures are described in the
[Integrations.Tests README](../PromptToPixels.Integrations.Tests/README.md#fixtures).

## Toolchain

- `xunit.v3` 4.0.3 is the only package reference. It runs on Microsoft Testing Platform.
- `<OutputType>Exe</OutputType>`: xUnit v3 on Microsoft Testing Platform builds the test project as
  its own executable.
- [global.json](../../global.json) sets `"test": { "runner": "Microsoft.Testing.Platform" }`. That
  setting is what makes `dotnet test` use Microsoft Testing Platform instead of VSTest.
- No VSTest packages (`Microsoft.NET.Test.Sdk`, `xunit.runner.visualstudio`).
  [CLAUDE.md](../../CLAUDE.md) explains why.
- One project reference, to `PromptToPixels.Harness`. `PromptToPixels.Integrations` comes in through
  it, which is how `ThresholdEvaluatorTests` uses `ByteUnits.BytesPerGb`.
- Targets `net10.0` with nullable reference types and implicit usings on.

## Not covered yet

These gaps exist today. Nothing in this list is tested.

- There are no `Benchmark` tests.
- `RunId.FromUtc` has no culture test. Its format has no separators, so only a culture with a
  non-Gregorian default calendar could change it, and that depends on the culture data a machine
  has. The code passes the invariant culture.
- `RunFileWriter` refusing a file that appears between its existence check and its write is not
  tested.
- `RepositoryRoot.Find` with a relative start folder is not tested.
- Which error wins when several inputs are bad at once is not tested for the mapper, the writers,
  or `RepositoryRoot`.
