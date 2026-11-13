# PromptToPixels.Harness.Tests

Unit tests for [PromptToPixels.Harness](../../src/PromptToPixels.Harness/README.md). Every test is
deterministic and runs in process. None needs a GPU, ComfyUI, or a network. The only file a test
reads is the JSON fixture that the build copies next to the test binary.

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
| [SystemStatsParserTests](ComfyUi/SystemStatsParserTests.cs) | `SystemStatsParser` and the `GpuDevice` GB helpers | The fixture parses to exact byte values. GB helpers divide by 1024^3 (the fixture's total VRAM is 15.921875 GB). Missing, null, and empty `devices` all fail. A missing or wrongly typed field is named in the error, including a fractional `vram_total`. Invalid JSON becomes a `FormatException` with the `JsonException` inside. |
| [GpuCounterInstanceNameTests](Gpu/GpuCounterInstanceNameTests.cs) | `GpuCounterInstanceName` (`Parse`, `TryParse`, `SumByLuid`) and `GpuLuid.ToString` | Real captured names. Uppercase hex. Near-miss names such as a GPU Engine counter name, a trailing newline, a leading space, an Arabic-Indic digit, 7 hex digits, and a negative index. A phys index past `int.MaxValue` is a `FormatException`, not an `OverflowException`, and `int.MaxValue` itself parses. Sums add the `phys` instances of one LUID and keep adapters apart. A bad name makes the sum throw. |
| [CsvMeasurementWriterTests](Measurements/CsvMeasurementWriterTests.cs) | `CsvMeasurementWriter` | Exact header and row text. Null values become empty fields. RFC 4180 quoting of commas, quotes, CR, and LF, in the notes and in the run id and step name. CRLF after every line. A non-UTC timestamp is converted to UTC. The same output under de-DE. Stream output starts with `run_id` (no BOM), encodes `é` as UTF-8, and leaves the stream open. |
| [ThresholdEvaluatorTests](Thresholds/ThresholdEvaluatorTests.cs) | `ThresholdEvaluator` and `HarnessThresholds.Default` | The defaults match the spec. Each of the six rules at its limit, 1 unit under, and 1 unit over (1 byte or 1 tick). Shared memory shrinking passes. Ejecting far below the baseline passes. Each missing reading fails exactly the rules that need it. An empty run fails every rule. A run over by one on every rule reports all six, in rule order. Exact message text. Custom thresholds are used. |
| [ByteUnitsTests](Units/ByteUnitsTests.cs) | `ByteUnits` | `BytesPerGb` is 1024^3. The default limits convert to exact byte counts. 0.1 GB rounds to the nearest byte. Half-byte ties round away from zero. Negative, NaN, infinite, and 2^63-byte inputs throw. `FormatGb` always shows three decimals, also under de-DE. |

## Conventions

- **Names**: `What_Condition_Expected`, separated by underscores. The first part is the method
  under test or the scenario, for example `Parse_NoDevices_ThrowsClearError` and
  `SharedMemoryShrinksOnLlmLoad_Passes`. Boundary theories are named `<Rule>_Boundary`.
- **Layout**: test folders and namespaces mirror the source project. `Thresholds/` here tests
  `Thresholds/` there, in the namespace `PromptToPixels.Harness.Tests.Thresholds`.
- **Comments**: every test class has a summary and an "Interview angle" remark that says what the
  class shows a reviewer. Every test has a comment that starts with "Proves" and says what it
  proves and why. See rule 4 in [CLAUDE.md](../../CLAUDE.md).
- **Boundary tests**: each inclusive limit is tested at offsets -1, 0, and +1 in the smallest unit,
  which is 1 byte or 1 tick. The expected limits are written as literals from the spec, not read
  from `HarnessThresholds`, so a wrong default can't pass by checking itself.
- **One change per test**: tests start from a passing baseline (the `AllGood` readings or
  `SampleRow()`) and change one field with `with`, so any failure comes from that field.
- **Exact assertions**: most tests compare whole strings, byte arrays, or exact numbers instead of
  checking that the output looks right.
- **Culture-sensitive tests**: two tests set `CurrentCulture` and `CurrentUICulture` to de-DE,
  where "," is the decimal separator. They restore both in a `finally` block so de-DE doesn't leak
  into other tests. They are `CsvMeasurementWriterTests.Write_UnderGermanCulture_KeepsDotDecimals`
  and `ByteUnitsTests.FormatGb_UnderGermanCulture_StillUsesDot`.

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
  - The project file copies `Fixtures\**` next to the test binary, and the tests read it from
    `AppContext.BaseDirectory`.
- Inline captured data: `GpuCounterInstanceNameTests` uses two real instance names and their
  "Dedicated Usage" values from the developer's machine. The LUIDs in them are test data only. A
  LUID changes across reboots, so the source project never hard-codes one.

## Toolchain

- `xunit.v3` 4.0.3 is the only package reference. It runs on Microsoft Testing Platform.
- `<OutputType>Exe</OutputType>`: xUnit v3 on Microsoft Testing Platform builds the test project as
  its own executable.
- [global.json](../../global.json) sets `"test": { "runner": "Microsoft.Testing.Platform" }`. That
  setting is what makes `dotnet test` use Microsoft Testing Platform instead of VSTest.
- No VSTest packages (`Microsoft.NET.Test.Sdk`, `xunit.runner.visualstudio`).
  [CLAUDE.md](../../CLAUDE.md) explains why.
- One project reference, to `PromptToPixels.Harness`.
- Targets `net10.0` with nullable reference types and implicit usings on.

## Not covered yet

These gaps exist today. Nothing in this list is tested.

- The fixture does not prove the parser tolerates the full real response shape, because fields
  were removed from it.
- `SystemStatsParser` paths with no test: a root that is not a JSON object, a `devices` value that
  is not an array, a device entry that is not an object, a missing device `name` or `vram_free`, a
  byte count too large for a `long`, and a null argument.
- `RunMetadata` has no tests. It is a plain record with no behavior.
- Every LUID in the tests has a zero high group, so formatting a non-zero high group is untested.
- Precision below one millisecond: `elapsed_ms` keeps up to three decimals and the timestamp keeps
  milliseconds, but no test uses a value finer than that.
- The null-argument checks in `CsvMeasurementWriter` and `ThresholdEvaluator`.
- Nothing runs against a live ComfyUI or real GPU counters, and there are no `Benchmark` tests.
