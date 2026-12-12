# PromptToPixels.Domain

The domain model of a generation job: one `Job` with three stages (Refine, Generate, Caption), the
rules that move it from Queued to a final status, the status changes it records, and the way a
stored job becomes an object again. It also holds the rules that say whether a request for a job
is acceptable, the port through which a job is stored, and `JobProcessor`, which moves a stored
job through its stages with a stage runner. It is plain C# with no project reference and no
package. Its callers are its tests in
[PromptToPixels.Domain.Tests](../../tests/PromptToPixels.Domain.Tests/README.md),
[PromptToPixels.Data](../PromptToPixels.Data/README.md), whose job repository implements the port,
and [PromptToPixels.Api](../PromptToPixels.Api/README.md), which validates requests and creates jobs.
The API stores and loads jobs through that repository. The processor's only caller is its tests in
[PromptToPixels.Api.Tests](../../tests/PromptToPixels.Api.Tests/README.md), which drive it with a
scripted fake runner. Nothing else calls it.

## Status

- `Job.Create` makes a queued job with three pending stages and a version 7 id built from the
  creation time.
- Five methods move a job: `StartStage`, `SucceedStage`, `FailStage`, `FlagStage`, and
  `SkipStage`. Each checks everything before it changes anything, so a refused call leaves the job
  exactly as it was.
- Each stage may make at most 2 attempts (`StageAttemptLimits`). A failure with attempts left runs
  the stage again. With none left, Generate fails the job, and Refine or Caption is skipped.
- A flag on Refine fails the stage and the job at once, with the reason, and is never retried.
- Every status change of the job or of a stage adds one entry to `PendingEvents`. `MarkSaved`
  stores a new `ConcurrencyToken` and empties that list.
- `Job.Restore` rebuilds a job from a `JobSnapshot` and checks shape only.
- Every time a job takes is kept at offset zero and in whole microseconds. The digits below a
  microsecond are cut, never rounded.
- `IJobRepository` is the port that adds, loads, and saves a job, and `JobConcurrencyException`
  reports a save that lost a race. The implementation lives in PromptToPixels.Data.
- `Cancelled` exists as a status value only. No method sets it.
- `JobRequestValidator.Validate` checks the prompt, the seed, and the workflow name of a request
  and returns every failure at once, each a field and a rule. It never throws for those three
  values.
- `RatingTagScanner.Find` finds rating tags in a text, as whole tags between separators and as
  words anywhere.
- `JobProcessor.ProcessAsync` loads a stored job once and runs its stages through an
  `IStageRunner`, one attempt at a time, with a save after each start and each outcome. It answers
  one of four `JobProcessingResult` values: `Finished`, `NotFound`, `AlreadyFinished`, or
  `NothingToStart`.
- A runner gets a `StageRunRequest` of plain values and answers `StageSucceeded`, `StageFailed`
  with an error text, or `StageFlagged` with a reason.
- `StageErrorText.Clean` replaces the character with code zero and cuts an error text to 1,000
  characters before the job stores it.
- Nothing hosts the processor, so a job created over HTTP stays queued.

## What is in here

