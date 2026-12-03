# PromptToPixels.Data.Tests

Tests for [PromptToPixels.Data](../../src/PromptToPixels.Data/README.md), and for the two
repository files that set up the local Postgres, [compose.yaml](../../compose.yaml) and
[.env.example](../../.env.example). The scratch database tests, the runner and command tests, and
the schema tests need the local Postgres server. The tests of names, hashes, lists, the embedded
scripts, the test helpers, and the repository files run in process with no server. No test here is
in the Benchmark category. A test run starts, stops, and removes no container, because the test
command runs without asking and containers are the user's to start and stop.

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
[PromptToPixels.SchemaTool](../../src/PromptToPixels.SchemaTool/README.md) carries the same
`UserSecretsId`, so it reads the same secret.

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

Observed on 2026-12-03 on Windows, with the local Postgres running: 390 tests, all passed, none
skipped.

The tests create and drop about forty scratch databases in one run, so this project is slower than
the others. Every test that expects PostgreSQL to refuse a statement leaves one error line in the
log of the Postgres container. That is expected.

### The two failure messages

- `No connection string for the test database was found.` Neither the environment variable nor the
  user secret holds a value. Do step 3, or set the environment variable. Every test that needs the
  server fails with this message, and the in-process tests still pass.
- `Could not connect to the test database with the connection string from ...` A connection string
  was found, but creating a scratch database with it failed in Npgsql. The message names the
  source, and the two likely causes: Postgres is not running, or the password in the connection
  string differs from `POSTGRES_PASSWORD` in `.env`. The original exception is the inner exception.
  The runner and command tests create their databases without this wrapping, so they fail with
  Npgsql's own exception instead.

Neither message shows the connection string.

## What is covered

