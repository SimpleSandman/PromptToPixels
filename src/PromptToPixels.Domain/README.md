# PromptToPixels.Domain

The domain model of a generation job: one `Job` with three stages (Refine, Generate, Caption), the
rules that move it from Queued to a final status, the status changes it records, and the way a
stored job becomes an object again. It is plain C# with no project reference and no package.
Nothing calls it yet except its tests in
[PromptToPixels.Domain.Tests](../../tests/PromptToPixels.Domain.Tests/README.md).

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
- `Cancelled` exists as a status value only. No method sets it.

## What is in here

| Folder | Responsibility | Key types |
|---|---|---|
| `Jobs/` | The job aggregate, its stages, its statuses, the changes it records, and the snapshots it is rebuilt from | [Job](Jobs/Job.cs), [JobStage](Jobs/JobStage.cs), [StageAttemptLimits](Jobs/StageAttemptLimits.cs), [JobEvent](Jobs/JobEvent.cs), [JobStatusChanged](Jobs/JobStatusChanged.cs), [StageStatusChanged](Jobs/StageStatusChanged.cs), [JobSnapshot](Jobs/JobSnapshot.cs), [StageSnapshot](Jobs/StageSnapshot.cs), [ConcurrencyToken](Jobs/ConcurrencyToken.cs), and the enums [JobStatus](Jobs/JobStatus.cs), [StageStatus](Jobs/StageStatus.cs), [StageType](Jobs/StageType.cs), [OutOfScopeReason](Jobs/OutOfScopeReason.cs) |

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
one for a stage and one for the job, and each records its entry. So every change is logged by construction. Within one
call, the stage's entry comes before the job's. Messages are fixed texts with the attempt count and
limit as plain digits, and a flag's message is the name of the reason. The error text passed to
`FailStage` never appears in a message. `PendingEvents` is a live read-only view of the job's own
list, and `MarkSaved` empties it in place, so a caller reads the entries it needs first.

**Times.** Every time is passed in, and every stored time is at offset zero with the same instant.
The job never reads a clock, creates no random value of its own, and never compares two times. The
random part of the id comes from `Guid.CreateVersion7`, which fills it with random data.

**Rebuilding.** `Restore` checks shape only. It refuses a null text, token, list, or entry, a
negative seed or attempt count, a stage list without exactly one stage of each type, and an
out-of-scope reason on a stage that did not fail. Each problem throws `ArgumentException` naming
`snapshot`. It does
not compare the job status with the stage statuses, and the rebuilt job follows the same rules
from the state it was given. It builds its own stages, so a later change to the snapshot's list
does not reach the job.

## Design decisions

| Decision | Reason | Tradeoff |
|---|---|---|
| No project reference and no package | The rules are tested without a database or any other system. | Later code that stores or runs jobs will have to map to and from these types. |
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
| The token is carried, never interpreted | It exists for a storage layer that is not built yet. | Nothing in this project checks it. |
| `Cancelled` is a status value only | A rebuilt job can hold it, and it counts as terminal. | No method sets it yet. |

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

- Request validation, such as a maximum prompt length. `Create` and `Restore` check shape only.
- A way to cancel a job. `Cancelled` is a status value only.
- The storage layer and its repository. `JobSnapshot`, `ConcurrencyToken`, and `MarkSaved` are
  shaped for it, but nothing stores a job.
- The code that runs the stages. Nothing calls the domain model yet except its tests.