| Folder | Responsibility | Key types |
|---|---|---|
| `Jobs/` | The job aggregate, its stages, its statuses, the changes it records, the snapshots it is rebuilt from, and the port that stores it | [Job](Jobs/Job.cs), [JobStage](Jobs/JobStage.cs), [StageAttemptLimits](Jobs/StageAttemptLimits.cs), [JobEvent](Jobs/JobEvent.cs), [JobStatusChanged](Jobs/JobStatusChanged.cs), [StageStatusChanged](Jobs/StageStatusChanged.cs), [JobSnapshot](Jobs/JobSnapshot.cs), [StageSnapshot](Jobs/StageSnapshot.cs), [ConcurrencyToken](Jobs/ConcurrencyToken.cs), [IJobRepository](Jobs/IJobRepository.cs), [JobConcurrencyException](Jobs/JobConcurrencyException.cs), and the enums [JobStatus](Jobs/JobStatus.cs), [StageStatus](Jobs/StageStatus.cs), [StageType](Jobs/StageType.cs), [OutOfScopeReason](Jobs/OutOfScopeReason.cs) |
| `Requests/` | The rules that say whether a request for a job is acceptable, and the rating tag scan they use | [JobRequestValidator](Requests/JobRequestValidator.cs), [RatingTagScanner](Requests/RatingTagScanner.cs), [RatingTags](Requests/RatingTags.cs), [WorkflowNames](Requests/WorkflowNames.cs), [JobRequestLimits](Requests/JobRequestLimits.cs), [RequestValidationFailure](Requests/RequestValidationFailure.cs), and the enums [RequestField](Requests/RequestField.cs), [RequestRule](Requests/RequestRule.cs) |
| `Processing/` | Moving a stored job through its stages: the processor, the runner port, its request and outcomes, and the cleaning of error texts | [JobProcessor](Processing/JobProcessor.cs), [IStageRunner](Processing/IStageRunner.cs), [StageRunRequest](Processing/StageRunRequest.cs), [StageOutcome](Processing/StageOutcome.cs), [StageSucceeded](Processing/StageSucceeded.cs), [StageFailed](Processing/StageFailed.cs), [StageFlagged](Processing/StageFlagged.cs), [StageErrorText](Processing/StageErrorText.cs), and the enum [JobProcessingResult](Processing/JobProcessingResult.cs) |

## How it works

**Stages.** A job always has three stages in the order Refine (sequence 1), Generate (2), and
Caption (3). The sequence comes from the stage type, never from a caller. Refine and Caption are
optional. Generate is required.

**Next stage.** `NextStage` is the first pending stage. It is null when the job is terminal
(Succeeded, Failed, or Cancelled) and while any stage is running. `StartStage` and `SkipStage`
accept only that stage, so stages run one at a time and in order. `SkipStage` never accepts
Generate.

**Attempts.** A start raises the attempt count by one and replaces the start time. `FailStage`
stores the error text in `LastError`. When the count is below the limit, the stage goes back to
pending and keeps its count and start time. Otherwise no attempts are left: Generate fails, and the
job fails with it, while Refine or Caption is skipped and the job goes on. A rebuilt stage can be
started past its limit, and it has no attempts left either.

**Flags.** `FlagStage` works only on a running Refine. The stage fails with the reason, the job
fails, and the attempt count and last error stay as they are.

**Success.** After each success or skip, the job checks whether every stage has succeeded or been
skipped. If so, the job becomes Succeeded, with the same end time.

**Entries.** Once a job is built, two private methods are the only places where a status changes,
one for a stage and one for the job, and each records its entry. So every change is logged by
construction. Within one call, the stage's entry comes before the job's. Messages are fixed texts
with the attempt count and limit as plain digits, and a flag's message is the name of the reason.
The error text passed to `FailStage` never appears in a message. `PendingEvents` is a live read-only
view of the job's own list, and `MarkSaved` empties it in place, so a caller reads the entries it
needs first.

**Times.** Every time is passed in. The job brings each one to offset zero and to whole
microseconds as it comes in: the digits below a microsecond are cut, never rounded, so a time
never moves forward. A stored job keeps its times in whole microseconds, so a job that kept a
finer time would not equal its own stored form. The id is made from the creation time after the
cut. The job never reads a clock, creates no random value of its own, and never compares two
times. The random part of the id comes from `Guid.CreateVersion7`, which fills it with random data.

**Storage.** `IJobRepository` declares three calls. `AddAsync` stores a job that was never stored,
with its stages and its pending entries. `GetAsync` loads a job by id, with no pending entries, or
returns null. `SaveAsync` stores the changes and the new entries of a job that was stored before.
A call that succeeds gives the job the token of its save through `MarkSaved`. A save whose stored
job was changed or removed after the job was loaded throws `JobConcurrencyException`, which
carries the job's id and a fixed message. A call that throws leaves the job unchanged.