| Test class | Covers | Notable cases |
|---|---|---|
| [ScratchDatabaseNameTests](Scratch/ScratchDatabaseNameTests.cs) | `ScratchDatabaseName` | `Create` gives 41 characters with the prefix that pass the check, and two calls differ. The prefix as a literal. Three names of the exact shape pass. Sixteen texts fail: null, empty, a space, `prompttopixels`, `postgres`, `template1`, the bare prefix, 31 and 33 digits, the prefix or digits in upper case, a `g`, a space before or after, and a semicolon or apostrophe at the end. A trailing line feed fails. `EnsureValid` throws exactly `ArgumentException` naming `name`, and returns for a valid name. |
| [ScratchDatabaseGuardTests](Scratch/ScratchDatabaseGuardTests.cs) | The argument checks of `ScratchDatabase.CreateAsync` and `DropAsync`, with no server | `DropAsync` refuses `prompttopixels`, null, empty, `postgres`, `template1`, and the bare prefix, naming `name`. Null, empty, and blank connection strings are refused by both methods, naming `serverConnectionString`. With a null connection string and a bad name, `DropAsync` names `name`, so the name is checked first. |
| [TestDatabaseSettingsTests](Scratch/TestDatabaseSettingsTests.cs) | `TestDatabaseSettings`, with plain words as values | The environment value alone, both values (the environment wins), and a null, empty, or blank environment value (the secret is used). Four mixes of missing values throw with the whole literal message. `ToString` names only the source. The two constants. Both "could not connect" messages as literals, and an undefined source throws naming `source`. |
| [ScratchDatabaseTests](Scratch/ScratchDatabaseTests.cs) | `ScratchDatabase` and `TestDatabase` against the local Postgres | The fixture's database has a scratch name and is listed in `pg_database`. Its connection string reaches it (`current_database()`) and keeps the server's host, port, user, and password. The server is PostgreSQL 18. `DisposeAsync` drops a database after a connection to it was opened and closed. A second `DisposeAsync`, and one after `DropAsync`, throw nothing. Dropping a name that names no database throws nothing. A wrong password gives the "could not connect" message with SQLSTATE `28P01` inside, and neither password appears in the exception text. `ToString` is the name. |
| [ScratchDatabaseSchemaTests](Scratch/ScratchDatabaseSchemaTests.cs) | `ScratchDatabase.CreateWithSchemaAsync`, and eight creations at once | A time at offset +02:00 gives the four tables and a journal of the two scripts with their hashes and the time in UTC. The database has a scratch name, is listed, and is gone after `DisposeAsync`. Null, empty, and blank connection strings are refused, naming `serverConnectionString`. Eight `CreateAsync` calls started together all succeed with eight different names. |
| [SchemaScriptNameTests](Schema/SchemaScriptNameTests.cs) | `SchemaScriptName` | Six names of the exact shape pass, `0000-a.sql` included. Twenty texts fail: no word, three or five digits, a letter in the number, an underscore, upper case, another or no extension, two hyphens, a trailing hyphen, a dot or space inside, padding, and a folder. A trailing line feed, an Arabic-Indic digit, and a letter outside ASCII fail. `NumberOf` reads 1, 42, 9999, and 0, and refuses a bad name naming `name`. |
| [SchemaScriptTests](Schema/SchemaScriptTests.cs) | `SchemaScript` | A null name and a null text are refused by name. A bad name and an empty text are kept as given. |
| [SchemaScriptExceptionTests](Schema/SchemaScriptExceptionTests.cs) | `SchemaScriptRule` and `SchemaScriptException` | The nine rule names in order. The exception returns the five values it was given. A null script name and a null list of applied names are refused by name. |
| [SchemaScriptHashTests](Schema/SchemaScriptHashTests.cs) | `SchemaScriptHash.Compute` | Thirteen texts against literals: both line endings and a lone carriage return hash alike, also at the very end, two carriage returns and a line feed hash like two line feeds, a leading byte order mark is dropped, and one inside, a trailing space, and a trailing line feed change the hash. A letter outside ASCII pins UTF-8. Null is refused naming `text`. |
| [SchemaScriptListTests](Schema/SchemaScriptListTests.cs) | `SchemaScriptList.Order` | Mixed orders come back sorted, and the caller's list is unchanged. An empty list gives an empty list. A null list and a null entry are refused naming `scripts`. Each list rule with the script it names, an empty list of applied names, and no inner exception: bad names, empty and blank texts, three repeats, and three missing numbers. |
| [EmbeddedSchemaScriptsTests](Schema/EmbeddedSchemaScriptsTests.cs) | The embedded scripts | Exactly the two scripts, by file name and in order. They pass the list rules. Every character is a line break or printable ASCII. No skip phrase. Each hash equals its pinned literal. |
| [SkipPhrasesTests](Schema/SkipPhrasesTests.cs) | `SkipPhrases.Find`, a test helper | Ten texts: each phrase, lower case, runs of spaces, a line feed or a tab between the words, a phrase in a comment, neither phrase, and both in a fixed order. |
| [SchemaScriptRunnerTests](Schema/SchemaScriptRunnerTests.cs) | `SchemaScriptRunner.ApplyAsync` on empty scratch databases | A first run applies and records both scripts with their hashes. A second run applies nothing, and an added script alone is applied. An empty list creates nothing. A failed statement rolls back its script, stops the run, and keeps earlier scripts. A first script without the journal, a journal insert that fails, a changed script, an unknown journal row, and a pending script before an applied one are each refused by their rule. Line endings alone are no change. A bad name fails with no connection. A time at +02:00 is stored in UTC. A dropped journal fails at the second script. The argument checks. |
| [SchemaToolCommandTests](Schema/SchemaToolCommandTests.cs) | `SchemaToolCommand` | Every outcome's exact lines and exit code: usage for four kinds of wrong arguments, checked before the connection string, a missing connection string, both scripts then nothing to apply, a failed script after an applied one, three journal rules, a wrong password with `28P01`, and a server that cannot be reached. Neither password appears in the output. Null arguments and output are refused. Five pairs for `ChooseConnectionString`, and the key as a literal. |
| [SchemaShapeTests](Schema/SchemaShapeTests.cs) | The tables the scripts create, read from the catalogs | The four tables in `public` and in no other schema. All 34 columns with their type and nullability, and no other column. `job_events.id` is the only identity column, generated `ALWAYS`. The 19 constraint names, table by table. |
| [JobsConstraintTests](Schema/JobsConstraintTests.cs) | `jobs` | Each status, three other statuses, a seed of 0 and the largest `bigint`, a negative seed, seven required columns, the optional columns, a repeated id, and two values left to the application. |
| [JobStagesConstraintTests](Schema/JobStagesConstraintTests.cs) | `job_stages` | Each type with its sequence, four wrong sequences, two types outside the list, each status, three other statuses, attempt counts of 0, 3, and -1, both reasons on a failed stage, two other reasons, a reason on four other statuses, five required columns, all ten optional columns, a repeated stage, and a missing job. |
| [JobEventsConstraintTests](Schema/JobEventsConstraintTests.cs) | `job_events` | Both kinds of entry, the wrong status list for each, a type outside the list reported before the foreign key, a missing stage, a missing job, five required columns, a supplied `id` refused with `428C9`, increasing ids, and equal statuses accepted. |
| [SchemaDeleteTests](Schema/SchemaDeleteTests.cs) | The three foreign keys on delete | A job with a stage, a job with an entry, and a stage with an entry cannot be deleted. A lone job is deleted. Entries, stages, then the job, leaves no row. |
| [SchemaJournalTests](Schema/SchemaJournalTests.cs) | `schema_journal` | A valid row, six hashes of other shapes, three required columns, a repeated name, and the fixture's two rows with their hashes and the fixed time. |
| [ComposeVariablesTests](RepoFiles/ComposeVariablesTests.cs) | `ComposeVariables.Find`, a test helper | Twenty texts: each operator after a name, a nested reference, `$$` before a name or a brace, a reference without braces, repeated names, and cut-off text such as `$`, `${`, and `${A`. |
| [EnvTemplateTests](RepoFiles/EnvTemplateTests.cs) | `EnvTemplate.Parse`, a test helper | Empty text, comments and blank lines, empty and set values, trimming, a second `=`, carriage return and line feed endings, four malformed lines, and a name twice. |
| [RepoFileTextTests](RepoFiles/RepoFileTextTests.cs) | `RepoFileText.CodeLines`, a test helper | A comment line and an empty line are left out, an indented line is trimmed, an indented comment is left out, and a `#` after other text is kept. |
| [RepoFilesTests](RepoFiles/RepoFilesTests.cs) | `compose.yaml` and `.env.example`, read as text | The Compose file and the template name the same variables, all with braces. Every template value is empty, with no malformed line and no name twice. The password uses `${POSTGRES_PASSWORD:?`. Twelve decided lines are present whole. `restart`, `start_interval`, `0.0.0.0`, `/var/lib/postgresql/data`, and `deploy:` are absent. |

