# PromptToPixels.TestSupport

A helper library for tests. It holds the job test helpers that a test project can share: fixed
values and builders for the Domain job, named starting states, and a capture of every public value
of a job that compares by content. It holds no test of its own. Its users are
[PromptToPixels.Domain.Tests](../PromptToPixels.Domain.Tests/README.md),
[PromptToPixels.Data.Tests](../PromptToPixels.Data.Tests/README.md), and
[PromptToPixels.Api.Tests](../PromptToPixels.Api.Tests/README.md).

## Status

- `JobTestData` gives one ordinary request, fixed times, jobs in named states built through the
  job's own methods, stored snapshots for `Job.Restore`, and the entries a call added.
- `JobScenario` names the twelve starting states that `JobTestData.Arrange` builds, among them a
  succeeded job, a job whose Generate stage failed twice, two jobs flagged out of scope, and a
  Refine stage that failed once and was then skipped.
- `JobCapture` records every public value of a job as one value that compares by content.

## What is in here

| Folder | Responsibility | Key types |
|---|---|---|
| `Jobs/` | Test values, named states, and the capture of a Domain job | [JobTestData](Jobs/JobTestData.cs), [JobScenario](Jobs/JobScenario.cs), [JobCapture](Jobs/JobCapture.cs) |

## How it works

**Fixed values.** Every job built here has the prompt `a lighthouse on a cliff at sunset`, the seed
1234567, the workflow name `text-to-image`, and the creation time 2026-11-26T12:00:00Z. `At(n)` is
n seconds later. No helper reads a clock, so every expected time in a test is exact.

**Named states.** `Arrange` starts from a new job and moves it into a `JobScenario` state through
the job's own methods, so a test starts only from a state the rules can reach. A scenario it does
not know throws. `StoredJob` and `StoredStage` build snapshots for `Job.Restore`, which is the one
way to start from a state the methods cannot reach.

**The capture.** `JobCapture.Of` copies the job's own values, the eight values of each stage, the
token, and each pending entry into one record. Times are kept as round-trip text, so two captures
are equal only when the instant and the offset match. The two lists compare item by item, so the
record equality the compiler makes covers every value.

**Where the helpers are tested.** [JobCaptureTests](../PromptToPixels.Domain.Tests/Jobs/JobCaptureTests.cs)
in PromptToPixels.Domain.Tests shows that the capture tells two jobs apart. `JobTestData` and
`JobScenario` have no test of their own. Every job test in PromptToPixels.Domain.Tests uses them,
and the repository tests in PromptToPixels.Data.Tests build their jobs with them and compare a
stored job with a loaded one through `JobCapture`. In PromptToPixels.Api.Tests, `JobResponseMapperTests`
maps every scenario and checks its body, and the HTTP tests store scenario jobs through the API
host's repository.

## Design decisions

| Decision | Reason | Tradeoff |
|---|---|---|
| The helpers live in a library of their own | More than one test project can use one copy of them. | One more project in the solution, and its types have to be public. |
| Every type is public | A test project uses them from its own assembly. | Nothing in the library is hidden from the projects that use it. |
| No test package and no `OutputType` | The library holds no tests, so it builds as a plain class library like the library projects under `src/`. | Its helpers are tested in a project that uses them, not here. |
| The only reference is `PromptToPixels.Domain` | The helpers build and read Domain jobs only. | A helper for another project's types needs a new reference. |

## Dependencies

- Project references: `PromptToPixels.Domain`, whose job, stages, entries, and snapshots the
  helpers build and read.
- NuGet packages: none.
- Targets `net10.0` with nullable reference types and implicit usings on. The SDK is pinned in
  [global.json](../../global.json).

## Build and test

From the repository root:

```shell
dotnet build
dotnet test --filter-not-trait "Category=Benchmark" --max-parallel-test-modules 1
```

The second command runs the tests of the projects that use this library. This library has no
tests of its own. Toolchain rules are in [CLAUDE.md](../../CLAUDE.md).

## Not built yet

Nothing in this list exists today.

- Tests of `JobTestData` and `JobScenario` themselves.
