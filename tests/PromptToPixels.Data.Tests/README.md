# PromptToPixels.Data.Tests

Tests for [PromptToPixels.Data](../../src/PromptToPixels.Data/README.md), and for the two
repository files that set up the local Postgres, [compose.yaml](../../compose.yaml) and
[.env.example](../../.env.example). One class, `ScratchDatabaseTests`, needs the local Postgres
server. Every other test runs in process with no server. No test here is in the Benchmark category.
A test run starts, stops, and removes no container, because the test command runs without asking
and containers are the user's to start and stop.

## How to run

### Once: start Postgres and store the connection string

These steps are done by hand, from the repository root. The same password goes into two places: the
`.env` file that Docker Compose reads, and one user secret that holds the whole connection string
for .NET.

1. Copy `.env.example` to `.env`, open `.env`, and type a password after `POSTGRES_PASSWORD=`. Use
   letters and digits only, and a value used nowhere else. The `.env` file is ignored by git.
2. Start Postgres. It should end with the postgres container reported as healthy.

   ```shell
   docker compose up -d --wait
   ```

3. Store the connection string as a user secret of this project, with the same password. Either
   open "Manage User Secrets" on this project in Visual Studio, if its menu offers that, and save
   this JSON:

   ```json
   { "ConnectionStrings:PromptToPixels": "Host=127.0.0.1;Port=5432;Database=prompttopixels;Username=prompttopixels;Password=<password>" }
   ```

   or run this:

   ```shell
   dotnet user-secrets set "ConnectionStrings:PromptToPixels" "Host=127.0.0.1;Port=5432;Database=prompttopixels;Username=prompttopixels;Password=<password>" --project tests\PromptToPixels.Data.Tests
   ```

The user secrets file is JSON under the user profile, outside the repository, and it is not
encrypted, so the password is a throwaway. Where no user secret exists, the environment variable
`ConnectionStrings__PromptToPixels` supplies the connection string. When both are set, the
environment variable wins, which is how a run on another machine supplies its own.

### Run the tests

The everyday run of every test project, from the repository root:

```shell
dotnet test --filter-not-trait "Category=Benchmark"
```

Only this project:

```shell
dotnet test --project tests/PromptToPixels.Data.Tests/PromptToPixels.Data.Tests.csproj --filter-not-trait "Category=Benchmark"
```