## Conventions

- **Names**: `Member_Condition_Expected`, for example `DropAsync_NameOfNoDatabase_ThrowsNothing`.
- **Layout**: `Scratch/` tests `Scratch/` in the source project and holds the settings reader,
  `TestDatabase`, and the two fixtures, in the namespace `PromptToPixels.Data.Tests.Scratch`.
  `Schema/` tests `Schema/` in the source project and the tables the scripts create, and holds the
  helpers `FixedTime`, `SchemaRow`, `SchemaQuery`, `SchemaAssert`, `JournalEntry`, and
  `SkipPhrases`, in the namespace `PromptToPixels.Data.Tests.Schema`. `RepoFiles/` holds the
  helpers and tests for the two repository files.
- **Comments**: every test class has a summary and an "Interview angle" remark. Every test has a
  comment that starts with "Proves". See rule 4 in [CLAUDE.md](../../CLAUDE.md).
- **Two fixtures, one database per class**: a class that needs an empty database names
  [ScratchDatabaseFixture](Scratch/ScratchDatabaseFixture.cs) in `IClassFixture`, and a class that
  tests the tables names [SchemaDatabaseFixture](Scratch/SchemaDatabaseFixture.cs), which applies
  the embedded scripts with the fixed time. Each creates one scratch database before the class's
  first test and drops it after the last, so classes cannot disturb each other or the development
  database. A test that needs a database of its own, as every runner and command test does,
  creates it with `await using`, so it is dropped even when an assertion fails.
- **One rule per refused row**: every schema test inserts its own job with a new id, starting from
  the valid row of the test data and changing one column. Every refused row breaks exactly one
  constraint, so the constraint the server names is never a matter of order. A refusal is asserted
  by its error code and by the constraint name, or the column name for a NULL.
- **Rules, not messages**: the runner and list tests assert the rule and the script names of a
  `SchemaScriptException`, never the wording of its message. The command tests compare every line
  written with literal lines.
