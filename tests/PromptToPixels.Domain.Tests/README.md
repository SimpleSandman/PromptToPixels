# PromptToPixels.Domain.Tests

Unit tests for [PromptToPixels.Domain](../../src/PromptToPixels.Domain/README.md). Every test is
deterministic and runs in process, with no clock, file, network, GPU, or other system. They use
only the public members of the code under test: the job, the request rules, and the processing
types. No test here is in the Benchmark category. The tests of `JobProcessor` itself are in
[PromptToPixels.Api.Tests](../PromptToPixels.Api.Tests/README.md), because they run it on the real
job repository.

## How to run

From the repository root, the everyday run of every test project:

```shell
dotnet test --filter-not-trait "Category=Benchmark" --max-parallel-test-modules 1
```

Only this project:

```shell
dotnet test --project tests/PromptToPixels.Domain.Tests/PromptToPixels.Domain.Tests.csproj --filter-not-trait "Category=Benchmark"
```

The `Benchmark` category is for tests that load and unload models on the real GPU. This project
has none, so the filter leaves its count unchanged, and the command stays the same as for the other
projects. The filter syntax and the Benchmark guard are described in the
[Harness.Tests README](../PromptToPixels.Harness.Tests/README.md#how-to-run).

Observed on 2026-12-11 on Windows: 345 tests, all passed, none skipped.

## What is covered

| Test class | Covers | Notable cases |
|---|---|---|
| [JobCreateTests](Jobs/JobCreateTests.cs) | `Job.Create` | The values of a new job and no entries. A time at +02:00 is stored at offset zero. The id has version 7, and its first 12 hex digits are the creation time in Unix milliseconds. Two jobs from the same values get different ids. Three pending stages with sequences 1 to 3. A null original prompt or workflow name, and seeds of -1 and `long.MinValue`, each throw naming the parameter. Seeds of 0 and `long.MaxValue`, an empty or 5,000 character prompt, and an unknown workflow name are accepted. One millisecond before the Unix epoch throws naming `createdAt`, and the epoch itself is accepted. |
| [StageAttemptLimitsTests](Jobs/StageAttemptLimitsTests.cs) | `StageAttemptLimits` | Each constant is 2, written as a literal, and `For` returns it. An undefined stage type throws naming `stage`. |
| [JobNextStageTests](Jobs/JobNextStageTests.cs) | `Job.NextStage` | Refine on a new job, Generate after Refine succeeded or was skipped, Refine again after one failure, and Caption after Generate. Null while Refine or Generate runs, and on rebuilt Succeeded, Failed, and Cancelled jobs with every stage pending. |
| [JobStartStageTests](Jobs/JobStartStageTests.cs) | `Job.StartStage` | The first start moves the stage and the job, with two entries, the stage's first. A later start adds one entry. A second attempt counts 2, replaces the start time, and keeps the last error. Six refused starts change nothing. |
| [JobSucceedStageTests](Jobs/JobSucceedStageTests.cs) | `Job.SucceedStage` | Refine succeeds while the job stays running. The last stage's success ends the job at the same time. Four refused successes change nothing. |
| [JobFailStageTests](Jobs/JobFailStageTests.cs) | `Job.FailStage` | A first failure of each stage sends it back to pending. A second failure fails Generate and the job, skips Refine, and skips Caption, which ends the job as Succeeded. A second error text replaces the first and never reaches a message. A stage that is not running, and a null, empty, or blank error naming `error`, change nothing. A rebuilt stage started past its limit has no attempts left. |
| [JobFlagStageTests](Jobs/JobFlagStageTests.cs) | `Job.FlagStage` | A flag on the first or the second attempt fails Refine and the job, with the literal reason name as both messages, and keeps the count and the last error. After a flag nothing is next and Generate cannot start. A running Generate or Caption, and a Refine that is not running, are refused. |
| [JobSkipStageTests](Jobs/JobSkipStageTests.cs) | `Job.SkipStage` | Refine skipped on a new job has no start time and gives two entries. Caption skipped last ends the job as Succeeded. Refine skipped after one failure keeps that attempt's count, error, and start time. Generate as the next stage, and four stages that are not next, are refused. |
| [JobTerminalTests](Jobs/JobTerminalTests.cs) | Terminal jobs | Each of the five methods on each of Succeeded, Failed, and Cancelled throws and changes nothing. The jobs are rebuilt so that only the status can refuse the call. |
| [JobTimeTests](Jobs/JobTimeTests.cs) | Stored offsets | Each method called with a time at +02:00 stores that instant at offset zero on the stage, the job, and the entries, and the count of such times (3 or 4) is exact. |
| [JobTimePrecisionTests](Jobs/JobTimePrecisionTests.cs) | Times in whole microseconds | `Create` with ticks that end in 1, 5, or 9 cuts the digit and never rounds up. A time in whole microseconds is kept. A time at +02:00 with a seventh digit is stored at offset zero, cut. Each of the five stage methods cuts every time it stores, on the stage, on the job, and on its entries, and the count of those times (3 or 4) is exact. `Restore` cuts all four times of a snapshot. |
| [JobRestoreTests](Jobs/JobRestoreTests.cs) | `Job.Restore` | A null snapshot. Every job value and every stage value comes back. Stages listed out of order come back in order with their own values. Times at +02:00 come back at offset zero. No entries. Clearing the passed list changes nothing. A succeeded job with a pending stage loads. Fourteen shape violations each throw exactly `ArgumentException` naming `snapshot`. A reason on a failed stage loads. A rebuilt job starts Generate, and fails on its last attempt. |
| [JobMarkSavedTests](Jobs/JobMarkSavedTests.cs) | `Job.MarkSaved` | It sets the token and empties the list and changes nothing else. It replaces a rebuilt job's token. Later entries are kept in order. No other method changes the token. |
| [ConcurrencyTokenTests](Jobs/ConcurrencyTokenTests.cs) | `ConcurrencyToken` | Equal values are equal by `Equals` and `==` and hash alike. Different values are not equal. |
| [JobConcurrencyExceptionTests](Jobs/JobConcurrencyExceptionTests.cs) | `JobConcurrencyException` | The job id and the inner exception it was built with come back. The type is sealed and derives directly from `Exception`. |
| [JobSurfaceTests](Jobs/JobSurfaceTests.cs) | The public surface of `Job` and `JobStage` | No public setter, no public constructor, no public `JobStage` method besides its getters, both lists are `ReadOnlyCollection<T>`, and the declared public members match a list written out by hand. |
| [JobWholeRunTests](Jobs/JobWholeRunTests.cs) | Whole runs | Every stage succeeds: eight entries. Retries and skips: 11 entries and attempt counts 2, 2, and 0. Generate fails twice: eight entries, Caption never started, and nothing next. |
| [JobCaptureTests](Jobs/JobCaptureTests.cs) | `JobCapture`, the test helper in PromptToPixels.TestSupport | Two captures of one job are equal and hash alike. Two jobs that differ only in the Caption stage's last error are not equal. A copy whose creation time shows the same instant at +02:00 is not equal. |
| [JobRequestLimitsTests](Requests/JobRequestLimitsTests.cs) | `JobRequestLimits` | The prompt limit 2000, the smallest seed 0, and the largest seed 9223372036854775807, each written as a literal. |
| [WorkflowNamesTests](Requests/WorkflowNamesTests.cs) | `WorkflowNames` | `text-to-image` is the default and the only entry, and the list is a `ReadOnlyCollection<string>`. |
| [RatingTagsTests](Requests/RatingTagsTests.cs) | `RatingTags` | The four literal names, the entries of each list in order, and each list a `ReadOnlyCollection<string>`. |
| [RequestValidationFailureTests](Requests/RequestValidationFailureTests.cs) | `RequestValidationFailure`, `RequestField`, `RequestRule` | The same field and rule are equal and hash alike. A different field or a different rule is not equal. The member names of both enums, in order. |
| [RatingTagScannerTests](Requests/RatingTagScannerTests.cs) | `RatingTagScanner.Find` | Null arguments, and null, empty, or blank list entries, each naming the parameter. Whole tags cut by commas, line breaks, braces, and pipes, and five characters that do not cut. Parentheses, escaped parentheses, and weights removed in any mix and depth, and ten pieces that are not removed or are not a weight. A word found beside characters that are not letters or digits, and not inside a longer run. The order of the result, each entry once, in the lists' own spelling. Short pieces that reduce to nothing match nothing and do not throw. |
| [JobRequestValidatorTests](Requests/JobRequestValidatorTests.cs) | `JobRequestValidator.Validate` | Valid requests with and without a seed and a name. Blank prompts, 3,000 spaces among them, are only missing. The limit on both sides, in `Char` values and before trimming. Code zero at the start, inside, at the end, and alone. Tags refused and `safe` allowed. Seeds -1, `long.MinValue`, 0, and `long.MaxValue`. Exact workflow names, and the allowed list as an input. A null allowed list throws. Every failure in one call, in order, with the tag scan skipped for a prompt that is too long. |
| [StageRunRequestTests](Processing/StageRunRequestTests.cs) | `StageRunRequest` | Two requests with the same six values are equal and hash alike. A request that differs in any one of the six members is not equal. |
| [StageOutcomeTests](Processing/StageOutcomeTests.cs) | `StageFailed`, `StageFlagged` | The error text is kept with its outer white space. A null error, and an empty, one-space, or tab and line-break error, each throw exactly the right exception naming `Error`, also through `with`. Each reason is kept, and -1 and 2 throw `ArgumentOutOfRangeException` naming `Reason`, also through `with`. |
| [StageErrorTextTests](Processing/StageErrorTextTests.cs) | `StageErrorText.Clean` and its constants | Null and blank texts give the fixed text. An ordinary text and one of exactly 1,000 characters come back unchanged. 1,001 characters give the first 1,000. A pair across the cut is dropped whole, and a pair that ends at the cut is kept. Code zero becomes `?` once, several times, and in a text of nothing else. 1,000 spaces and a letter give the fixed text. The limit and the fixed text as literals. |

## Conventions

- **Names**: `Member_Condition_Expected`, for example `StartStage_FirstStart_RunsRefineAndJob`.
  Tests that cover all five stage methods start with `EveryMethod_`, and the whole runs with
  `WholeRun_`.
- **Layout**: `Jobs/` here tests `Jobs/` in the source project, in the namespace
  `PromptToPixels.Domain.Tests.Jobs`. `Requests/` here tests `Requests/`, in the namespace
  `PromptToPixels.Domain.Tests.Requests`. `Processing/` here tests `Processing/`, in the namespace
  `PromptToPixels.Domain.Tests.Processing`. The job helpers `JobTestData`, `JobScenario`, and
  `JobCapture` live in [PromptToPixels.TestSupport](../PromptToPixels.TestSupport/README.md), in
  the namespace `PromptToPixels.TestSupport.Jobs`. The request tests declare their own ordinary
  request and do not use them. The processing tests take their values from `JobTestData`.
- **Comments**: every test class has a summary and an "Interview angle" remark. Every test has a
  comment that starts with "Proves". See rule 4 in [CLAUDE.md](../../CLAUDE.md).
- **Fixed times**: [JobTestData](../PromptToPixels.TestSupport/Jobs/JobTestData.cs) creates every job at 2026-11-26T12:00:00Z,
  and `At(n)` is n seconds later. Outside the whole runs, arrangements use `At(1)` to `At(7)` and
  the call under test uses `At(10)` or later, so a time taken from the wrong call fails. The whole
  runs write their own clock times. `JobTimePrecisionTests` adds tick counts, written as literals,
  to these times. No test reads a clock.
- **Named states**: [JobScenario](../PromptToPixels.TestSupport/Jobs/JobScenario.cs) names a starting state, and
  `JobTestData.Arrange` builds it through the job's own methods. A rebuilt job (`StoredJob` and
  `StoredStage`) is used only where the methods cannot reach the state, such as a terminal job
  with a running stage, or where `Restore` itself is tested.
