# PromptToPixels.Integrations

A class library for code that talks to or parses an external system. Today it parses ComfyUI's
`GET /system_stats` response and Windows "GPU Adapter Memory" counter instance names, and it holds
the byte and binary GB conversions those readings use. [PromptToPixels.Harness](../PromptToPixels.Harness/README.md)
references it. Its tests are in
[PromptToPixels.Integrations.Tests](../../tests/PromptToPixels.Integrations.Tests/README.md).

## Status

- Parses the JSON body of ComfyUI's `GET /system_stats` into versions and GPU devices. A response
  it can't use throws `FormatException` naming the bad field.
- Parses Windows "GPU Adapter Memory" counter instance names strictly, and sums counter readings
  per adapter.
- Converts between bytes and binary GB, and formats GB the same way on any machine.
- Does no I/O of its own: no HTTP and no counter reads. Every input arrives as a string or a number.

## What is in here

| Folder | Responsibility | Key types |
|---|---|---|
| `ComfyUi/` | Parse ComfyUI's `/system_stats` response | [SystemStatsParser](ComfyUi/SystemStatsParser.cs), [SystemStats](ComfyUi/SystemStats.cs), [GpuDevice](ComfyUi/GpuDevice.cs) |
| `Gpu/` | Parse GPU Adapter Memory counter instance names and sum readings per adapter | [GpuCounterInstanceName](Gpu/GpuCounterInstanceName.cs), [GpuLuid](Gpu/GpuLuid.cs) |
| `Units/` | Byte and binary GB conversion and formatting | [ByteUnits](Units/ByteUnits.cs) |

## How it works

**Memory is bytes.** Every memory value is a whole number of bytes in a `long`. GB shows up only
at the edges: `ByteUnits.FromGb` converts a GB value once, rounding to the nearest byte, and
`ByteUnits.FormatGb` shows bytes as GB with three decimals in the invariant culture. "GB" means
binary GB (1024^3 bytes), as Windows Task Manager shows it, because the harness limits came from
there.

**ComfyUI.** `SystemStatsParser.Parse` takes the response body as a string. It returns the ComfyUI
version, the PyTorch version with its ROCm or CUDA suffix, and at least one device with total and
free VRAM in bytes. A negative `vram_total` or `vram_free` is rejected with the field named, and 0
is allowed. Fields it doesn't use are ignored. `GpuDevice` also shows its VRAM in GB, for display
only.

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
| Parsers take strings, not HTTP responses or counter objects | They can be tested against a saved fixture, with no ComfyUI or GPU. | HTTP calls and counter reads must live somewhere else, and they don't exist yet. |
| `/system_stats` parsing is strict on what it needs and ignores the rest | A run with no GPU device or no version info would be meaningless, so it fails at the start with the field named. Extra fields in newer ComfyUI versions don't break it. | A response missing any required field is rejected outright, even if the rest could be used. |
| Negative VRAM is rejected in the parser, not in `GpuDevice` | The parser already rejects everything else it can't use, naming the JSON path, so a negative byte count fails the same way. `GpuDevice` stays a plain record. | A `GpuDevice` built directly in code, not parsed, can still hold a negative value. |
| Strict instance-name pattern | `[0-9]` instead of `\d`, `\z` instead of `$`, and exactly 8 hex digits per group, so GPU Engine names and other lookalikes can't be miscounted as adapter memory. | If Windows ever changes the format, every name is rejected until the pattern is updated. |
| `SumByLuid` throws on a bad name | Silently dropping a counter would under-report VRAM and could make a failing run pass. | One unexpected instance name stops the whole sum. |
| No LUID is hard-coded | A LUID changes across reboots and driver resets. | The adapter has to be picked at run time from live data, and that code doesn't exist yet. |
| `FromGb` rejects negative, non-finite, and too-large input | A bad limit is a configuration bug. Failing beats comparing against garbage or an undefined cast. | Callers must pass a sane value or handle `ArgumentOutOfRangeException`. |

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
[test project README](../../tests/PromptToPixels.Integrations.Tests/README.md). Toolchain rules are
in [CLAUDE.md](../../CLAUDE.md).

## Not built yet

Nothing in this list exists today.

- Calling ComfyUI's `/system_stats` over HTTP. The parser only takes a string.
- Reading the Windows GPU counters and system RAM. This project parses counter names and sums
  values, but reads nothing.
- Choosing which adapter (LUID) to read, at run time from live data.
- Loading and ejecting the LLM through LM Studio's CLI.
- Any caller besides the Harness.
