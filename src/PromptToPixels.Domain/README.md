# PromptToPixels.Domain

The domain model of a generation job: one `Job` with three stages (Refine, Generate, Caption), the
rules that move it from Queued to a final status, the status changes it records, and the way a
stored job becomes an object again. It also holds the rules that say whether a request for a job
is acceptable, and the port through which a job is stored. It is plain C# with no project
reference and no package. Its callers are its tests in
[PromptToPixels.Domain.Tests](../../tests/PromptToPixels.Domain.Tests/README.md) and
[PromptToPixels.Data](../PromptToPixels.Data/README.md), whose job repository implements the port.
Nothing calls that repository yet except its tests.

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

## What is in here

| Folder | Responsibility | Key types |
|---|---|---|
| `Jobs/` | The job aggregate, its stages, its statuses, the changes it records, the snapshots it is rebuilt from, and the port that stores it | [Job](Jobs/Job.cs), [JobStage](Jobs/JobStage.cs), [StageAttemptLimits](Jobs/StageAttemptLimits.cs), [JobEvent](Jobs/JobEvent.cs), [JobStatusChanged](Jobs/JobStatusChanged.cs), [StageStatusChanged](Jobs/StageStatusChanged.cs), [JobSnapshot](Jobs/JobSnapshot.cs), [StageSnapshot](Jobs/StageSnapshot.cs), [ConcurrencyToken](Jobs/ConcurrencyToken.cs), [IJobRepository](Jobs/IJobRepository.cs), [JobConcurrencyException](Jobs/JobConcurrencyException.cs), and the enums [JobStatus](Jobs/JobStatus.cs), [StageStatus](Jobs/StageStatus.cs), [StageType](Jobs/StageType.cs), [OutOfScopeReason](Jobs/OutOfScopeReason.cs) |
| `Requests/` | The rules that say whether a request for a job is acceptable, and the rating tag scan they use | [JobRequestValidator](Requests/JobRequestValidator.cs), [RatingTagScanner](Requests/RatingTagScanner.cs), [RatingTags](Requests/RatingTags.cs), [WorkflowNames](Requests/WorkflowNames.cs), [JobRequestLimits](Requests/JobRequestLimits.cs), [RequestValidationFailure](Requests/RequestValidationFailure.cs), and the enums [RequestField](Requests/RequestField.cs), [RequestRule](Requests/RequestRule.cs) |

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
| A failure is a field and a rule, with no sentence and none of the client's text | The wording shown to a client belongs to the code that presents the failure, which is not built yet. | Each failure needs its sentence written there before a client sees it. |
| The validator is separate from `Job.Create` | A limit can change later, and a job stored before the change must still load. | Nothing stops a caller from creating a job without validating the request. |
| The prompt limit is 2,000, counted as `String.Length` counts | It is a first choice, not a measured one. | `String.Length` counts `Char` values, and one Unicode character can take more than one, so such a character uses more of the limit. |
| A prompt with the character with code zero is refused | PostgreSQL's character types cannot store that character, and the job repository stores jobs in PostgreSQL. | Nothing calls the validator yet, so a job made without it could still hold the character, and storing that job would fail. |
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

## Dependencies

- Project references: none.
- NuGet packages: none.
- Targets `net10.0` with nullable reference types and implicit usings on. The SDK is pinned in
  [global.json](../../global.json).

## Build and test

From the repository root:

```shell
dotnet build
dotnet test --filter-not-trait "Category=Benchmark"
```

The tests are described in the
[test project README](../../tests/PromptToPixels.Domain.Tests/README.md). Toolchain rules are in
[CLAUDE.md](../../CLAUDE.md).

## Not built yet

Nothing in this list exists today.

- A caller of the validator. Nothing calls `JobRequestValidator`, and `Job.Create` does not call
  it. `Create` and `Restore` check shape only.
- Picking a seed when a request has none, and applying `WorkflowNames.Default` when it has no
  workflow name. The validator only says that both are acceptable.
- The sentences shown to a client for each failure.
- Anything that ties `WorkflowNames.TextToImage` to a workflow file.
- The check of generated text with all four tags (`RatingTags.All`).
- A way to cancel a job. `Cancelled` is a status value only.
- The code that runs the stages. Only the tests and the job repository in PromptToPixels.Data call
  the domain model, and only tests call that repository.
