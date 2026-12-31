# PromptToPixels.Solution.Tests

Tests for rules that hold for the whole repository and not for one project: where reflection may
stand, which project may reference which, which terms no README uses, and how tests read the
database server's catalog. They read the repository's files as text, in place, and never change
them. The project references no other project, so it has no tie to any one of them. Every test is
deterministic and needs no server, no network, and no GPU. No test here is in the Benchmark
category.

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

Observed on 2026-12-30 on Windows: 94 tests, all passed, none skipped.

## What is covered

| Test class | Covers | Notable cases |
|---|---|---|
| [SolutionRootTests](SolutionRootTests.cs) | `SolutionRoot.Find`, the search for the repository root | The marker in the start folder and two levels up, null when no folder holds it, and one real search from the test output folder. |
| [SourceTextTests](SourceTextTests.cs) | `SourceText`, the line rules that the guards share | A comment after spaces or a tab is a comment line, and code with a comment at its end is not. Line numbers start at 1 and count empty lines. |
| [CatalogReadCheckTests](CatalogReads/CatalogReadCheckTests.cs) | `CatalogReadCheck`, and every C# file under `tests` | No test reads the server's catalog of databases without asking for one database by name, on the same line. A second scan shows that such reads are found. The filter counts only in its exact text. Files under `bin` and `obj` are left out. |
| [ReflectionCheckTests](Reflection/ReflectionCheckTests.cs) | `ReflectionCheck`, and every C# file under `src` and `tests` | Reflection stands only in the files that [KnownReflection](Reflection/KnownReflection.cs) lists, on exactly as many lines as it says. One sample for each text the check looks for, and the lines that only look like reflection. |
| [ProjectFileReferencesTests](References/ProjectFileReferencesTests.cs) | `ProjectFileReferences`, which reads a project file's XML | Paths with either separator, both lists sorted and apart, and an element without an `Include`. |
| [ReferenceCheckTests](References/ReferenceCheckTests.cs) | `ReferenceCheck`, on made-up projects | Each kind of difference gives its own sentence. A wiring file may name the adapter's namespace, and a file of the same name in a subfolder may not. |
| [ReferenceTableTests](References/ReferenceTableTests.cs) | [ReferenceTable](References/ReferenceTable.cs), the project files and the C# files under `src`, and the project file of this project | The project files hold exactly the references of their rows, and Domain holds no package. In the Api only `Program.cs` names the Data namespace in code. This project references no other. |
| [PatternWordCheckTests](Words/PatternWordCheckTests.cs) | `PatternWordCheck`, and every `README.md` outside `bin`, `obj`, and `.git` | No README holds one of the four terms that the last rule of the [project-readme skill](../../.claude/skills/project-readme/SKILL.md) puts off limits, in any letter case. |

## Conventions

- **Names**: `Member_Condition_Expected`, for example `Find_NoMarker_ReturnsNull`. A test that
  scans real files names what it scans first, for example `Readmes_PatternWords_AreAbsent`.
- **Layout**: each guard has a folder and a namespace of its own. What the guards share is in the
  project folder: the search for the root, the line rules, and `SourceFiles`, which reads the files.
- **The form of a guard**: a helper reads a text and never a file, so sample lines can test it. One
  test then scans the real files, and a control shows that the scan finds something, so a scan that
  reaches nothing cannot pass. The reflection guard needs no second test for that, because each
  listed file has to show its count.
- **Lists that a guard compares with**: `KnownReflection` and `ReferenceTable` are compared for
  equality, so they change in the same change as the code. A new entry, a higher count, a new row,
  or a new reference needs a decision of the user.
- **A guard does not report itself**: code here that needs a text that a scan of C# files looks for
  builds it from two parts. The samples of the reflection guard hold a tilde inside such a text, and
  the test takes it out. The word scan reads READMEs only, so its terms stand in one piece in the
  code, and this README names none of them.
- **Failure messages**: a path with forward slashes and line numbers, or a sentence that names the
  project and the reference. Never the text of a line.
- **Comments**: every test class has a summary and an "Interview angle" remark. Every test has a
  comment that says what it proves. See rule 4 in [CLAUDE.md](../../CLAUDE.md).
- **Special characters**: a tab, a carriage return, or a line feed is a `const char` built from its
  number, so no file holds an escape sequence for one.
- **Boundary tests**: a folder named `Cabinet` and a file named `bin.cs` are read, because only a
  whole folder name counts as build output. A `typeof` at the end of a line, with no closing
  parenthesis, is no hit.
- **Culture-sensitive tests**: none. Every text compare and sort names an ordinal comparison, and
  line numbers are written with the invariant culture.

## Fixtures

None. The sample lines and the project texts are literals in the test code, and the scans read the
files where they are.

## Toolchain

- `xunit.v3` 4.0.3 runs the tests, on Microsoft Testing Platform. It is the only package
  reference.
- No project reference, on purpose. The project file says why, and a test checks it.
- `<OutputType>Exe</OutputType>`: xUnit v3 on Microsoft Testing Platform builds the test project as
  its own executable.
- [global.json](../../global.json) sets `"test": { "runner": "Microsoft.Testing.Platform" }`.
- No VSTest packages (`Microsoft.NET.Test.Sdk`, `xunit.runner.visualstudio`).
  [CLAUDE.md](../../CLAUDE.md) explains why.
- Targets `net10.0` with nullable reference types and implicit usings on.

## Not covered yet

These gaps exist today. Nothing in this list is tested, except where it says so.

- Reflection that the text rule cannot see: `GetProperty` and `GetProperties`, a member reached
  through `GetType()` such as its `Name`, a text that a line end cuts in two, and a text on a line
  that starts as a comment.
- A use of reflection that replaces another one in a listed file. The count stays the same, so the
  guard passes.
- A reference that a shared props file adds. Only the project files are read.
- An `Include` that lists several projects with semicolons. Only the last one is read.
- The `Side` of a row in `ReferenceTable`. It is there for the reader, and no test compares it.
- A type of the adapter that a host file reaches without the full namespace: through a name that
  starts at the shared part, such as `Data.Jobs`, through a `global using` in the wiring file, or
  through a `Using` item in the project file.
- A longer namespace that starts with the adapter's namespace. The host scan reports it too, though
  it may belong to another project.
- A pattern term that a line end cuts in two. One test shows that it is not found.
- The label "DDD", which the same rule of the skill puts off limits. The word scan does not look
  for it.
- `CatalogReadCheckTests` reads source text, so a query whose catalog name is built from pieces at
  run time passes it.
- The form of the guards' failure messages.
- `SourceFiles.Read` by itself. The controls show only that each scan reaches files.
- `SolutionRoot.Find` with an empty start folder, a relative one, or one that ends in a separator.
  It checks no argument.