- **"Changes nothing"**: [JobCapture](../PromptToPixels.TestSupport/Jobs/JobCapture.cs) captures every public value of a job (its
  own values, the eight values of each stage, the token, and each entry) as one record. Times are
  kept as round-trip text, and the two lists compare item by item. Every refused call is checked
  with one `Assert.Equal` between a capture before and a capture after.
  [JobCaptureTests](Jobs/JobCaptureTests.cs) shows that the capture tells two jobs apart, because a
  comparison that always answered equal would let every such check pass.
- **Exact entries**: every test of a call that succeeds compares the entries that call added
  (`JobTestData.Added`) with a list of expected records, so the type, stage, from, to, time, and
  message are all checked. Offsets are checked separately, in `JobTimeTests` and with round-trip
  text, and the cut below a microsecond in `JobTimePrecisionTests`.
- **Case selection by name**: a theory that needs different code per row picks it with a switch on
  a name, and an unknown name throws, so a typo in a row can't pass without testing anything.
- **Special characters**: a row whose text holds a control character, a character outside ASCII,
  or half of a surrogate pair, or whose text is built by code (such as 2,000 letters), is picked
  by a case name and built inside the test. Each such character is a `const char` built from its
  number with a cast, such as `(char)0xFF0C`, so every source file stays ASCII. Rows with a
  backslash are verbatim strings.
