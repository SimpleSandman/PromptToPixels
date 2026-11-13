# PromptToPixels.Harness.Tests

Unit tests for [PromptToPixels.Harness](../../src/PromptToPixels.Harness/README.md). Every test is
deterministic and runs in process. None needs a GPU, ComfyUI, or a network. The only files tests
read are the fixtures in `Fixtures/`, which the build copies next to the test binary.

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
| [SystemStatsParserTests](ComfyUi/SystemStatsParserTests.cs) | `SystemStatsParser` and the `GpuDevice` GB helpers | Both fixtures parse to exact byte values. The full fixture with every unread field removed parses to the same result, so unread fields are ignored. GB helpers divide by 1024^3 (the fixture's total VRAM is 15.921875 GB). Missing, null, and empty `devices` all fail. A root that is not an object, a `devices` value that is not an array, and a device entry that is not an object each fail with their own message, and the entry's index is named. A missing or wrongly typed field is named in the error, including a missing `name`, `vram_total`, or `vram_free`, a fractional `vram_total`, and a `vram_total` of `long.MaxValue` + 1. `long.MaxValue` itself parses. A null argument is an `ArgumentNullException`. Invalid JSON becomes a `FormatException` with the `JsonException` inside. |
| [GpuCounterInstanceNameTests](Gpu/GpuCounterInstanceNameTests.cs) | `GpuCounterInstanceName` (`Parse`, `TryParse`, `SumByLuid`) and `GpuLuid.ToString` | Real captured names. Uppercase hex. A synthetic non-zero high group with the top bit set (`0x8000abcd`) is read into `High` and formats back. Near-miss names such as a GPU Engine counter name, a trailing newline, a leading space, an Arabic-Indic digit, 7 hex digits, and a negative index. A phys index past `int.MaxValue` is a `FormatException`, not an `OverflowException`, and `int.MaxValue` itself parses. Sums add the `phys` instances of one LUID and keep adapters apart. A bad name makes the sum throw. |
| [CsvMeasurementWriterTests](Measurements/CsvMeasurementWriterTests.cs) | `CsvMeasurementWriter` | Exact header and row text. Null values become empty fields. RFC 4180 quoting of commas, quotes, CR, and LF, in the notes and in the run id and step name. CRLF after every line. A non-UTC timestamp is converted to UTC. The same output under de-DE. Stream output starts with `run_id` (no BOM), encodes `é` as UTF-8, and leaves the stream open. `elapsed_ms` rounds to the nearest microsecond: 4 ticks prints `0` and 6 ticks prints `0.001`. Exact ties are not pinned. The timestamp is truncated to the millisecond, so the last instant of a day stays on that day. Null arguments throw `ArgumentNullException` with the parameter name, and null rows throw before anything is written. |
| [ThresholdEvaluatorTests](Thresholds/ThresholdEvaluatorTests.cs) | `ThresholdEvaluator` and `HarnessThresholds.Default` | The defaults match the spec. Each of the six rules at its limit, 1 unit under, and 1 unit over (1 byte or 1 tick). Shared memory shrinking passes. Ejecting far below the baseline passes. Each missing reading fails exactly the rules that need it. An empty run fails every rule. A run over by one on every rule reports all six, in rule order. Exact message text. Custom thresholds are used. Null readings or thresholds throw `ArgumentNullException`. |
| [ByteUnitsTests](Units/ByteUnitsTests.cs) | `ByteUnits` | `BytesPerGb` is 1024^3. The default limits convert to exact byte counts. 0.1 GB rounds to the nearest byte. Half-byte ties round away from zero. Negative, NaN, infinite, and 2^63-byte inputs throw. `FormatGb` always shows three decimals, also under de-DE. |
| [FixturePrivacyTests](FixturePrivacyTests.cs) | Every file in `Fixtures/` | No fixture contains a user profile path other than `C:\Users\example\`, on any drive, in JSON-escaped, plain, or forward-slash form, in any letter case. The detector is checked against known paths that use the placeholder name `someone`, so a broken pattern can't pass by finding nothing. A failure names the file, never the username. |

## Conventions

- **Names**: PascalCase segments joined by underscores. Most names are
  `Member_Condition_Expected`, for example `Parse_NoDevices_ThrowsClearError`. The variations in use:
  - A segment is left out when it adds nothing. `Parse_MultiDigitPhys` has no expected result, and
    `ToGb_UsesBinaryUnits` has no condition.
  - The first segment can be a type and then a member: `Luid_ToString_IsLowercaseWindowsFormat`
    and `GpuDevice_GbHelpers_DivideBy1024Cubed`.
  - `ThresholdEvaluatorTests` leaves out the method because every test calls `Evaluate`, as in
    `SharedMemoryShrinksOnLlmLoad_Passes`. `FixtureFiles_HaveNoUserFolderOtherThanExample` in
    `FixturePrivacyTests` also names a scenario, not a member.
  - Boundary theories are named `<Rule>_Boundary`.
  - A test that checks both `TryParse` and `Parse` names both results:
    `MalformedName_TryParseFalse_ParseThrowsFormatException`.
- **Layout**: test folders and namespaces mirror the source project. `Thresholds/` here tests
  `Thresholds/` there, in the namespace `PromptToPixels.Harness.Tests.Thresholds`.
  `FixturePrivacyTests` sits at the project root because it checks the fixtures, not a source type.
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
- The project file copies `Fixtures\**` next to the test binary, and the tests read the fixtures
  from `AppContext.BaseDirectory`. `FixturePrivacyTests` scans every one of them for user profile
  paths.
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

- `RunMetadata` has no tests. It is a plain record with no behavior.
- Nothing runs against a live ComfyUI or real GPU counters, and there are no `Benchmark` tests.