- **Typed parameters**: every value a test sends to the server is a parameter with its type set,
  a NULL included. Table and column names come only from literals in test code.
- **One fixed time**: [FixedTime](Schema/FixedTime.cs) holds 2026-01-02 03:04:05 UTC, the time the
  fixtures and the schema tests pass to the runner and put in every time column.
- **Fail, not skip**: with no connection string or no server, the database tests fail with a
  message that names the fix, so a missing database cannot pass unnoticed.
- **Cancellation token**: every asynchronous call that takes a token gets
  `TestContext.Current.CancellationToken`.
- **Secrets out of assertions**: a failed `Assert.Equal`, `Assert.Contains`, or
  `Assert.DoesNotContain` prints its arguments. So a test that compares or searches a secret stores
  the result in a local `bool` and asserts on that, and no connection string, connection string
  builder, or password is passed to an assert method. The wrong-password command test checks both
  passwords before it compares any line. The settings tests use plain words such as
  `value-from-environment` instead of connection strings.
- **Repository files from the output folder**: the project file copies `compose.yaml` and
  `.env.example` to `RepoFiles` under the output folder, and
  [RepoFileText](RepoFiles/RepoFileText.cs) reads them there, so the tests never search for the
  repository.
- **Special characters**: line feeds, carriage returns, tabs, the byte order mark, and characters
  outside ASCII are `const char` values built from their numbers with a cast, so no file holds an
  escape sequence for them and every file stays ASCII.
- **Literal expectations**: expected values, hashes, and messages are literals, not read from the
  code under test. The one exception is the wrong-password test of `ScratchDatabaseTests`, which
  expects the "could not connect" message for whichever source the machine uses.
- **Boundary tests**: a scratch name is tested with one digit too few and one too many, a script
  hash with 63 and 65 digits, and a seed and an attempt count at 0 and at -1.
- **Culture-sensitive tests**: none. Every text compare and sort names an ordinal comparison, and
  numbers from the server are read with the invariant culture.

## Fixtures

No fixture files. The two repository files read by the tests are the committed `compose.yaml` and
`.env.example`, and the template holds no value. The schema scripts are read from the Data
assembly. The guard, runner, and command tests use a connection string that leads to port 1 on the
loopback address, where no server listens, and that holds no password. The wrong-password tests
build their password from `wrong-` and a new GUID. The wrong-password command test points at an
empty scratch database, so the command can never reach the development database.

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
  secret. PromptToPixels.SchemaTool carries the same id.
- Two `None` items with `Link` copy the repository files to `RepoFiles` under the output folder.
- One project reference, to `PromptToPixels.Data`. The tests use Npgsql's types through it, with no
  package reference of their own.
- Targets `net10.0` with nullable reference types and implicit usings on.

## Not covered yet

These gaps exist today. Nothing in this list is tested.

- A server that cannot be reached at all, for `TestDatabase`. Its "could not connect" message is
  tested only for a wrong password. The command's line for an unreachable server is tested.
- The message wrapping of `TestDatabase.CreateWithSchemaAsync`.
- A database left behind when a run is killed. It keeps its `p2p_test_` name and can be dropped by
  hand.
- Many databases created at once. One test starts eight `CREATE DATABASE` commands together, and
  the other classes create theirs in parallel. That shows on every run that the creations worked
  this time. It cannot show that they always will.
- Two runs of the runner on one database at the same moment. Nothing stops them.
- Which rule is reported when a list or a journal breaks several at once. Each test breaks one.
- `CreateWithSchemaAsync` dropping its database when applying fails. The embedded scripts cannot be
  made to fail.
- An exception that is not a `PostgresException`, or a cancellation, while a script's transaction
  is open. The written rollback covers a `PostgresException` only.
- A connection string that cannot be parsed, given to the command.
- `Program.cs` of PromptToPixels.SchemaTool. Every rule it hands on is tested through
  `SchemaToolCommand`.
- The settings reader on a machine with no secrets file.
- A database user without the right to create databases.
- That a second `DisposeAsync` does nothing. The test shows only that it throws nothing.
- The fixtures' `DisposeAsync` when no database was created.
- That no transaction is begun by the scratch database commands, that the runner sends only its
  three constant texts and the scripts' own, and that no member writes a connection string to a
  message, are checked by reading the code.