- **Whole lists**: every `Find` test compares the whole result list, and every `Validate` test the
  whole failure list, in order, with a literal array. A row that expects one failure also shows
  that no other is reported, and an empty expected array shows that the result is not null.
  Where a row expects either nothing or one known failure, a `bool` in the row picks between them.
- **Boundary tests**: each limit is tested on both sides: a seed of -1 and 0, the Unix epoch and
  one millisecond before it, and a prompt of 2,000 and 2,001 `Char` values.
- **Literal expectations**: expected values, messages, and the attempt limit are written as
  literals, not read from the code under test.
- **Culture-sensitive tests**: none. The messages are built with the invariant culture, and every
  text compare in the request rules names an ordinal comparison. Both are checked by reading the
  code.

## Fixtures

None. Every value is written in the tests or in
[JobTestData](../PromptToPixels.TestSupport/Jobs/JobTestData.cs). The test data
is an ordinary prompt, the workflow name `text-to-image`, and error texts such as
`simulated failure`. The request tests add ordinary words such as portrait, violinist, and
lighthouse, and the rating tag names `sensitive`, `nsfw`, and `explicit`, which the check must
refuse, and `safe`, which it must allow.

## Toolchain

- `xunit.v3` 4.0.3 runs the tests, on Microsoft Testing Platform. It is the only package
  reference.