**Rebuilding.** `Restore` checks shape only. It refuses a null text, token, list, or entry, a
negative seed or attempt count, a stage list without exactly one stage of each type, and an
out-of-scope reason on a stage that did not fail. Each problem throws `ArgumentException` naming
`snapshot`. It does not compare the job status with the stage statuses, and the rebuilt job follows
the same rules from the state it was given. It builds its own stages, so a later change to the
snapshot's list does not reach the job.

**Request rules.** `Validate` takes a prompt, a seed, a workflow name, and the list of allowed
names. A null, empty, or blank prompt gives `PromptMissing` and nothing else for the prompt.
Otherwise the prompt is too long when it holds more than 2,000 `Char` values, counted before any
trimming. It is refused when it holds the character with code zero anywhere. Only when it is not
too long is it scanned for a rating tag. A null seed or workflow name is valid. A seed below 0 is
out of range. A workflow name must equal an allowed name exactly, case included and not trimmed.
The failures come in a fixed order: the prompt's, then the seed's, then the workflow name's. Only
a null allowed list throws.

**Finding a tag.** `RatingTagScanner.Find` takes a text and two lists. The text is cut into
pieces at every comma, carriage return, line feed, `{`, `}`, and `|`. Each piece is trimmed and
loses leading `(` or `\(`, trailing `)` or `\)`, and a trailing weight such as `:1.5`, and this
repeats until a whole round changes nothing. A piece matches an entry of the first list when it
then equals the entry, ignoring case. An entry of the second list is found wherever it occurs with
no letter or digit directly beside it. The result holds the lists' own entries, whole tags first,
each once. The validator passes `RatingTags.OutOfScope` (`sensitive`, `nsfw`, `explicit`) as whole
tags and `RatingTags.RejectedAsWord` (`nsfw`) as words, so `safe` passes. The check finds literal
tags only, and a rating described in ordinary words passes. The cost of `Find` can grow with the
square of a piece's length, so a caller bounds the length of the text it passes, and the
validator scans only a prompt within the limit.

**Processing.** `JobProcessor.ProcessAsync` loads the job once. With no job it answers `NotFound`.
When the job names no next stage, it answers `AlreadyFinished` for a Succeeded, Failed, or
Cancelled job and `NothingToStart` for any other status, and it calls no runner and saves nothing.
Otherwise, while the job names a next stage, it reads the clock, starts the stage, and saves. Only
then does it build a `StageRunRequest` from the job's values and the stage's raised attempt count,
and call the runner. After the runner returns or throws, it reads the clock once, reports
`SucceedStage`, `FailStage`, or `FlagStage` to the job, and saves again. When no stage is next it
answers `Finished`. The job decides every retry, skip, and failure.

**Runner faults.** An exception from the runner is a failed attempt, with the exception's message
as the error text. An `OperationCanceledException` passes through instead when the caller's own
token asked for cancellation. A runner that returns null, or an outcome of a type the processor
does not know, stops it with `InvalidOperationException` and a fixed message. Every other exception,
from the repository or from the job (such as its refusal of a flag for Generate), passes through
unchanged, and nothing is saved after it. Every error text goes through `StageErrorText.Clean`:
the character with code zero becomes `?`, a text over 1,000 characters is cut, one character
shorter when the cut would split a surrogate pair, and a result that is missing, empty, or only
white space becomes a fixed sentence.

## Design decisions

