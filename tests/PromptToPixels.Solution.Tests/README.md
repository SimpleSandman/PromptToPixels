# PromptToPixels.Solution.Tests

Tests for rules that hold for the whole repository and not for one project. They read the
repository's files as text, in place, and never change them. The project references no other
project, so it has no tie to any one of them. Every test is deterministic and needs no server, no
network, and no GPU. No test here is in the Benchmark category.

## How to run

From the repository root, the everyday run of every test project:

```shell
dotnet test --filter-not-trait "Category=Benchmark"
```

Only this project:

```shell
dotnet test --project tests/PromptToPixels.Solution.Tests/PromptToPixels.Solution.Tests.csproj --filter-not-trait "Category=Benchmark"
```

The `Benchmark` category is for tests that load and unload models on the real GPU. This project
has none, so the filter leaves its count unchanged. The filter syntax and the Benchmark guard are
described in the [Harness.Tests README](../PromptToPixels.Harness.Tests/README.md#how-to-run).

The tests find the repository by walking up from the test output folder to `PromptToPixels.slnx`,
so they have to run from a build inside the repository.

Observed on 2026-12-30 on Windows: 21 tests, all passed, none skipped.

## What is covered

| Test class | Covers | Notable cases |
|---|---|---|
| [SolutionRootTests](SolutionRootTests.cs) | `SolutionRoot.Find`, the search for the repository root | The marker in the start folder and two levels up, null when no folder holds it, and one real search from the test output folder. |
| [CatalogReadCheckTests](CatalogReads/CatalogReadCheckTests.cs) | `CatalogReadCheck`, and every C# file under `tests` | No test reads the server's catalog of databases without asking for one database by name, on the same line. A second scan shows that such reads are found. The filter counts only in its exact text. Files under `bin` and `obj` are left out. |

## Conventions

- **Names**: `Member_Condition_Expected`, for example `Find_NoMarker_ReturnsNull`. A test that
  scans real files names what it scans first, for example `TestSources_CatalogReads_AreFound`.
- **Layout**: each guard has a folder and a namespace of its own. The search for the root is in the
  project folder.
- **The form of a guard**: a helper reads a text and never a file, so sample lines can test it. One
  test then scans the real files, and a control shows that the scan finds something, so a scan that
  reaches nothing cannot pass.
- **A guard does not report itself**: a file here that needs a text the guard looks for builds it
  from two parts.
- **Failure messages**: a path from the repository root with forward slashes, a colon, and a line
  number. Never the text of a line.
- **Comments**: every test class has a summary and an "Interview angle" remark. Every test has a
  comment that starts with "Proves". See rule 4 in [CLAUDE.md](../../CLAUDE.md).
- **Special characters**: a carriage return or a line feed is a `const char` built from its number,
  so no file holds an escape sequence for one.
- **Boundary tests**: a folder named `Cabinet` and a file named `bin.cs` are read, because only a
  whole folder name counts as build output.
- **Culture-sensitive tests**: none. Every text compare and sort names an ordinal comparison, and
  line numbers are written with the invariant culture.

## Fixtures

None. The sample lines are literals in the test code, and the scans read the committed files where
they are.

## Toolchain

- `xunit.v3` 4.0.3 runs the tests, on Microsoft Testing Platform. It is the only package
  reference.
- No project reference, on purpose. The project file says why.
- `<OutputType>Exe</OutputType>`: xUnit v3 on Microsoft Testing Platform builds the test project as
  its own executable.
- [global.json](../../global.json) sets `"test": { "runner": "Microsoft.Testing.Platform" }`.
- No VSTest packages (`Microsoft.NET.Test.Sdk`, `xunit.runner.visualstudio`).
  [CLAUDE.md](../../CLAUDE.md) explains why.
- Targets `net10.0` with nullable reference types and implicit usings on.

## Not covered yet

These gaps exist today. Nothing in this list is tested.

- `CatalogReadCheckTests` reads source text, so a query whose catalog name is built from pieces at
  run time passes it.
- The form of the guard's failure message: each hit as the path from the repository root with
  forward slashes, a colon, and the line number, one hit on a line, and no source text.
- `SolutionRoot.Find` with an empty start folder, a relative one, or one that ends in a separator.
  It checks no argument.
