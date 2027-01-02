# PromptToPixels.Api.Tests

Tests for [PromptToPixels.Api](../../src/PromptToPixels.Api/README.md). The HTTP tests start the
API inside the test process with `WebApplicationFactory`, on the in-memory server or on Kestrel at
the loopback address, each class on a scratch database of its own on the local Postgres. They send
tokens that the test project mints itself, so no test needs an identity provider. The
mapping, text, guard, settings, scope, seed, and assertion tests, and the tests of the fake stage
runner and the two repository doubles, are pure and need no server. The processor tests in `Processing/`
run `JobProcessor` from [PromptToPixels.Domain](../../src/PromptToPixels.Domain/README.md) on the
host's own repository with a scripted fake runner, and the acceptance tests among them read the
result over HTTP.

## How to run

The tests that start a host need the local Postgres and the connection string of the test database
server, set up once as the
[Data.Tests README](../PromptToPixels.Data.Tests/README.md#once-start-postgres-and-store-the-connection-string)
describes. The API itself never has to be running: the tests start it.

The everyday run of every test project, from the repository root:

```shell
dotnet test --filter-not-trait "Category=Benchmark"
```

Only this project:

```shell
dotnet test --project tests/PromptToPixels.Api.Tests/PromptToPixels.Api.Tests.csproj --filter-not-trait "Category=Benchmark"
```

The `Benchmark` category is for tests that load and unload models on the real GPU. This project
has none, so the filter leaves its count unchanged. The filter syntax and the Benchmark guard are
described in the [Harness.Tests README](../PromptToPixels.Harness.Tests/README.md#how-to-run).

Observed on 2027-01-01 on Windows, with the local Postgres running: 402 tests, all passed, none
skipped. The run creates and drops 20 scratch databases, one for each class that names `ApiFixture`
or a fixture derived from it, counted from the code.

## What is covered

| Test class | Covers | Notable cases |
|---|---|---|
| [HostStartTests](Hosting/HostStartTests.cs) | Starting the API in memory on the scratch database | A Development host answers `GET /jobs/{a new id}` with 404, and its content root is the Api project's folder. The host's own context factory reports the scratch database's name in Development and in Production. The services resolve to `JobRepository`, `RandomSeedSource`, and `TimeProvider.System`. |
| [CreateJobTests](Jobs/CreateJobTests.cs) | `POST /jobs` for accepted requests | 202 with JSON and a `Location` that a GET follows. A queued body with exactly the nine job members and six stage members, three pending stages in order. A picked seed for no seed and a null seed, and 0, 1234567, and the largest long echoed. The default name for a null name. The 202 body equals the GET body, ids and times parsed. Two POSTs make two jobs. A prompt of 2,000 characters, letters outside ASCII, a charset in the content type, a seed as `"42"`, `PROMPT` in upper case, and the `safe` tag are accepted. One 202 adds one job row. |
| [CreateJobValidationTests](Jobs/CreateJobValidationTests.cs) | `POST /jobs` for refused requests | Eighteen bodies: a missing, null, empty, or blank prompt, a prompt too long, with the character of code zero, or with each refused rating tag, seeds -1 and the smallest long, an unknown name, the known name in other case, an empty name, three fields at once, two prompt rules at once in rule order, and one failing field beside two valid ones. Each gives exactly the listed keys and sentences, no prompt text, and no new job. |
| [CreateJobBodyTests](Jobs/CreateJobBodyTests.cs) | `POST /jobs` for bodies that cannot be read, in both environments | No body, `null`, a cut-off body, an array, a string, an unknown member, a repeated member, a seed above the long range, a numeric prompt, and a seed of letters give the general 400. A seed of 1.5, 1e3, or true, an unpaired surrogate, and invalid UTF-8 give the general 400 (observed). `text/plain` gives 415, and no content type gives 415 (observed). A cut-off body with `Accept: text/plain` gives 400 with a `text/plain` body (observed). A prompt of 100,000 characters in memory gives 400 (observed). |
| [GetJobTests](Jobs/GetJobTests.cs) | `GET /jobs/{id}` | A job that a POST made gives 200 with JSON. An unknown id gives 404, and `not-a-guid` and a GUID text one digit short give 400 with no segment text, in both environments. |
| [GetJobArtifactsTests](Jobs/GetJobArtifactsTests.cs) | `GET /jobs/{id}/artifacts` | A queued job and a stored succeeded job give an object whose one member, `artifacts`, is an empty array. An unknown id gives 404, and the two bad segments give 400, in both environments. |
| [StoredStateTests](Jobs/StoredStateTests.cs) | `GET /jobs/{id}` on jobs stored through the host's repository | A running job with refine done in 1000 ms, a succeeded job, a job whose generate stage failed, with the error failure and without the stored error text, and the two out-of-scope failures with their reasons and sentences. |
| [ErrorResponseTests](Hosting/ErrorResponseTests.cs) | The 500 when the repository throws | A POST, a GET, and a GET of the artifacts give 500 with a problem details body and neither the marker text nor an exception type name, in both environments. With `Accept: text/plain`, the 500 has an empty body (observed). |
| [RoutingTests](Hosting/RoutingTests.cs) | Paths and methods outside the routes | An unknown path gives 404. `GET /jobs` gives 405 with `Allow: POST`, and `DELETE` and `POST` on `/jobs/{id}` give 405 with `Allow: GET` (observed). |
| [FixedClockAndSeedTests](Jobs/FixedClockAndSeedTests.cs) | `POST /jobs` with a fake clock and a fixed seed source | `createdAt` is the clock's time cut to whole microseconds. With no seed the job gets the source's value and the source is asked once. With a seed the source is not asked. |
| [KestrelBodyLimitTests](Hosting/KestrelBodyLimitTests.cs) | The API on Kestrel and its body limit | A host on a port the system picks answers 404 for an unknown job and 202 for a small POST. A body of exactly 65,536 bytes reaches the prompt rule. A body of 65,537 bytes gives 413 with a problem details body and no prompt text, with a `Content-Length` header and, observed, in chunks. The limit constant is 65,536. |
| [DatabaseSettingsTests](DatabaseSettingsTests.cs) | `DatabaseSettings.ReadConnectionString` | A missing key, an empty value, and a blank value give the fixed message, compared with a literal. A set value comes back unchanged. |
| [AuthenticationSettingsTests](Security/AuthenticationSettingsTests.cs) | `AuthenticationSettings.Read` | A missing, an empty, and a blank authority or audience give the fixed message of that setting, compared with a literal. Two set values come back unchanged. |
| [ScopeSetTests](Security/ScopeSetTests.cs) | `ScopeSet.Contains`, the scope check | The scope alone, first, second, in a second value, and behind two spaces is found. A longer entry, another letter case, and a tab as the separator are no match. The argument checks. |
| [ScopeRequirementTests](Security/ScopeRequirementTests.cs) | The constructor of `ScopeRequirement` | Null, an empty, and a blank text and one with a space inside are refused. A valid scope is kept. |
| [TokenAnswerTests](Security/TokenAnswerTests.cs) | The 401, and the token that gets through | No token on each route, in both environments, and another scheme give the bare `Bearer` challenge. Six refused tokens give `invalid_token`, and no body repeats the wrong audience or the wrong issuer. A valid token reaches the handler. The token is checked before the body, and outside the three routes too. With `Accept: text/plain` the 401 has a `text/plain` body (observed). |
| [ScopeAnswerTests](Security/ScopeAnswerTests.cs) | The 403, and the scopes that get through | Each scope alone opens its own routes. Without it, a 403 with no challenge, nothing stored, and the same answer for an existing job, an unknown id, and a segment that is no GUID. Scopes in another form do not count. Without the scope, a POST of `text/plain` gives 415 and `GET /jobs` gives 405 (observed). |
| [TokenClaimsTests](Security/TokenClaimsTests.cs) | The claims of a validated token | Two scopes in one claim arrive as one claim with the whole text (observed). `sub` keeps its name. |
| [AuthenticationOptionsTests](Security/AuthenticationOptionsTests.cs) | The bearer options of a running host | The authority and the audience of the settings. HTTPS for the metadata document is required in Production and not in Development. |
| [DatabaseNameGuardTests](Hosting/DatabaseNameGuardTests.cs) | `DatabaseNameGuard`, a test helper | Equal names match. Different names, names that differ in case, a null host name, and an empty host name do not. `Ensure` throws for different names and returns for equal ones. |
| [JobResponseMapperTests](Jobs/JobResponseMapperTests.cs) | `JobResponseMapper` and `FailureMessages`, on jobs in memory | The status, end time, and failure of all twelve scenarios, and three stages in order for each. Stage values of five scenarios, including the skipped refine stage whose duration spans the wait. The three failures, a restored failed job with no failed stage, and a restored cancelled job. The copied values, a null job, the three sentences as literals, a reason outside the enum, and `DurationMs` at eight edges. |
| [JobWireTextTests](Jobs/JobWireTextTests.cs) | `JobWireText` | Fifteen literals, the same fifteen beside Data's stored texts, a walk over each of the four enums, a value outside each enum, and the two failure kinds. |
| [RequestValidationErrorsTests](Requests/RequestValidationErrorsTests.cs) | `RequestValidationErrors` | The three keys and six sentences as literals, a walk over both enums, a value outside each, and `ToErrors` for an empty list, one failure, two fields, two rules on one field in order, and null. |
| [RandomSeedSourceTests](Seeds/RandomSeedSourceTests.cs) | `RandomSeedSource` | 1,000 seeds, each from 0 to the largest long. |
| [ResponseAssertTests](Http/ResponseAssertTests.cs) | `ResponseAssert`, a test helper | A matching response passes. Another status code, another media type, another `status` member, and a body that holds the marker each fail with an xUnit assertion exception. |
| [FakeStageRunnerTests](Processing/FakeStageRunnerTests.cs) | `FakeStageRunner`, a test double. No database | Each stage with no script succeeds and leaves the clock. Scripted steps in order, then success. One queue per stage. A duration advances the clock by exactly that amount. Every call kept in order, a throwing one included. The same exception object. The callback runs once with the request, before the clock moves. A token cancelled in the callback throws and the clock stays. A null outcome comes back. A null clock throws. |
| [RepositoryDoubleTests](Processing/RepositoryDoubleTests.cs) | `StubJobRepository` and `LoadHookJobRepository`, test doubles. No database | The stub returns its job for any id, counts adds and saves, and keeps the job object of the latest call. The hook returns the inner job, runs its action once after the first load, counts loads, and passes adds and saves on. |
| [JobProcessorRefusalTests](Processing/JobProcessorRefusalTests.cs) | `JobProcessor` refusals | An unknown id gives `NotFound`. Three stored finished jobs give `AlreadyFinished`, and three jobs with a running stage give `NothingToStart`, each with no call and the stored job unchanged, token included. On the stub, a rebuilt Cancelled job and a rebuilt Running job with every stage done give no save. Null constructor arguments. A load that throws `StoredJobException` passes through. |
| [JobProcessorRunTests](Processing/JobProcessorRunTests.cs) | `JobProcessor` runs | A clean run with one call per stage and the job's values. Stage times from the scripted durations. Retries, skips, a failed job, both flags, and the six calls of the worst case. A stored error text unchanged and cleaned. Resumed jobs. The stored state while each stage runs. Eight stored entries in order and empty payload columns, read through the host's context factory. One load. One clock read for each call into the job. |
| [JobProcessorRunnerFaultTests](Processing/JobProcessorRunnerFaultTests.cs) | `JobProcessor` with a runner that misbehaves | Exceptions on both Refine or both Generate attempts, with the clock read after the throw. Blank and long messages cleaned. A cancellation from the runner counts as a failure, and one the caller asked for passes through. No outcome and an unknown outcome type throw and keep the start save. A flag for Generate or Caption passes the job's refusal through. |
| [JobProcessorRaceTests](Processing/JobProcessorRaceTests.cs) | `JobProcessor` against a second writer | A race lost at the start save gives `JobConcurrencyException` and no call. A race lost at the outcome save gives it after one call, with Refine still stored as Running. |
| [JobProcessingAcceptanceTests](Processing/JobProcessingAcceptanceTests.cs) | `POST /jobs`, the processor, then `GET /jobs/{id}` | A clean run with the exact `durationMs` of each stage. Both flags on Refine. Refine and Caption skipped. Generate failed, without the scripted error text in the body. A GET while Generate runs. |

## Conventions

- **Names**: `Member_Condition_Expected`, for example `Post_SameBodyTwice_MakesTwoJobs`.
- **Comments**: every test class has a summary and an "Interview angle" remark, and every test a
  comment that starts with "Proves". See rule 4 in [CLAUDE.md](../../CLAUDE.md).
- **One host per environment, one database per class**: a class names `ApiFixture`, or a fixture
  derived from it, in `IClassFixture`. The fixture creates one scratch database with the schema and
  hands out one host for each environment name the class asks for.
- **The guard before any request**: before the fixture hands out a host, it reads the database name
  of the host's own context factory, without opening a connection, and `DatabaseNameGuard.Ensure`
  compares it with the scratch database's name. In Development the API also reads the user secret,
  which names the developer's own database, so this check is what keeps a test away from it.
- **Stored states through the API's own repository**: a test that needs a job in a later state
  builds it with `JobTestData.Arrange`, or with the job's own methods, and stores it with the
  host's `IJobRepository`. For a state the job's rules cannot reach, the refusal tests give the
  processor a rebuilt job on `StubJobRepository` instead. This project holds no SQL text.
- **Bodies as bytes**: `RequestBody` sends every body as bytes with exactly the content type a test
  asks for, so an unpaired surrogate goes as the six characters of its escape and invalid UTF-8 as
  raw bytes.
- **No client text back**: a body check puts the marker word `quillwort` into the prompt, or uses
  the id segment itself, and asserts that the response body does not hold it.
- **Parsed values**: bodies are read with `JsonDocument`. Ids and times are compared as parsed
  values, each time is checked for offset zero, and no text form of a time or an id is compared.
- **Framework wording is never asserted**: for a body the framework writes, a test checks only the
  status, the content type, the `status` member, and the absence of a text, through
  `ResponseAssert`.
- **Observation tests**: a test of behavior that no page that was read describes. It pins the
  outcome that was seen, and its comment gives the date and the versions and says that the behavior
  is not documented. Most were observed on 2026-12-10 with Microsoft.AspNetCore.App 10.0.16 and
  Microsoft.AspNetCore.Mvc.Testing 10.0.15. The three in `Security/` were observed on 2027-01-01 with
  Microsoft.AspNetCore.App 10.0.16.
- **Tokens**: every client starts with the default token, which is valid and holds both scopes. A
  test that needs another one, or none, sets `client.DefaultRequestHeaders.Authorization` to its own
  value or to null. Each refused token differs from a valid one in one way. Times in a token are
  fixed instants, never the clock.
- **No token in the output**: a theory names its token by a case name, and no assert receives a token.
  No key and no token is in a file.
- **The challenge header**: `WWW-Authenticate` is read through `response.Headers.NonValidated`, the
  view that neither parses nor validates a value when it is read.
- **Secrets out of assertions**: no assert receives a connection string, and the factory and the
  fixtures do not override `ToString`. Database names are compared, never connection strings. The
  settings tests use the plain word `value-from-configuration` and compare it in a local `bool`.
- **Content scope**: prompts are ordinary, such as `JobTestData.Prompt`. The words of the three
  refused rating tags appear only in their own three rows. Characters outside ASCII are C# escapes,
  so every source file stays ASCII.
- **Cancellation token**: every asynchronous call that takes a token gets
  `TestContext.Current.CancellationToken`, except where a test cancels a token of its own. That
  token comes from a source linked to `TestContext.Current.CancellationToken`.
- **Processor tests**: each of the five processor classes names a `FixedClockAndSeedApiFixture` of
  its own, so it has its own scratch database and fake clock. Each test makes a new
  `FakeStageRunner` on the fixture's clock and a new `JobProcessor` on the host's repository and
  that clock. Nothing is registered in the host for them. The tests of one class share the clock,
  so a test that expects a time reads the clock at its own start and adds the scripted durations,
  cut to whole microseconds as the store keeps them. No test sets the clock back.
- **Code in a step's callback**: a callback that runs inside the fake runner only loads or keeps
  values, and the test checks them after the processor returned. An assertion that failed inside
  the callback would reach the processor as an exception from the runner, which counts as a failed
  attempt.
- **Culture-sensitive tests**: none. Every text compare is ordinal, and numbers are written with the
  invariant culture.

## Fixtures

No fixture files.

- [ApiTestFactory](Hosting/ApiTestFactory.cs) derives from `WebApplicationFactory<Program>`. It adds
  the scratch connection string and the two authentication settings in `CreateHost` with
  `ConfigureHostConfiguration`, sets the environment with `UseEnvironment`, and passes an optional
  change to the services to `ConfigureTestServices`. Before that change it gives the bearer options
  the metadata document of `TestTokens`, which is the one thing it changes about authentication:
  where the issuer and the keys come from. Its `ConfigureClient` puts the default token on every
  client.
- [TestTokens](Security/TestTokens.cs) stands in for an identity provider. It makes two RSA keys in
  memory, a metadata document with the issuer name and the public half of the first key, and every
  token the tests send. The second key signs the token with an unknown key. The unsigned token is
  built without the token library.
- [ApiFixture](Hosting/ApiFixture.cs) is the class fixture. It also counts the job rows through a
  host's context factory. Four fixtures derive from it:
  [KestrelApiFixture](Hosting/KestrelApiFixture.cs) calls `UseKestrel` with the loopback address and
  port 0, then `StartServer`, before the guard.
  [ThrowingRepositoryApiFixture](Hosting/ThrowingRepositoryApiFixture.cs) swaps in
  [ThrowingJobRepository](Jobs/ThrowingJobRepository.cs), whose exceptions carry a marker text that
  no other file holds.
  [FixedClockAndSeedApiFixture](Hosting/FixedClockAndSeedApiFixture.cs) swaps in a
  `FakeTimeProvider` and a [FixedSeedSource](Seeds/FixedSeedSource.cs) that counts its calls.
  [ClaimCaptureApiFixture](Hosting/ClaimCaptureApiFixture.cs) adds an event to the bearer handler
  that only reads: it keeps the claims of the last accepted token.
- [RequestBody](Http/RequestBody.cs) and [ResponseAssert](Http/ResponseAssert.cs) build bodies and
  check problem details responses.
- [FakeStageRunner](Processing/FakeStageRunner.cs) answers from a script of
  [FakeStep](Processing/FakeStep.cs) values, one queue per stage, and records every request. A
  step sets the outcome (success by default, any other outcome, or null), a duration that advances
  the fake clock, an exception to throw, and a callback that runs during the call. It is not safe
  for use from two threads.
- [StubJobRepository](Processing/StubJobRepository.cs) hands out one job for any id, stores
  nothing, and counts adds and saves. [LoadHookJobRepository](Processing/LoadHookJobRepository.cs)
  wraps another repository, counts loads, and runs a test's action once, right after the first
  load, which is how the race tests put a second writer between a load and a save.
- The five processor classes reuse `FixedClockAndSeedApiFixture` and need the database. The two
  classes that test the doubles need neither a database nor a host.

Observed in the test runs:

- The test project sees `Program` with nothing added to `Program.cs`.
- With `PromptToPixels.slnx` and no `.sln` file, the host's content root is the Api project's
  folder.
- The connection string added in `CreateHost` wins over the user secret in Development, and in
  Production.
- A host on Kestrel at the loopback address, on a port the system picks, starts, passes the guard,
  and answers.
- The two authentication settings added in `CreateHost` reach the bearer options, and the host
  accepts the tokens of `TestTokens` on the in-memory server and on Kestrel.
- The test project sees the types of the bearer handler and of the token library through its
  reference to the Api project.

## Toolchain

- `xunit.v3` 4.0.3 runs the tests, on Microsoft Testing Platform.
- The Web SDK, `Microsoft.NET.Sdk.Web`, with `<OutputType>Exe</OutputType>`: xUnit v3 on Microsoft
  Testing Platform builds the test project as its own executable.
- [global.json](../../global.json) sets `"test": { "runner": "Microsoft.Testing.Platform" }`.
- No VSTest packages (`Microsoft.NET.Test.Sdk`, `xunit.runner.visualstudio`).
  [CLAUDE.md](../../CLAUDE.md) explains why.
- `Microsoft.AspNetCore.Mvc.Testing` 10.0.15 provides `WebApplicationFactory`.
- `Microsoft.Extensions.TimeProvider.Testing` 10.11.0 provides `FakeTimeProvider`.
- No package reference for the tokens: the bearer handler and the token library come through the Api
  project.
- No `UserSecretsId`: the connection string of the test database server is read by
  [PromptToPixels.Data.TestSupport](../PromptToPixels.Data.TestSupport/README.md).
- Five project references: `PromptToPixels.Api`, `PromptToPixels.Data`, `PromptToPixels.Domain`,
  [PromptToPixels.TestSupport](../PromptToPixels.TestSupport/README.md), and
  PromptToPixels.Data.TestSupport.
- No mocking package: `ThrowingJobRepository`, `FixedSeedSource`, `FakeStageRunner`,
  `StubJobRepository`, and `LoadHookJobRepository` are written by hand.
- Targets `net10.0` with nullable reference types and implicit usings on.

## Not covered yet

These gaps exist today. Nothing in this list is tested.

- The host's start when the connection string or an authentication setting is missing.
  `DatabaseSettings` and `AuthenticationSettings` are tested on their own.
- The log lines of a refused token.
- A token that is not yet valid.
- A token whose `aud` is a list.
- A request for the metadata document over the network. No test makes one.
- `DatabaseSettings.ReadConnectionString` with a null configuration.
- Which `AcceptedAtRoute` overload the handler binds. A test follows the `Location` header, but no
  test names the overload.
- Kestrel's other request limits, which the API leaves at their defaults.
- A request that is aborted while the job is being stored.
- The log lines the exception handler writes for a 500.
- A stage runner that throws before it returns a task.
- An error text that already holds half of a surrogate pair.
- Two real processors at once. The two race tests imitate the second writer.
- A save that fails for a reason other than a lost race.
- The processor's answer for a status outside the three finished ones, other than Running, which
  the refusal tests cover.
- The token reaching the repository calls, and a cancellation that comes from the repository.
- One load and one clock read for each call into the job on the retry paths. The tests show them
  on a clean run, and the test of a runner that throws on Generate shows the read after a throw.
- `NothingToStart` for a Queued job with no stage to start.