| Decision | Reason | Tradeoff |
|---|---|---|
| No project reference and no package | The rules are tested without a database or any other system. | Code that stores or runs jobs maps to and from these types, as the mapping in PromptToPixels.Data does. |
| The repository port is declared here and implemented in PromptToPixels.Data | Microsoft's page [Design the infrastructure persistence layer](https://learn.microsoft.com/dotnet/architecture/microservices/microservice-ddd-cqrs-patterns/infrastructure-persistence-layer-design) describes this layering: repository interfaces are defined in the domain model, and their implementations are persistence-specific adapters defined elsewhere. The job and its rules then know nothing about storage. | The port's contract, such as which exception means a lost race, is written here, but only the implementation and its tests show that it holds. |
| Every time is cut to whole microseconds as it enters the job | A stored job keeps whole microseconds, so the cut makes a job equal its stored form, and a reloaded job compares exactly with the one that was saved. | The domain holds a precision whose reason is the store, and a part of a time finer than a microsecond is lost when the job takes it. |
| Every time is passed in | Tests give fixed times, so every expected value is exact. | Each caller has to supply the time. |
| The domain makes the id from the creation time | A job has its id before it is stored. | `Create` refuses a creation time before 1970-01-01 UTC, because `Guid.CreateVersion7` throws for one. |
| At most 2 attempts per stage | One more try absorbs a one-off failure, and the worst case stays short on one shared GPU. | The number is a first choice, not a measured one. |
| A failed Generate fails the job, while a failed Refine or Caption is skipped | Generate is required and the other two are optional, so the job can still succeed without them. | A job can succeed with no Refine or Caption result. |
| A flag is never retried | A flag means the request was judged to be outside the content scope, and retrying a judgment until it passes would defeat it. | One wrong judgment fails the job with no second try. |
| Every check runs before any change | A refused call leaves the job exactly as it was, so a caller never sees half a transition. | When several inputs are wrong at once, a caller sees only the first check's exception. |
| The job records its own status changes | Every change is logged by construction, and no caller can forget an entry. | A caller has to call `MarkSaved` after a save, or the list keeps growing. |
| `Stages` and `PendingEvents` are live read-only views | A caller can read the lists but cannot change them, and no copy is made on each read. | A view held across a later call shows that call's entries, and `MarkSaved` empties it. |
| `Restore` checks shape only | Request limits such as a maximum prompt length belong to request validation, and a stored record that is odd but well formed still loads. | A snapshot can hold a combination the methods never produce, such as a succeeded job with a pending stage. |
| Snapshots use required members set by name | A snapshot is always written with named values, so two values of the same type cannot be swapped by position. | Writing a snapshot by hand takes more lines. |
| The token is carried, never interpreted | It exists for the storage behind `IJobRepository`, which gives the job the token of each save and refuses a save whose token is out of date. | Nothing in this project checks it. |
| `Cancelled` is a status value only | A rebuilt job can hold it, and it counts as terminal. | No method sets it yet. |
| Validation returns a list of failures and does not throw | A caller can report every problem of a request at once. | Nothing makes a caller look at the list. |
| A failure is a field and a rule, with no sentence and none of the client's text | The wording shown to a client belongs to the code that presents the failure, which is in PromptToPixels.Api. | Each failure needs its sentence written there before a client sees it. |
| The validator is separate from `Job.Create` | A limit can change later, and a job stored before the change must still load. | Nothing stops a caller from creating a job without validating the request. |
| The prompt limit is 2,000, counted as `String.Length` counts | It is a first choice, not a measured one. | `String.Length` counts `Char` values, and one Unicode character can take more than one, so such a character uses more of the limit. |
| A prompt with the character with code zero is refused | PostgreSQL's character types cannot store that character, and the job repository stores jobs in PostgreSQL. | Only the API calls the validator, so a job made without it could still hold the character, and storing that job would fail. |
| A rating tag is matched as a whole tag | Three of the four tag names are ordinary English words, so matching words would refuse a prompt such as `a sensitive portrait of a violinist`. | Only literal tags are found. A rating described in ordinary words passes. |
| `nsfw` is also refused as a word anywhere | It has no ordinary meaning, so refusing it as a word refuses no ordinary sentence. | A run with a letter or digit directly beside it passes. |
| `safe` is in neither list the validator passes | It is the one rating in scope, so a client may send it. | A check that needs every tag has to pass `RatingTags.All` instead. |
| Parentheses and weights are removed before the compare | Weight syntax cannot carry a tag past the check. The removal accepts more forms than any one syntax needs, which is safe because the whole piece must still equal a tag, so removing more can only refuse more. | A piece that may not be a tag under any syntax, such as a tag followed by two weights in a row, is refused too. |
| Braces and pipes cut the text like commas | Cutting more can only refuse more. | A brace or pipe used for something else cuts the text too. |
| The scanner takes its lists as input | A later check of generated text is meant to use all four tags. | Each caller has to pass the right lists. |
| The tag scan runs only on a prompt within the length limit | Reducing a piece can cost work that grows with the square of its length, so the scan runs only on text whose length the limit already bounds. | A prompt that is too long and also holds a tag reports only the length. |
| Workflow names are a fixed list in code, matched exactly, and passed in | The names a request may give are in one place, and the validator can be tested with any list. | Adding a workflow means changing the code. |
| The seed range is zero to the largest `long` | It matches the seeds `Job.Create` accepts. | No upper check is written, so a narrower range later would need one. |
| Plain string and character steps, ordinal compares, and no regular expression | Each step can be read against its rule, and no call uses a culture. | The scanner takes more lines than one pattern would. |
| A save after each start and each outcome | A reader of the stored job sees the running stage, the start save claims the job before any work, and the raised attempt count survives a crash during the work. | Two saves for every attempt, and a crash leaves the stage stored as Running. |
| Refusals are results, not exceptions | A job that is missing, already finished, or held by another writer is an ordinary answer that a caller can log and move past. | A caller has to look at the result to tell a refusal from a run. |
| The runner gets a request of plain values, not the job | A runner cannot change the job, and a test can compare a whole request with one record. | A runner that needs another value of the job needs a new member in the request. |
| Three outcomes as records | A runner's answer has one of three named shapes, and `StageFailed` and `StageFlagged` refuse a blank text or a value outside the enum as soon as they are made. | The base record is left open, so the processor has to refuse a fourth type when it runs. |
| An exception from the runner is a failed attempt | A runner that throws could not report its failure as an outcome, and the job's retry rules then apply as for any failure. | A bug in a runner looks like a failed stage, and only its message is kept. |
| A broken contract stops the processor | A missing or unknown outcome could have been meant as a flag, and a flag must never become a retry. | The stage stays stored as Running, and nothing here recovers it. |
| The error text is cleaned before the job stores it | The stored error text has no length limit of its own. PostgreSQL's character types cannot store the character with code zero, and the job repository stores jobs in PostgreSQL. | A text over 1,000 characters loses its end, and the character with code zero shows as `?`. |
| Every `await` uses `ConfigureAwait(false)` | Nothing in the processor needs to resume on a captured context, the same rule PromptToPixels.Data follows. | Each `await` is longer, and the rule is checked by reading the code. |
| The processor compares the job's status itself | `Job` keeps its test for a final status private, and the job does not change for the processor. | The list of final statuses is written in two places. |

