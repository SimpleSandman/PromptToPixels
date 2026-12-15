# PromptToPixels.Data.Tests

Tests for [PromptToPixels.Data](../../src/PromptToPixels.Data/README.md), and for the two
repository files that set up the local Postgres, [compose.yaml](../../compose.yaml) and
[.env.example](../../.env.example). The scratch database tests, the runner and command tests, the
schema tests, the scaffold tests, the tests of the generated model and of what it stores, and the
job repository tests need the local Postgres server. The tests of names, hashes, lists, the embedded scripts, generated file names, the root
search, the writer, the test helpers, the project files, the catalog read check, the repository files, the job mapping,
and the repository's argument checks run in process with no server. No test here is in the Benchmark category. A test run starts, stops, and removes no container, because the test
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

3. Store the connection string as a user secret, with the same password. The secrets id lives in
   [PromptToPixels.Data.TestSupport](../PromptToPixels.Data.TestSupport/README.md), the helper
   library that reads the connection string, so the secret belongs to that project. Either open
   "Manage User Secrets" on that project in Visual Studio, if its menu offers that, and save this
   JSON:

   ```json
   { "ConnectionStrings:PromptToPixels": "Host=127.0.0.1;Port=5432;Database=prompttopixels;Username=prompttopixels;Password=<password>" }
   ```

   or run this:

   ```shell
   dotnet user-secrets set "ConnectionStrings:PromptToPixels" "Host=127.0.0.1;Port=5432;Database=prompttopixels;Username=prompttopixels;Password=<password>" --project tests\PromptToPixels.Data.TestSupport
   ```

The user secrets file is JSON under the user profile, outside the repository, and it is not
encrypted, so the password is a throwaway. Where no user secret exists, the environment variable
`ConnectionStrings__PromptToPixels` supplies the connection string. When both are set, the
environment variable wins, which is how a run on another machine supplies its own.
[PromptToPixels.SchemaTool](../../src/PromptToPixels.SchemaTool/README.md) carries the same
`UserSecretsId` as PromptToPixels.Data.TestSupport, so it reads the same secret.

### Run the tests

The everyday run of every test project, from the repository root:

```shell
dotnet test --filter-not-trait "Category=Benchmark" --max-parallel-test-modules 1
```

Only this project:

```shell
dotnet test --project tests/PromptToPixels.Data.Tests/PromptToPixels.Data.Tests.csproj --filter-not-trait "Category=Benchmark"
```