- `<OutputType>Exe</OutputType>`: xUnit v3 on Microsoft Testing Platform builds the test project as
  its own executable.
- [global.json](../../global.json) sets `"test": { "runner": "Microsoft.Testing.Platform" }`.
- No VSTest packages (`Microsoft.NET.Test.Sdk`, `xunit.runner.visualstudio`).
  [CLAUDE.md](../../CLAUDE.md) explains why.
- Two project references: `PromptToPixels.Domain`, and
  [PromptToPixels.TestSupport](../PromptToPixels.TestSupport/README.md) for the job helpers. There
  is no `InternalsVisibleTo`, so the tests see only the public surface of the Domain project.
- Targets `net10.0` with nullable reference types and implicit usings on.

## Not covered yet

These gaps exist today. Nothing in this list is tested.

- That the job reads no clock, creates no random value of its own, and compares no two times is
  checked by reading the code.
- That `ConcurrencyToken` declares no operator of its own is checked by reading the code.
- That the id is made from the creation time after the cut. The id holds the creation time in
  Unix milliseconds, which a cut below a microsecond never changes, so no test can tell the two
  apart.
- The message of `JobConcurrencyException`. Its tests pin the job id, the inner exception, and the
  type only.
- A stage type or reason outside its enum passed to a `Job` method. The code refuses an undefined
  stage type with `InvalidOperationException` and does not check the reason.
- Which check wins when several inputs are bad at once.
- The text of exception messages. Tests pin the exception type and `ParamName` only.
- States that only `Restore` can produce beyond the ones listed above, such as a queued job with a
  running stage, or a skip that moves a queued job to Running and then to Succeeded in one call.
- Messages under another culture.
- That `RatingTagScanner` and `JobRequestValidator` are pure, reading no clock, file, or
  environment variable and changing no argument, is checked by reading the code.
- Which check wins when several arguments of `Find` are bad, and the order of the argument checks
  in `Find`.
- A list passed to `Find` that holds the same entry twice.
- Line separators other than carriage return and line feed.
- Letters outside ASCII that look like the letters of a tag.
- Unpaired surrogates.
- An allowed workflow list that holds null.
- That the results of `Find` and `Validate` cannot be cast back and changed.