## Known limits

- A job that is stored with a stage Running stays as it is. Nothing here recovers it.
- A cancellation, or an exception that passes through the processor, leaves the stage stored as
  Running.
- No stack trace of a runner's exception is kept, only its message. This project has no logging.
- For a stored job that the job's own rules cannot produce, `JobProcessor` can answer `Finished`
  although the job is not finished.
- `StageErrorText.Clean` does not repair a text that already holds half of a surrogate pair. It
  only makes sure that its own cut never splits a pair.

## Dependencies

- Project references: none.
- NuGet packages: none.
- Targets `net10.0` with nullable reference types and implicit usings on. The SDK is pinned in
  [global.json](../../global.json).

## Build and test

From the repository root:

```shell
dotnet build
dotnet test --filter-not-trait "Category=Benchmark" --max-parallel-test-modules 1
```

The tests are described in the
[test project README](../../tests/PromptToPixels.Domain.Tests/README.md). Toolchain rules are in
[CLAUDE.md](../../CLAUDE.md).

## Not built yet

Nothing in this list exists today.

- Anything that ties `WorkflowNames.TextToImage` to a workflow file.
- The check of generated text with all four tags (`RatingTags.All`).
- A way to cancel a job. `Cancelled` is a status value only.
- Real stage runners for the image and LLM backends. Only the scripted fake in the tests
  implements `IStageRunner`.
- Anything that hosts the processor, such as a worker. Only tests call it.
- Recovery of a job with a stage left Running.
- The stage payloads. The processor stores no input, output, or metrics of a stage.