The `Benchmark` category is for tests that load and unload models on the real GPU. This project
has none, so the filter leaves its count unchanged. The filter syntax and the Benchmark guard are
described in the [Harness.Tests README](../PromptToPixels.Harness.Tests/README.md#how-to-run).

Observed on 2026-12-01 on Windows, with the local Postgres running: 118 tests, all passed, none
skipped.

### The two failure messages

- `No connection string for the test database was found.` Neither the environment variable nor the
  user secret holds a value. Do step 3, or set the environment variable. Every test of
  `ScratchDatabaseTests` fails with this message, and the other tests still pass.
- `Could not connect to the test database with the connection string from ...` A connection string
  was found, but creating a scratch database with it failed in Npgsql. The message names the
  source, and the two likely causes: Postgres is not running, or the password in the connection
  string differs from `POSTGRES_PASSWORD` in `.env`. The original exception is the inner exception.

Neither message shows the connection string.

## What is covered

| Test class | Covers | Notable cases |
|---|---|---|
| [ScratchDatabaseNameTests](Scratch/ScratchDatabaseNameTests.cs) | `ScratchDatabaseName` | `Create` gives 41 characters with the prefix that pass the check, and two calls differ. The prefix as a literal. Three names of the exact shape pass. Sixteen texts fail: null, empty, a space, `prompttopixels`, `postgres`, `template1`, the bare prefix, 31 and 33 digits, the prefix or digits in upper case, a `g`, a space before or after, and a semicolon or apostrophe at the end. A trailing line feed fails. `EnsureValid` throws exactly `ArgumentException` naming `name`, and returns for a valid name. |
| [ScratchDatabaseGuardTests](Scratch/ScratchDatabaseGuardTests.cs) | The argument checks of `ScratchDatabase.CreateAsync` and `DropAsync`, with no server | `DropAsync` refuses `prompttopixels`, null, empty, `postgres`, `template1`, and the bare prefix, naming `name`. Null, empty, and blank connection strings are refused by both methods, naming `serverConnectionString`. With a null connection string and a bad name, `DropAsync` names `name`, so the name is checked first. |
| [TestDatabaseSettingsTests](Scratch/TestDatabaseSettingsTests.cs) | `TestDatabaseSettings`, with plain words as values | The environment value alone, both values (the environment wins), and a null, empty, or blank environment value (the secret is used). Four mixes of missing values throw with the whole literal message. `ToString` names only the source. The two constants. Both "could not connect" messages as literals, and an undefined source throws naming `source`. |
| [ScratchDatabaseTests](Scratch/ScratchDatabaseTests.cs) | `ScratchDatabase` and `TestDatabase` against the local Postgres | The fixture's database has a scratch name and is listed in `pg_database`. Its connection string reaches it (`current_database()`) and keeps the server's host, port, user, and password. The server is PostgreSQL 18. `DisposeAsync` drops a database after a connection to it was opened and closed. A second `DisposeAsync`, and one after `DropAsync`, throw nothing. Dropping a name that names no database throws nothing. A wrong password gives the "could not connect" message with SQLSTATE `28P01` inside, and neither password appears in the exception text. `ToString` is the name. |
| [ComposeVariablesTests](RepoFiles/ComposeVariablesTests.cs) | `ComposeVariables.Find`, a test helper | Twenty texts: each operator after a name, a nested reference, `$$` before a name or a brace, a reference without braces, repeated names, and cut-off text such as `$`, `${`, and `${A`. |
| [EnvTemplateTests](RepoFiles/EnvTemplateTests.cs) | `EnvTemplate.Parse`, a test helper | Empty text, comments and blank lines, empty and set values, trimming, a second `=`, carriage return and line feed endings, four malformed lines, and a name twice. |
| [RepoFilesTests](RepoFiles/RepoFilesTests.cs) | `compose.yaml` and `.env.example`, read as text | The Compose file and the template name the same variables, all with braces. Every template value is empty, with no malformed line and no name twice. The password uses `${POSTGRES_PASSWORD:?`. Twelve decided lines are present whole. `restart`, `start_interval`, `0.0.0.0`, `/var/lib/postgresql/data`, and `deploy:` are absent. |

## Conventions

- **Names**: `Member_Condition_Expected`, for example `DropAsync_NameOfNoDatabase_ThrowsNothing`.
- **Layout**: `Scratch/` tests `Scratch/` in the source project and holds the settings reader,
  `TestDatabase`, and the fixture, in the namespace `PromptToPixels.Data.Tests.Scratch`.
  `RepoFiles/` holds the helpers and tests for the two repository files, in the namespace
  `PromptToPixels.Data.Tests.RepoFiles`.
- **Comments**: every test class has a summary and an "Interview angle" remark. Every test has a
  comment that starts with "Proves". See rule 4 in [CLAUDE.md](../../CLAUDE.md).
- **One database per test class**: a class that needs a database names
  [ScratchDatabaseFixture](Scratch/ScratchDatabaseFixture.cs) in `IClassFixture`. It creates one
  scratch database before the class's first test and drops it after the last, so classes cannot
  disturb each other or the development database. A test that needs a database of its own creates
  it with `await using`, so it is dropped even when an assertion fails. The call a test checks,
  such as a second `DisposeAsync`, is made and checked in the test body.
- **Fail, not skip**: with no connection string or no server, the database tests fail with a
  message that names the fix, so a missing database cannot pass unnoticed.
- **Cancellation token**: every asynchronous call that takes a token gets
  `TestContext.Current.CancellationToken`.
- **Secrets out of assertions**: a failed `Assert.Equal`, `Assert.Contains`, or
  `Assert.DoesNotContain` prints its arguments. So a test that compares or searches a secret stores
  the result in a local `bool` and asserts on that, and no connection string, connection string
  builder, or password is passed to an assert method. The settings tests use plain words such as
  `value-from-environment` instead of connection strings.
- **Repository files from the output folder**: the project file copies `compose.yaml` and
  `.env.example` to `RepoFiles` under the output folder, and
  [RepoFileText](RepoFiles/RepoFileText.cs) reads them there, so the tests never search for the
  repository.
- **Special characters**: line feeds and carriage returns are `const char` values built from their
  numbers with a cast, so no file holds an escape sequence for them and every file stays ASCII.
- **Literal expectations**: expected values and messages are literals, not read from the code under
  test. The one exception is the wrong-password test, which expects the "could not connect" message
  for whichever source the machine uses. `TestDatabaseSettingsTests` pins both texts as literals.
- **Boundary tests**: a scratch name is tested with one digit too few and one too many, and with a
  space or a line feed added.
- **Culture-sensitive tests**: none. Every text compare names an ordinal comparison, and numbers
  from the server are read with the invariant culture.

## Fixtures

No fixture files. The two repository files read by the tests are the committed `compose.yaml` and
`.env.example`, and the template holds no value. The guard tests use a connection string that leads
to port 1 on the loopback address, where no server listens, and that holds no password. The
wrong-password test builds its password from `wrong-` and a new GUID.

## Toolchain

- `xunit.v3` 4.0.3 runs the tests, on Microsoft Testing Platform.
- `<OutputType>Exe</OutputType>`: xUnit v3 on Microsoft Testing Platform builds the test project as
  its own executable.
- [global.json](../../global.json) sets `"test": { "runner": "Microsoft.Testing.Platform" }`.
- No VSTest packages (`Microsoft.NET.Test.Sdk`, `xunit.runner.visualstudio`).
  [CLAUDE.md](../../CLAUDE.md) explains why.
- `Microsoft.Extensions.Configuration`, `Microsoft.Extensions.Configuration.EnvironmentVariables`,
  and `Microsoft.Extensions.Configuration.UserSecrets`, each 10.0.15, for the settings reader.
- `<UserSecretsId>prompttopixels-dev</UserSecretsId>` names the user's secrets file. The id is not a
  secret. Other projects that need the same connection string are meant to carry the same id.
- Two `None` items with `Link` copy the repository files to `RepoFiles` under the output folder.
- One project reference, to `PromptToPixels.Data`. The tests use Npgsql's types through it, with no
  package reference of their own.
- Targets `net10.0` with nullable reference types and implicit usings on.

## Not covered yet

These gaps exist today. Nothing in this list is tested.

- A server that cannot be reached at all. The "could not connect" message is tested only for a
  wrong password.
- A database left behind when a run is killed. It keeps its `p2p_test_` name and can be dropped by
  hand.
- Two classes that create databases at the same moment. Only one class creates databases today.
- The settings reader on a machine with no secrets file.
- A database user without the right to create databases.
- That a second `DisposeAsync` does nothing. The test shows only that it throws nothing.
- The fixture's `DisposeAsync` when no database was created.
- That no transaction is begun, and that no member writes a connection string to a message, are
  checked by reading the code.