The `Benchmark` category is for tests that load and unload models on the real GPU. This project
has none, so the filter leaves its count unchanged. The filter syntax and the Benchmark guard are
described in the [Harness.Tests README](../PromptToPixels.Harness.Tests/README.md#how-to-run).

Observed on 2026-12-15 on Windows, with the local Postgres running: 727 tests, all passed, none
skipped.

The tests create and drop 65 scratch databases in one run, 25 for the class fixtures and 40 in
single tests, so this project is slower than the others. That number is counted from the code, not
measured. Every test that expects PostgreSQL to refuse a statement leaves one error line in the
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
  Npgsql's own exception instead, and so do the scaffold tests that create a database of their own.

Neither message shows the connection string.

## What is covered

| Test class | Covers | Notable cases |
|---|---|---|
| [ScratchDatabaseNameTests](Scratch/ScratchDatabaseNameTests.cs) | `ScratchDatabaseName` | `Create` gives 41 characters with the prefix that pass the check, and two calls differ. The prefix as a literal. Three names of the exact shape pass. Sixteen texts fail: null, empty, a space, `prompttopixels`, `postgres`, `template1`, the bare prefix, 31 and 33 digits, the prefix or digits in upper case, a `g`, a space before or after, and a semicolon or apostrophe at the end. A trailing line feed fails. `EnsureValid` throws exactly `ArgumentException` naming `name`, and returns for a valid name. |
| [ScratchDatabaseGuardTests](Scratch/ScratchDatabaseGuardTests.cs) | The argument checks of `ScratchDatabase.CreateAsync` and `DropAsync`, with no server | `DropAsync` refuses `prompttopixels`, null, empty, `postgres`, `template1`, and the bare prefix, naming `name`. Null, empty, and blank connection strings are refused by both methods, naming `serverConnectionString`. With a null connection string and a bad name, `DropAsync` names `name`, so the name is checked first. |
| [TestDatabaseSettingsTests](Scratch/TestDatabaseSettingsTests.cs) | `TestDatabaseSettings` from PromptToPixels.Data.TestSupport, with plain words as values | The environment value alone, both values (the environment wins), and a null, empty, or blank environment value (the secret is used). Four mixes of missing values throw with the whole literal message. `ToString` names only the source. The two constants. Both "could not connect" messages as literals, and an undefined source throws naming `source`. |
| [ScratchDatabaseTests](Scratch/ScratchDatabaseTests.cs) | `ScratchDatabase` and `TestDatabaseFactory` against the local Postgres | The fixture's database has a scratch name and is listed in `pg_database`. Its connection string reaches it (`current_database()`) and keeps the server's host, port, user, and password. The server is PostgreSQL 18. `DisposeAsync` drops a database after a connection to it was opened and closed. A second `DisposeAsync`, and one after `DropAsync`, throw nothing. Dropping a name that names no database throws nothing. A wrong password gives the "could not connect" message with SQLSTATE `28P01` inside, and neither password appears in the exception text. `ToString` is the name. |
| [ScratchDatabaseSchemaTests](Scratch/ScratchDatabaseSchemaTests.cs) | `ScratchDatabase.CreateWithSchemaAsync`, and eight creations at once | A time at offset +02:00 gives the four tables and a journal of the two scripts with their hashes and the time in UTC. The database has a scratch name, is listed, and is gone after `DisposeAsync`. Null, empty, and blank connection strings are refused, naming `serverConnectionString`. Eight `CreateAsync` calls started together all succeed with eight different names. |
| [CatalogReadCheckTests](Scratch/CatalogReadCheckTests.cs) | `CatalogReadCheck`, a test helper, and every C# file of the test sources | Six single lines: the catalog's name with the filter `WHERE datname = @name` is not reported, and the name alone, in upper case, with `LIKE`, or with the filter in lower case is. A line with the filter but without the name is not. The rule is per line. Carriage return and line feed endings give lines 2 and 4 in order. `NamingLines` finds reads with and without the filter in any case, and empty lines count for the numbers. Six paths for `IsScanned`: a `.cs` file, one under `bin`, one deeper under `obj`, one under a folder named `Cabinet`, a `.json` file, and a file named `bin.cs`. No test source outside `bin` and `obj` reads the catalog without the filter, and the same scan finds at least one read. |
| [SchemaScriptNameTests](Schema/SchemaScriptNameTests.cs) | `SchemaScriptName` | Six names of the exact shape pass, `0000-a.sql` included. Twenty texts fail: no word, three or five digits, a letter in the number, an underscore, upper case, another or no extension, two hyphens, a trailing hyphen, a dot or space inside, padding, and a folder. A trailing line feed, an Arabic-Indic digit, and a letter outside ASCII fail. `NumberOf` reads 1, 42, 9999, and 0, and refuses a bad name naming `name`. |
| [SchemaScriptTests](Schema/SchemaScriptTests.cs) | `SchemaScript` | A null name and a null text are refused by name. A bad name and an empty text are kept as given. |
| [SchemaScriptExceptionTests](Schema/SchemaScriptExceptionTests.cs) | `SchemaScriptRule` and `SchemaScriptException` | The nine rule names in order. The exception returns the five values it was given. A null script name and a null list of applied names are refused by name. |
| [SchemaScriptHashTests](Schema/SchemaScriptHashTests.cs) | `SchemaScriptHash.Compute` | Thirteen texts against literals: both line endings and a lone carriage return hash alike, also at the very end, two carriage returns and a line feed hash like two line feeds, a leading byte order mark is dropped, and one inside, a trailing space, and a trailing line feed change the hash. A letter outside ASCII pins UTF-8. Null is refused naming `text`. |
| [SchemaScriptListTests](Schema/SchemaScriptListTests.cs) | `SchemaScriptList.Order` | Mixed orders come back sorted, and the caller's list is unchanged. An empty list gives an empty list. A null list and a null entry are refused naming `scripts`. Each list rule with the script it names, an empty list of applied names, and no inner exception: bad names, empty and blank texts, three repeats, and three missing numbers. |
| [EmbeddedSchemaScriptsTests](Schema/EmbeddedSchemaScriptsTests.cs) | The embedded scripts | Exactly the two scripts, by file name and in order. They pass the list rules. Every character is a line break or printable ASCII. No skip phrase. Each hash equals its pinned literal. |
| [SkipPhrasesTests](Schema/SkipPhrasesTests.cs) | `SkipPhrases.Find`, a test helper | Ten texts: each phrase, lower case, runs of spaces, a line feed or a tab between the words, a phrase in a comment, neither phrase, and both in a fixed order. |
| [SchemaScriptRunnerTests](Schema/SchemaScriptRunnerTests.cs) | `SchemaScriptRunner.ApplyAsync` on empty scratch databases | A first run applies and records both scripts with their hashes. A second run applies nothing, and an added script alone is applied. An empty list creates nothing. A failed statement rolls back its script, stops the run, and keeps earlier scripts. A first script without the journal, a journal insert that fails, a changed script, an unknown journal row, and a pending script before an applied one are each refused by their rule. Line endings alone are no change. A bad name fails with no connection. A time at +02:00 is stored in UTC. A dropped journal fails at the second script. The argument checks. |
| [SchemaToolCommandTests](Schema/SchemaToolCommandTests.cs) | `SchemaToolCommand`, its arguments and `apply` | Every outcome's exact lines and exit code: usage for six kinds of wrong arguments, checked before the connection string, a missing connection string, both scripts then nothing to apply, a failed script after an applied one, three journal rules, a wrong password with `28P01`, and a server that cannot be reached. Neither password appears in the output. Null arguments and output, and a null or empty start folder, are refused. Five pairs for `ChooseConnectionString`, and the key as a literal. |
| [SchemaShapeTests](Schema/SchemaShapeTests.cs) | The tables the scripts create, read from the catalogs | The four tables in `public` and in no other schema. All 34 columns with their type and nullability, and no other column. `job_events.id` is the only identity column, generated `ALWAYS`. The 19 constraint names, table by table. |
| [JobsConstraintTests](Schema/JobsConstraintTests.cs) | `jobs` | Each status, three other statuses, a seed of 0 and the largest `bigint`, a negative seed, seven required columns, the optional columns, a repeated id, and two values left to the application. |
| [JobStagesConstraintTests](Schema/JobStagesConstraintTests.cs) | `job_stages` | Each type with its sequence, four wrong sequences, two types outside the list, each status, three other statuses, attempt counts of 0, 3, and -1, both reasons on a failed stage, two other reasons, a reason on four other statuses, five required columns, all ten optional columns, a repeated stage, and a missing job. |
| [JobEventsConstraintTests](Schema/JobEventsConstraintTests.cs) | `job_events` | Both kinds of entry, the wrong status list for each, a type outside the list reported before the foreign key, a missing stage, a missing job, five required columns, a supplied `id` refused with `428C9`, increasing ids, and equal statuses accepted. |
| [SchemaDeleteTests](Schema/SchemaDeleteTests.cs) | The three foreign keys on delete | A job with a stage, a job with an entry, and a stage with an entry cannot be deleted. A lone job is deleted. Entries, stages, then the job, leaves no row. |
| [SchemaJournalTests](Schema/SchemaJournalTests.cs) | `schema_journal` | A valid row, six hashes of other shapes, three required columns, a repeated name, and the fixture's two rows with their hashes and the fixed time. |
| [GeneratedFileTests](Scaffolding/GeneratedFileTests.cs) | `GeneratedFile` | A null, empty, or blank name, a name with `/` or `\`, and `.` and `..` are refused naming `name`. A null text is refused and an empty one kept. Both values come back unchanged, a carriage return and line feed included. |
| [ModelScaffolderTests](Scaffolding/ModelScaffolderTests.cs) | `ModelScaffolder` against the local Postgres | The four constants. Exactly `Job.cs`, `JobEvent.cs`, `JobStage.cs`, and `PromptToPixelsDbContext.cs`, in that order. Each file holds the model namespace and a partial class of its name, and the context holds `OnModelCreatingPartial`. No file holds `OnConfiguring`, `UseNpgsql`, a connection string keyword, the scratch prefix, the test password, the journal, or a mapping attribute. `Job.cs` holds `string? RequestedBy`. A second scaffold through `ScaffoldAsync` gives the same names and texts. `ScaffoldDatabase` and `ScaffoldAsync` refuse a null, empty, or blank connection string, and `ScaffoldAndDropAsync` refuses a null database, naming `database`. |
| [RepositoryLocatorTests](Scaffolding/RepositoryLocatorTests.cs) | `RepositoryLocator` | The three constants. The marker in the start folder, two levels up, and in two folders above, where the nearer wins. A trailing separator. Null when nothing is found. A marker in the filesystem root returns the root as written. The argument checks. A real search from the test output folder finds the Data project file. |
| [GeneratedModelWriterTests](Scaffolding/GeneratedModelWriterTests.cs) | `GeneratedModelWriter.Write` on the real file system | Six argument checks and two names equal with case ignored, each creating nothing. A missing folder two levels down is created. Exact bytes: UTF-8, no byte order mark, line endings kept. A longer file is replaced, and an empty text gives zero bytes. Both lists in ordinal order. An existing file is reported and kept, a file in other case is not reported, and a subfolder is not touched. A second identical write changes nothing. |
| [SchemaToolScaffoldCommandTests](Scaffolding/SchemaToolScaffoldCommandTests.cs) | The `scaffold` command, in temporary roots | Two runs write the four files, equal to a fresh scaffold, with the same bytes the second time, and no path, backslash, or scratch name in the output. An old file is reported and kept, with exit code 1. No connection string, no root, and no Data project file each give their line alone and exit code 2, checked in that order. A server that cannot be reached and a wrong password with `28P01` give exit code 1 and write nothing, and neither password appears. |
| [TempRepositoryTests](Scaffolding/TempRepositoryTests.cs) | `TempRepository`, a test helper | A search from its start folder stops at its own root. Without the Data project file, only the solution file is there. `Dispose` removes the root. |
| [ScaffoldLeftoverTests](Scaffolding/ScaffoldLeftoverTests.cs) | That `ScaffoldAndDropAsync` and `ScaffoldAsync` drop their scratch database, checked by name | A database the test created is in the catalog by name before `ScaffoldAndDropAsync` and gone after it, and the test's own disposal afterwards throws nothing. The name `ScaffoldAsync` reports has the scratch shape, and no database has it afterwards. |
| [PackageReferenceCheckTests](Scaffolding/PackageReferenceCheckTests.cs) | `PackageReferenceCheck`, a test helper, and four project files | Eight literal project texts for the private form and two for a plain reference. Data references the design package privately, and SchemaTool and Data.Tests reference it plainly. The Api project file holds no `PackageReference` at all, so no design package either. |
| [GeneratedModelComparisonTests](Persistence/GeneratedModelComparisonTests.cs) | `GeneratedModelComparison`, a test helper | Equal and empty lists. Missing, extra, and changed files, with the first different line, also when one text has a line more. Five line ending forms and a leading byte order mark on either side are no difference. A byte order mark inside a line, a trailing space, and a missing final line ending are. Three differences sorted by name, names in other case, null lists, and `Normalize` itself. |
| [GeneratedModelFolderTests](Persistence/GeneratedModelFolderTests.cs) | `GeneratedModelFolder.Read`, a test helper | A missing folder reads as empty. Files sorted by name with their texts, and a subfolder left out. A file with a byte order mark compares equal. |
| [GeneratedModelDriftTests](Persistence/GeneratedModelDriftTests.cs) | The files in `src/PromptToPixels.Data/Persistence/Generated` | They equal a fresh scaffold. A failure names the command to run and lists the differences. |
| [GeneratedContextTests](Persistence/GeneratedContextTests.cs) | The generated `PromptToPixelsDbContext` against the local Postgres | A context from options with `UseNpgsql` counts zero rows in each entity set. The model maps the catalog's 31 table and column pairs plus `jobs.xmin`: 32 pairs. Its tables are exactly the three job tables. |
| [DataPublicSurfaceTests](Persistence/DataPublicSurfaceTests.cs) | The public surface of the Data assembly | No public or protected signature names the design package's assembly. As a control, the same scan finds EF Core. |
| [PersistenceRowsTests](Persistence/PersistenceRowsTests.cs) | `PersistenceRows`, a test helper | The job and its three stages against literals, every optional value empty. A stored job gives one job row and three stage rows. Two reads of `xmin` agree, a touch by SQL changes one row and moves `xmin`, and a touch of an unknown id changes none. |
| [JsonMeaningTests](Persistence/JsonMeaningTests.cs) | `JsonMeaning`, a test helper | The same text, keys in another order, another value, an array in another order, and JSON null against itself and against an empty object. |
| [JobTokenModelTests](Persistence/JobTokenModelTests.cs) | The concurrency token in the model | `Job.Xmin` is a public `uint`, maps to the column `xmin`, is a concurrency token, and is generated on add and update. `Job` has exactly one token, and `JobStage` and `JobEvent` have none. |
| [JobTokenSaveTests](Persistence/JobTokenSaveTests.cs) | `Job.Xmin` around a save | After an insert, a load, and an update, the entity holds the row's `xmin`, and a second save of the same context succeeds. A value assigned again saves nothing and leaves `xmin` (observed). A property marked modified updates the row. Two plain updates in one transaction keep one `xmin`, and two saves of a context in one transaction give two values (observed). |
| [JobTokenConflictTests](Persistence/JobTokenConflictTests.cs) | Conflicts on the job row | An out-of-date token throws `DbUpdateConcurrencyException`. Changes to two different stages from two contexts both succeed and leave `xmin`. With the job row updated in both saves, the second fails as a whole. A fresh load after a conflict saves. An attached job with an old token fails, and with the current one succeeds. A replaced original value of the token is the one compared (observed). A save for a job whose rows were deleted by SQL throws `DbUpdateConcurrencyException`. |
| [StoredJsonTests](Persistence/StoredJsonTests.cs) | The three `jsonb` columns of a stage | An object comes back with the same meaning in other text, on each column. A duplicate key keeps its last value. A C# null is SQL NULL, and the text `null` is JSON null. Three texts that are not JSON are refused with `22P02` inside a `DbUpdateException`, and nothing is stored. |
| [StoredTimeTests](Persistence/StoredTimeTests.cs) | The six `timestamptz` columns of the model | Each returns a Utc time with its kind and ticks. Local and Unspecified are refused with a `DbUpdateException` around an `ArgumentException` (observed). A seventh digit is cut (observed), and whole microseconds come back unchanged. |
| [StoredEnumTextTests](Jobs/StoredEnumTextTests.cs) | The four text classes in `Jobs/`, with no server | Each member to its literal text and back. The empty text, a known text with an upper-case first letter, and a text of another mapping are refused, and so are null, naming `text`, and the value 999. Every defined member round-trips, so a member added later fails until it gets a text. |
| [StoredTimeConversionTests](Jobs/StoredTimeConversionTests.cs) | `StoredTime`, with no server | Kind Utc, and the same instant for a time at +02:00. Ticks that end in 1, 5, or 9 are cut, never rounded, and whole microseconds are kept. Local and Unspecified are refused. The smallest and the largest value convert both ways, and whole microseconds survive both directions. |
| [JobMappingTests](Jobs/JobMappingTests.cs) | `JobMapping`, on plain objects | A new job's rows against literals, with `Xmin` at 0 and the payloads null. Entry rows for a job entry and a stage entry, with no navigation set, the eight entries of a whole run in order, and an unknown kind refused. A snapshot from stage rows in reverse order, with the token from `Xmin`. Four unreadable rows refused. `Apply` sets the changeable values, keeps the fixed columns and the payloads, and refuses rows without one stage. |
| [StoredJobExceptionTests](Jobs/StoredJobExceptionTests.cs) | `StoredJobException` | The job id and the inner exception come back. The type is sealed and derives directly from `Exception`. |
| [JobStoreRegistrationTests](Jobs/JobStoreRegistrationTests.cs) | `AddJobStore`, through a real service provider, on a scratch database | The repository resolves to `JobRepository`, the same instance twice. The context factory resolves. Its contexts' execution strategy does not retry. With no clock registered the clock is `TimeProvider.System`, and a fake clock registered first is kept. A null service collection names `services`, and a null, empty, or blank connection string names `connectionString`. A job added and read through the resolved repository gives an equal capture. |
| [TestContextFactoryTests](Jobs/TestContextFactoryTests.cs) | `TestContextFactory`, a test helper | Each of the two methods returns a new context on each call and counts it. |
| [JobRepositoryGuardTests](Jobs/JobRepositoryGuardTests.cs) | The argument checks of `JobRepository`, with no server | A null factory, clock, or job, each naming its parameter. A job with a token given to `AddAsync`, and one without a token given to `SaveAsync`, are refused before any context is made, and the job is unchanged. |
| [JobRepositoryAddTests](Jobs/JobRepositoryAddTests.cs) | `AddAsync` | The job row and three pending stage rows, by SQL. The token equals `xmin`, and the entries are emptied. `updated_at` is the clock's time, cut. The eight entries of a whole run are stored in the order the job recorded them, compared by position: the order probe. The payload columns stay NULL. A load gives the same capture. |
| [JobRepositoryGetTests](Jobs/JobRepositoryGetTests.cs) | `GetAsync` | Null for an unknown id. No pending entries. The token equals `xmin`. A cancelled job with a requester, stored by SQL. Stage rows inserted in reverse come back in order. Two stage rows give `StoredJobException` with the `ArgumentException` of `Restore` inside. |
| [JobRepositorySaveTests](Jobs/JobRepositorySaveTests.cs) | `SaveAsync` | New values, the two new entries in recorded order, and the new token. A save with nothing changed, and a second save with the clock not advanced, still move `xmin`. Two saves in a row. `updated_at` cut. Earlier entries keep their ids and values. Payload values written by SQL are kept, the JSON compared by value. A cancelled job stored by SQL survives a load, a save, and a load. Each call asks for one context. |
| [JobRepositoryConflictTests](Jobs/JobRepositoryConflictTests.cs) | Conflicts through the repository | A copy saved after another copy, two copies that change different stages from a state set up by SQL, a row touched by SQL, and rows deleted by SQL each give `JobConcurrencyException` and store nothing. A fresh load after a conflict saves. A stage row deleted by SQL gives `StoredJobException`. |
| [JobRepositoryAtomicityTests](Jobs/JobRepositoryAtomicityTests.cs) | All or nothing in one writing call | With a test constraint that refuses an entry about the job, an add and a save each throw `DbUpdateException` with SQLSTATE `23514` inside. No row of the add is stored, the save leaves the rows and `xmin` as they were, and the job is unchanged. |
| [JobRoundTripTests](Jobs/JobRoundTripTests.cs) | The repository as a round trip | Fifteen states, each with an equal capture after a load and the stored texts as literals. Three runs saved and loaded after every change. A save changes only the token and the entry list. Times with a seventh digit. |
| [ComposeVariablesTests](RepoFiles/ComposeVariablesTests.cs) | `ComposeVariables.Find`, a test helper | Twenty texts: each operator after a name, a nested reference, `$$` before a name or a brace, a reference without braces, repeated names, and cut-off text such as `$`, `${`, and `${A`. |
| [EnvTemplateTests](RepoFiles/EnvTemplateTests.cs) | `EnvTemplate.Parse`, a test helper | Empty text, comments and blank lines, empty and set values, trimming, a second `=`, carriage return and line feed endings, four malformed lines, and a name twice. |
| [RepoFileTextTests](RepoFiles/RepoFileTextTests.cs) | `RepoFileText.CodeLines`, a test helper | A comment line and an empty line are left out, an indented line is trimmed, an indented comment is left out, and a `#` after other text is kept. |
| [RepoFilesTests](RepoFiles/RepoFilesTests.cs) | `compose.yaml` and `.env.example`, read as text | The Compose file and the template name the same variables, all with braces. Every template value is empty, with no malformed line and no name twice. The password uses `${POSTGRES_PASSWORD:?`. Twelve decided lines are present whole. `restart`, `start_interval`, `0.0.0.0`, `/var/lib/postgresql/data`, and `deploy:` are absent. |

## Conventions

- **Names**: `Member_Condition_Expected`, for example `DropAsync_NameOfNoDatabase_ThrowsNothing`.
- **Layout**: `Scratch/` tests `Scratch/` in the source project, the settings reader, and the
  catalog reads of the test sources, and holds the two fixtures and `CatalogReadCheck`, in the
  namespace `PromptToPixels.Data.Tests.Scratch`.
  `Schema/` tests `Schema/` in the source project and the tables the scripts create, and holds the
  helpers `SchemaRow`, `SchemaQuery`, `SchemaAssert`, `JournalEntry`, and
  `SkipPhrases`, in the namespace `PromptToPixels.Data.Tests.Schema`. The database helpers
  `TestDatabaseSettings`, `TestDatabaseSource`, `TestDatabaseFactory`, and `FixedTime` come from
  [PromptToPixels.Data.TestSupport](../PromptToPixels.Data.TestSupport/README.md), in the
  namespace `PromptToPixels.Data.TestSupport`. `Scaffolding/` tests
  `Scaffolding/` in the source project and the `scaffold` command, and holds
  `ScaffoldedModelFixture`, `TempRepository`, and `PackageReferenceCheck`, in the namespace
  `PromptToPixels.Data.Tests.Scaffolding`.
  `Persistence/` tests the generated model, its hand-written half, and what it stores, and holds
  `GeneratedModelComparison`, `GeneratedModelFolder`, `PublicSurface`, `PersistenceRows`, and
  `JsonMeaning`, in the namespace `PromptToPixels.Data.Tests.Persistence`. `RepoFiles/` holds the helpers and tests for the two
  repository files. `Jobs/` tests `Jobs/` in the source project and holds `TestContextFactory`,
  `StoredJobState`, and `RepositoryStates`, in the namespace `PromptToPixels.Data.Tests.Jobs`. The
  job helpers `JobTestData`, `JobScenario`, and `JobCapture` come from
  [PromptToPixels.TestSupport](../PromptToPixels.TestSupport/README.md), and the files call them by
  their class name.
- **Repository tests**: a test holds the repository as `IJobRepository`, made from a
  `TestContextFactory` on the class's database and a `FakeTimeProvider` with a start time the test
  chooses. It compares two jobs through `JobCapture` and checks stored values by SQL. The files in
  `Jobs/` name the generated entities through the aliases `StoredJob`, `StoredJobStage`, and
  `StoredJobEvent`, so `Job` always means the Domain type. Each test stores a job of its own. One
  class changes its database: `JobRepositoryAtomicityTests` adds a CHECK constraint to
  `job_events` in its own scratch database, which no other class uses.
- **Comments**: every test class has a summary and an "Interview angle" remark. Every test has a
  comment that starts with "Proves". See rule 4 in [CLAUDE.md](../../CLAUDE.md).
- **Two database fixtures, one database per class**: a class that needs an empty database names
  [ScratchDatabaseFixture](Scratch/ScratchDatabaseFixture.cs) in `IClassFixture`, and a class that
  tests the tables names [SchemaDatabaseFixture](Scratch/SchemaDatabaseFixture.cs), which applies
  the embedded scripts with the fixed time. Each creates one scratch database before the class's
  first test and drops it after the last, so classes cannot disturb each other or the development
  database. A test that needs a database of its own, as every runner and command test does,
  creates it with `await using`, so it is dropped even when an assertion fails. A class that needs
  the files of a fresh scaffold names [ScaffoldedModelFixture](Scaffolding/ScaffoldedModelFixture.cs),
  described under Fixtures.
- **A temporary root for every scaffold that can reach a server**: the `scaffold` command writes
  into the repository root it finds. A test that runs it with a connection string that can connect
  starts it from the start folder of a [TempRepository](Scaffolding/TempRepository.cs): a folder
  under the test output folder, named `scaffold-command-` and a new GUID, with an empty
  `PromptToPixels.slnx` of its own, so the search stops there. Its constructor runs the real
  search and throws when it does not stop at its own root, and `Dispose` removes the folder. A test
  that expects no root starts from the filesystem root with the connection string that leads
  nowhere, and every `apply` test passes the filesystem root too. Both rest on one assumption: the
  filesystem root holds no `PromptToPixels.slnx`. No test creates, changes, or deletes anything
  under `src/`. The drift test, the real root search, and the project file tests only read there.
- **Catalog reads by name**: no test reads the server's whole catalog of databases. Every read of
  it asks for one database by name, with `WHERE datname = @name` on the same line, so it sees
  nothing of the scratch databases that other classes create and drop at the same time.
  [CatalogReadCheckTests](Scratch/CatalogReadCheckTests.cs) keeps it so by scanning the test
  sources, and the assembly has no collection definition.
- **Generated text stays out of the log**: no generated text, and no bytes made from it, is passed
  to an assert method. Each check on it goes into a local `bool` first, and the failure message
  names the file and the fragment. `GeneratedModelComparison` reports file names and line numbers
  only, so the drift test's failure message never holds generated text.
- **One rule per refused row**: every schema test inserts its own job with a new id, starting from
  the valid row of the test data and changing one column. Every refused row breaks exactly one
  constraint, so the constraint the server names is never a matter of order. A refusal is asserted
  by its error code and by the constraint name, or the column name for a NULL.
- **Rules, not messages**: the runner and list tests assert the rule and the script names of a
  `SchemaScriptException`, never the wording of its message. The command tests compare every line
  written with literal lines. The persistence tests assert an exception's type and, for a
  `PostgresException`, its SQLSTATE, never the message of an exception from EF Core or Npgsql.
- **Write through EF Core, check by SQL**: the persistence tests write and read through contexts
  from `PersistenceRows.CreateContext`, read a stored value back with a second context, so nothing
  comes from another context's memory, and check stored values by SQL through `SchemaQuery`, on a
  connection of its own.
- **One job per test**: each persistence test makes a job id of its own, so the tests of one class
  do not meet in the class's shared database.
- **JSON by meaning**: a `jsonb` value read back is compared with
  [JsonMeaning](Persistence/JsonMeaning.cs), never as text, and the result goes into a local
  `bool`, so a failure never prints the JSON.
- **Observation tests**: a test of behavior that no documentation page describes. It lists the
  possible results, asserts the one that was seen, and its comment says which result was seen, on
  which date, and with which versions of EF Core, Npgsql, and PostgreSQL, and that the behavior is
  observed, not documented. Such a test compares exception types with `GetType()`, so a failure
  prints type names only.
- **Typed parameters**: every value a test sends to the server is a parameter with its type set,
  a NULL included. Table and column names come only from literals in test code.
- **One fixed time**: [FixedTime](../PromptToPixels.Data.TestSupport/FixedTime.cs) holds 2026-01-02 03:04:05 UTC, the time the
  fixtures and the schema tests pass to the runner and put in every time column.
- **Fail, not skip**: with no connection string or no server, the database tests fail with a
  message that names the fix, so a missing database cannot pass unnoticed.
- **Cancellation token**: every asynchronous call that takes a token gets
  `TestContext.Current.CancellationToken`.
- **Secrets out of assertions**: a failed `Assert.Equal`, `Assert.Contains`, or
  `Assert.DoesNotContain` prints its arguments. So a test that compares or searches a secret stores
  the result in a local `bool` and asserts on that, and no connection string, connection string
  builder, or password is passed to an assert method. The two wrong-password command tests check
  both passwords before they compare any line. The settings tests use plain words such as
  `value-from-environment` instead of connection strings.
- **Repository files from the output folder**: the project file copies `compose.yaml` and
  `.env.example` to `RepoFiles` under the output folder, and
  [RepoFileText](RepoFiles/RepoFileText.cs) reads them there, so the tests of those two files
  never search for the repository. The drift test, the real root search, and the project file
  tests do search for it with `RepositoryLocator`, and only read there.
- **Special characters**: line feeds, carriage returns, tabs, the byte order mark, and characters
  outside ASCII are `const char` values built from their numbers with a cast, so no file holds an
  escape sequence for them and every file stays ASCII.
- **Literal expectations**: expected values, hashes, and messages are literals, not read from the
  code under test. There are two exceptions. The wrong-password test of `ScratchDatabaseTests`
  expects the "could not connect" message for whichever source the machine uses. The drift test,
  the second-scaffold test, and the first scaffold command test compare files with a fresh
  scaffold from the same code, because the generated text is not written out as a literal.
- **Boundary tests**: a scratch name is tested with one digit too few and one too many, a script
  hash with 63 and 65 digits, and a seed and an attempt count at 0 and at -1.
- **Culture-sensitive tests**: none. Every text compare and sort names an ordinal comparison, and
  numbers from the server are read with the invariant culture.

## Fixtures

No fixture files. The two repository files read by the tests are the committed `compose.yaml` and
`.env.example`, and the template holds no value. The schema scripts are read from the Data
assembly. The guard, runner, and command tests use a connection string that leads to port 1 on the
loopback address, where no server listens, and that holds no password. The wrong-password tests
build their password from `wrong-` and a new GUID. The two wrong-password command tests point at an
empty scratch database, so the command can never reach the development database.

[ScaffoldedModelFixture](Scaffolding/ScaffoldedModelFixture.cs) is a class fixture, not a file. It
creates a scratch database with the schema, scaffolds the model from it once for the class, keeps
the generated files in memory, and drops the database before the first test runs. The scaffold
command tests write only into temporary roots under the test output folder. The persistence tests
build their jobs in code with [PersistenceRows](Persistence/PersistenceRows.cs), from the same
values as the schema test rows, so no fixture file holds them. The repository tests build their
jobs with `JobTestData` and [RepositoryStates](Jobs/RepositoryStates.cs), through the job's own
methods. The number of scratch databases a run creates, 65, is given under How to run. The project texts of
the package reference tests are literals in the test code.

## Toolchain

- `xunit.v3` 4.0.3 runs the tests, on Microsoft Testing Platform.
- `<OutputType>Exe</OutputType>`: xUnit v3 on Microsoft Testing Platform builds the test project as
  its own executable.
- [global.json](../../global.json) sets `"test": { "runner": "Microsoft.Testing.Platform" }`.
- No VSTest packages (`Microsoft.NET.Test.Sdk`, `xunit.runner.visualstudio`).
  [CLAUDE.md](../../CLAUDE.md) explains why.
- No `UserSecretsId` and no configuration package: the settings reader and the secrets id are in
  [PromptToPixels.Data.TestSupport](../PromptToPixels.Data.TestSupport/README.md).
- Two `None` items with `Link` copy the repository files to `RepoFiles` under the output folder.
- Four project references: `PromptToPixels.Data`, through which the tests use Npgsql's and EF
  Core's types, `PromptToPixels.Domain`,
  [PromptToPixels.Data.TestSupport](../PromptToPixels.Data.TestSupport/README.md) for the database
  helpers, and [PromptToPixels.TestSupport](../PromptToPixels.TestSupport/README.md) for the job
  helpers.
- `Microsoft.Extensions.TimeProvider.Testing` 10.11.0 provides `FakeTimeProvider`, the clock the
  repository tests give the repository.
- `Microsoft.EntityFrameworkCore.Design` 10.0.15, a plain reference. Data references the design
  package privately, so it does not flow here, and the tests run Data's scaffolding code, so this
  project brings the package itself.
- Targets `net10.0` with nullable reference types and implicit usings on.

## Not covered yet

These gaps exist today. Nothing in this list is tested.

- A server that cannot be reached at all, for `TestDatabaseFactory`. Its "could not connect"
  message is tested only for a wrong password. The command's line for an unreachable server is
  tested.
- The message wrapping of `TestDatabaseFactory.CreateWithSchemaAsync`.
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
- `ModelScaffolder.ScaffoldAndDropAsync` dropping its scratch database when scaffolding throws. No
  test makes the scaffold throw.
- The `ScaffoldAsync` test of `ScaffoldLeftoverTests` never sees its database exist, because the
  database is created and dropped inside the call. For the drop itself it rests on the
  `ScaffoldAndDropAsync` test, which sees its own database before and after.
- `CatalogReadCheckTests` reads source text, so a query whose catalog name is built from pieces at
  run time passes it.
- The form of the guard's failure message: each hit as the path from the repository root with
  forward slashes, a colon, and the line number, one hit on a line, and no source text.
- The `InvalidOperationException` of `ModelScaffolder` for a provider assembly that names no
  design-time services.
- The `scaffold` command's line for a failed schema script, which the embedded scripts cannot
  reach.
- That the `scaffold` command lets any exception other than a failed script or an Npgsql error
  pass.
- An Npgsql error that the scaffolder itself throws after the scratch database exists.
- `GeneratedModelComparison.Compare` with a name twice in one list. Each list is taken to hold a
  name once.
- That `ModelScaffolder` writes no file and nothing to the console and puts no connection string
  into a message of its own, and that the scaffolding code names no type from a namespace that ends
  in `.Internal`, are checked by reading the code and by the build.
- A delete with an out-of-date token. Only updates are tested.
- The `AutoSavepointsEnabled` setting switched off. Every transaction test runs with the default.
- `Update` of a job that no context loaded. Only `Attach` is tested.
- JSON that is not an object at the top level, or that holds characters outside ASCII or escape
  sequences.
- Times far from the fixed time, such as `DateTime.MinValue` and `DateTime.MaxValue`.
- The entity's `Xmin` after a save that failed.
- That the hand-written files hold no attribute, no column name, and no column type, and that
  `JobStage` and `JobEvent` have no hand-written half, are checked by reading the code.
- Exceptions that pass through the repository unchanged: a `DbUpdateException` other than a
  refused entry row, a failed connection, and a cancellation. Only a refused entry row is tested,
  in `JobRepositoryAtomicityTests`.
- A job row that disappears between the load and the update of one save.
- A duplicate id on an add.
- A commit whose result never arrives.
- That each call reads the clock once, that `GetAsync` begins no transaction, and that no context
  or transaction lives from one call to the next, are checked by reading the code.
- The texts of the messages of `StoredJobException`, of the mapping refusals, and of the
  repository's argument checks. The tests pin types and parameter names only.
