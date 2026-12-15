# PromptToPixels.Data

The data project. It holds the numbered schema scripts that create the database's tables, the
runner that applies them and records each one in a journal, the EF Core model generated from those
tables and the code that generates it, the logic of the console tool's two commands, the code
that creates and drops scratch databases on a PostgreSQL server, and the job repository that
stores and loads a [Domain](../PromptToPixels.Domain/README.md) job through that model. Its callers
are [PromptToPixels.SchemaTool](../PromptToPixels.SchemaTool/README.md),
[PromptToPixels.Api](../PromptToPixels.Api/README.md), which registers the job store with
`AddJobStore` and stores and loads jobs through the repository, and
[PromptToPixels.Data.Tests](../../tests/PromptToPixels.Data.Tests/README.md).

## Status

- Two schema scripts create the journal table `schema_journal` and the three job tables `jobs`,
  `job_stages`, and `job_events`. The assembly embeds them under their file names.
- `SchemaScriptRunner.ApplyAsync` applies the scripts the journal does not hold yet, in order, and
  records each one. It refuses a list or a journal that breaks a rule before any script runs.
- `SchemaToolCommand` holds everything the console's two commands, `apply` and `scaffold`, do
  except reading the configuration, the clock, and the program's own folder.
- `ScratchDatabase.CreateAsync` creates an empty scratch database, `CreateWithSchemaAsync` creates
  one and applies the embedded scripts, and `DropAsync` or disposing drops one. A name guard limits
  dropping to names of the scratch shape.
- The generated EF Core model: the context `PromptToPixelsDbContext` and the entity classes `Job`,
  `JobStage`, and `JobEvent`, in `Persistence/Generated`, written by the `scaffold` command.
- The hand-written half of that model, in two files in `Persistence/` beside `Generated/`: a
  partial `Job` with the property `Xmin`, and a partial `PromptToPixelsDbContext` whose
  `OnModelCreatingPartial` maps it as the concurrency token of the job row.
- `ModelScaffolder` asks EF Core's scaffolding service for the model of the three job tables, in
  memory, from a scratch database. `GeneratedModelWriter` writes the files, and
  `RepositoryLocator` finds the repository root.
- `JobRepository`, in `Jobs/`, implements the Domain port `IJobRepository` on the generated model:
  it adds, loads, and saves a job with its three stage rows and its entries, with the job row's
  `xmin` as the token, and each writing call in one transaction.
- `JobMapping`, four text classes, and `StoredTime` map between the Domain job, its enums, and
  its times and the stored rows. The project references PromptToPixels.Domain for them.
- `AddJobStore`, in `DataServiceCollectionExtensions`, registers the job store with a service
  collection: the context factory on one connection string, the system clock when no clock is
  registered yet, and `JobRepository` as the singleton `IJobRepository`.

## What is in here

| Folder | Responsibility | Key types |
|---|---|---|
| (project root) | Registering the job store with a service collection | [DataServiceCollectionExtensions](DataServiceCollectionExtensions.cs) |
| `Schema/Scripts/` | The numbered schema scripts, embedded in the assembly | [0001-create-schema-journal.sql](Schema/Scripts/0001-create-schema-journal.sql), [0002-create-job-tables.sql](Schema/Scripts/0002-create-job-tables.sql) |
| `Schema/` | The rules for a list of scripts, the hash, the runner, and the logic of the console's two commands | [SchemaScriptRunner](Schema/SchemaScriptRunner.cs), [SchemaScriptList](Schema/SchemaScriptList.cs), [SchemaScriptName](Schema/SchemaScriptName.cs), [SchemaScriptHash](Schema/SchemaScriptHash.cs), [SchemaScriptException](Schema/SchemaScriptException.cs), [EmbeddedSchemaScripts](Schema/EmbeddedSchemaScripts.cs), [SchemaToolCommand](Schema/SchemaToolCommand.cs) |
| `Scratch/` | Naming, creating, and dropping scratch databases | [ScratchDatabase](Scratch/ScratchDatabase.cs), [ScratchDatabaseName](Scratch/ScratchDatabaseName.cs) |
| `Scaffolding/` | Generating the EF Core model from a scratch database, writing its files, and finding the repository root | [ModelScaffolder](Scaffolding/ModelScaffolder.cs), [ModelScaffoldResult](Scaffolding/ModelScaffoldResult.cs), [GeneratedFile](Scaffolding/GeneratedFile.cs), [GeneratedModelWriter](Scaffolding/GeneratedModelWriter.cs), [GeneratedModelWriteResult](Scaffolding/GeneratedModelWriteResult.cs), [RepositoryLocator](Scaffolding/RepositoryLocator.cs) |
| `Persistence/` | The hand-written halves of the generated context and of `Job`: the concurrency token of the job row | [PromptToPixelsDbContext](Persistence/PromptToPixelsDbContext.cs), [Job](Persistence/Job.cs) |
| `Persistence/Generated/` | The generated EF Core model. Generated files only, written by the `scaffold` command | [PromptToPixelsDbContext](Persistence/Generated/PromptToPixelsDbContext.cs), [Job](Persistence/Generated/Job.cs), [JobStage](Persistence/Generated/JobStage.cs), [JobEvent](Persistence/Generated/JobEvent.cs) |
| `Jobs/` | The job repository, and the mapping between the Domain job, through the project reference to PromptToPixels.Domain, and the stored rows | [JobRepository](Jobs/JobRepository.cs), [JobMapping](Jobs/JobMapping.cs), [StoredTime](Jobs/StoredTime.cs), [StoredJobException](Jobs/StoredJobException.cs), and the text classes [JobStatusText](Jobs/JobStatusText.cs), [StageStatusText](Jobs/StageStatusText.cs), [StageTypeText](Jobs/StageTypeText.cs), [OutOfScopeReasonText](Jobs/OutOfScopeReasonText.cs) |

## How it works

### What the scripts create

`0001-create-schema-journal.sql` creates `schema_journal` and nothing else: the file name of each
applied script (the key), the time the run that applied it was given, and the SHA-256 of its text.
A check makes the hash exactly 64 characters, each `0` to `9` or `a` to `f`.

`0002-create-job-tables.sql` creates the three job tables. Every constraint has a name of its own.

- `jobs`: the key is `id`, a `uuid` the application makes. `status` is one of `queued`, `running`,
  `succeeded`, `failed`, `cancelled`. `seed` is zero or more. The prompt, the workflow name, and the
  created and updated times are required. `requested_by` and `completed_at` may be empty.
- `job_stages`: the key is the job and the stage type, and the job must exist. `stage_type` is one
  of `refine`, `generate`, `caption`, and `sequence` must be 1, 2, or 3 for them in that order. A
  unique key on the job and the sequence backs this up. `status` is one of `pending`, `running`,
  `succeeded`, `failed`, `skipped`. `attempt_count` is zero or more. `out_of_scope_reason` is empty,
  `content_rating`, or `real_person`, and it may be set only on a failed stage. The error, the
  times, the engine, its version, the model, and three `jsonb` columns for the input, the output,
  and the metrics are optional.
- `job_events`: the key `id` is `bigint GENERATED ALWAYS AS IDENTITY`, so the database gives it and
  an insert cannot. An entry with an empty `stage_type` is about the job, and both of its statuses
  come from the job list. Any other entry is about a stage: its type is one of the three, both of
  its statuses come from the stage list, and that stage must exist for that job. The job must
  exist. The time and the message are required.

Every time column is `timestamptz` with no default, because every time comes from the application.
Every value list is stored in lower case, with an underscore between words.

### What the database checks, and what it leaves to the Domain project

The database checks shape only: the allowed values, a seed and an attempt count of zero or more,
the pairing of stage type and sequence, a flag reason only on a failed stage, and the statuses of
an entry. The longest prompt, the list of workflow names, and the attempt limit are rules of
`PromptToPixels.Domain`, so changing one of them needs no schema script. The database does not
check that the two statuses of an entry differ.

### The runner

`SchemaScriptRunner.ApplyAsync` takes a connection string, the scripts, a time, and a token, and
returns the names it applied. The steps, in order:

1. **List rules, with no database.** `SchemaScriptList.Order` refuses a bad name or an empty text,
   walking the scripts as given, then sorts a copy by name with an ordinal comparison and checks
   that the numbers run 1, 2, 3 with no gap and no repeat. A failed check opens no connection.
2. **Is there a journal?** One connection is opened, and one query,
   `SELECT to_regclass('schema_journal') IS NOT NULL`, answers. `to_regclass` gives NULL, and no
   error, for a name that is not found. With no journal, no script counts as applied.
3. **Journal rules, in code.** The journal's names and hashes are read, and compared with the list
   with ordinal comparisons: first a row the list does not hold, then a pending script that sorts
   before an applied one, then an applied script whose text changed. After these checks the journal
   holds exactly the first names of the list, and the rest are pending.
4. **Each pending script in its own transaction.** The runner begins a transaction, runs the
   script's text as one command, inserts the journal row with the run's time in UTC and the hash,
   and commits. When the journal was missing at the start, it asks again after the first script,
   inside that transaction, and rolls back if the script did not create it. When PostgreSQL refuses
   the script or the journal row, the runner rolls back with a written call and throws. The run
   stops there, and the scripts it applied before stay applied.

**The hash.** `SchemaScriptHash.Compute` removes a byte order mark at the very start, turns a
carriage return and line feed into one line feed, turns every other carriage return into a line
feed, encodes the text as UTF-8, and writes the SHA-256 in lower-case hexadecimal. Nothing else is
changed, so a trailing space or line feed is a change.

**The nine rules.** Every refusal is a `SchemaScriptException` with a `Rule`, the script it names,
sometimes a related script, and the scripts the run applied before it stopped. A check found before
the first script has an empty list of applied scripts and no inner exception.

| Rule | Meaning | Script named |
|---|---|---|
| `NameInvalid` | A name is not four digits, hyphenated lower-case words, and `.sql` | That name |
| `TextEmpty` | A text is empty or only white space | That script |
| `NumberRepeated` | Two scripts share a number | The later one, with the earlier as related |
| `NumberMissing` | A number between 1 and the last is missing | The first script not at its number |
| `JournalRowUnknown` | The journal holds a name the list does not | That row, the first by name |
| `AppliedOutOfOrder` | A pending script sorts before an applied one | The pending script, with the applied one after it as related |
| `AppliedScriptChanged` | A journal hash differs from the script's hash | That script, the first by name |
| `JournalNotCreated` | The journal was missing and the first script did not create it | That script |
| `ScriptFailed` | PostgreSQL refused the script or its journal row | That script, with the `PostgresException` inside |

### What a schema script must not hold

A merged script is never edited, renamed, or moved: a change is a new script with the next number.
No script holds `IF NOT EXISTS` or `IF EXISTS`. With a skipping phrase, a table of some other shape
could already be there while the journal says the script ran. A plain statement fails instead,
which checks the expected state for free. No name carries a schema prefix. Every character is a
line break or printable ASCII.

### Scratch databases

`CreateAsync` makes a new name of the shape `p2p_test_` and 32 lower-case hexadecimal digits,
checks it, builds the scratch connection string from the server one with only the database
changed, and runs `CREATE DATABASE` on a connection opened with the server string. That command
copies `template1` by default and needs superuser power or the `CREATEDB` right.
`CreateWithSchemaAsync` then applies the embedded scripts with the runner, and drops the new
database when applying throws. `DropAsync` runs `DROP DATABASE IF EXISTS`, the name, and
`WITH (FORCE)`, on a connection to the server's own database. The name is the only part of either
SQL text that is not a constant, so every name is checked against the exact scratch shape first,
and `DropAsync` checks it before any other argument. The development database (`prompttopixels`)
and the server's own databases do not have that shape. Neither command runs in a transaction.

**Secrets.** `ScratchDatabase.ConnectionString` holds the password. `ScratchDatabase` is a class,
not a record, and its `ToString` returns the name. No member of this project writes a connection
string to a message, a log, or the console. The commands write rules, script names, PostgreSQL
error codes, and paths relative to the repository root, never an exception message.

### Generating the EF Core model

The model in `Persistence/Generated` is generated from the schema scripts, never written by hand.
`ModelScaffolder.ScaffoldAndDropAsync` takes over a scratch database that holds the schema: it
holds it with `await using`, calls `ScaffoldDatabase` with its connection string, and so drops the
database before it returns, also when scaffolding throws. `ModelScaffolder.ScaffoldAsync` creates
a scratch database with `CreateWithSchemaAsync`, keeps its name, hands it to
`ScaffoldAndDropAsync`, and returns a `ModelScaffoldResult` with the files and the name of the
dropped database. The `scaffold` command uses the files only and writes no database name.

`ScaffoldDatabase` builds EF Core's design-time services itself, on a new service collection for
every call, in the order EF Core's documentation on design-time services gives: the provider's own
services, found through the `DesignTimeProviderServicesAttribute` on the assembly
`Npgsql.EntityFrameworkCore.PostgreSQL`, then EF Core's. The documented step that adds a context's
services is left out, because no context exists before the first scaffold. It asks the
`IReverseEngineerScaffolder` service for a model of `jobs`, `job_stages`, and `job_events` only, so
the journal stays out. The options name the context `PromptToPixelsDbContext`, put everything in
the namespace `PromptToPixels.Data.Persistence`, leave `OnConfiguring` out of the context, turn on
nullable reference types, and keep the mapping in the context instead of in attributes. The files
come back in memory as `GeneratedFile` values, this project's own type with a bare file name and
the text, sorted by name. No public member of this project names a type of the design package.

`GeneratedModelWriter.Write` checks every argument first. Then it creates the folder, writes each
file as UTF-8 with no byte order mark and the text unchanged, replacing a file that is there, and
lists every other file directly in the folder as not generated. It deletes nothing and changes no
other file. A name that differs from a written one only in case counts as written.

The `scaffold` command finds the repository root with `RepositoryLocator.FindRoot`: the nearest
folder, from the program's own folder upward, that holds `PromptToPixels.slnx`. It checks that the
Data project file is under that root, scaffolds, and only then writes into
`src/PromptToPixels.Data/Persistence/Generated` under it. The drift test in the test project calls
the same `ScaffoldDatabase` in memory and compares its files with the ones in that folder, by name
and by text, with line endings and a leading byte order mark ignored. So a schema script merged
without a new scaffold, or a hand edit of a generated file, fails a test.

The generated context maps every table and column by name, the three primary keys, the unique key
on the job and the sequence as a unique index, the three foreign keys by their constraint names,
and `job_events.id` as an identity column. The CHECK constraints are not part of the model. The
database enforces them.

### The concurrency token

The job row carries a concurrency token, `Job.Xmin`, mapped in `OnModelCreatingPartial` with
`IsRowVersion()`. It holds `xmin`, a system column of PostgreSQL. An insert sets it, and an update
in a later transaction changes it, also when no column value changes. No schema script declares
it and `information_schema.columns` does not list it, so the model maps one column more than the
catalog shows. `JobStage` and `JobEvent` carry no token.

When EF Core sends an update of the job row, it compares the token's original value, the one it
read, with the row's value. A save whose update matches no row throws
`DbUpdateConcurrencyException`, and nothing of that save is stored, also not the stage rows it
changed. A context that loads the job again can then save.

The tests show how the value comes back. After a load, an insert, and an update, the entity holds
the row's current `xmin`, so the same context can save a second change. An entity that a context
attaches without loading takes its token from the property's value at the attach, and when a
test replaced the token's original value on a loaded entity, the update compared the row with
the replaced value.

### Storing and loading a job

`JobRepository` implements `IJobRepository` from PromptToPixels.Domain. It takes an
`IDbContextFactory<PromptToPixelsDbContext>` and a `TimeProvider`. Each call asks the factory for
one context of its own and disposes it before it returns, so no context, entity, or transaction
lives from one call to the next. The Domain types and the generated entities share the names
`Job`, `JobStage`, and `JobEvent`, so the files in `Jobs/` name the entities through the aliases
`StoredJob`, `StoredJobStage`, and `StoredJobEvent`.

**AddAsync.** A null job, and a job that already has a token, are refused before a context is
asked for. The clock is read once for the update time. The job row with its three stage rows and
one entry row for each pending entry are built, and one transaction begins. The first save stores
the job row and the stage rows. Then each entry row is added and saved on its own, in the order
the job recorded the entries, so their ids rise in that order. After the commit, the job gets the
row's `xmin`, read after the first save, as its token through `MarkSaved`, which empties its
pending entries.

**GetAsync.** One no-tracking query, with no transaction, loads the job row and its stage rows.
An id that no job has gives null. The rows become a `JobSnapshot` with the token made from `Xmin`,
and `Job.Restore` rebuilds the job. Event rows are not loaded, so the job has no pending entries.

**SaveAsync.** A null job, and a job with no token, are refused before a context is asked for. One
tracking query loads the job row and its stage rows. `JobMapping.Apply` copies the values that can
change: the job's status, end time, and update time, and each stage's status, attempt count, last
error, reason, and start and end times. The original value of `Xmin` is set to the job's token,
and `UpdatedAt` is marked as modified. Inside one transaction, the first save sends the update of
the job row, which matches only while the row still has the job's token, with the changed stage
rows. The new entries follow, one save each, as in an add. After the commit the job gets the new
`xmin` as its token.

**How the token travels.** It comes from the job row's `xmin` after an insert, a load, or an
update. It rides on the job between calls. On the next save it goes back as the original value of
`Xmin`, so the update compares the stored row with the token of that job, not with the value the
save just loaded.

**What each exception means.**

- `JobConcurrencyException`, a Domain type: the stored job was changed or removed after the job
  was loaded or last saved. When the first save of `SaveAsync` matched no row, the
  `DbUpdateConcurrencyException` is inside. When the job row was already gone at the load, there
  is no inner exception.
- `StoredJobException`: the stored rows cannot be read as a job, because of a text or a time the
  mapping does not know, or stage rows that are not one of each stage. The cause is inside.
- `ArgumentNullException` and `InvalidOperationException`: the argument checks above.
- Every other exception passes through unchanged: a `DbUpdateException` for a refused statement, a
  failed connection, or a cancellation.

A writing call that throws stores nothing: its transaction is disposed without a commit. The job
keeps its old token and its pending entries, because `MarkSaved` runs only after the commit.

**The mappings.** Each Domain enum has a text class with an explicit switch in both directions.
A text it does not know, compared as a whole and case included, is refused with
`InvalidOperationException`, and so is an enum value with no member. `StoredTime` turns a time into
a `DateTime` of kind Utc with the digits below a microsecond cut, and a stored time back to offset
zero. It refuses a stored time of another kind. No mapping assigns the six payload columns of a
stage row.

### Registering the job store

`AddJobStore` is the one place that says how an application gets an `IJobRepository`. A host
calls it once with the connection string it read from its own configuration, so this project
reads no configuration. It refuses a null service collection and a null, empty, or blank
connection string, and no message holds the value. It registers three things:

- The context factory, with `AddDbContextFactory` and `UseNpgsql` on the connection string and no
  other option. `AddDbContextFactory` registers the factory as a singleton by default. No retrying
  execution strategy is turned on, because the repository begins its transactions by hand (see
  Known limits).
- `TimeProvider.System`, only when no `TimeProvider` is registered yet, so a host or a test that
  registered its own clock first keeps it.
- `JobRepository` as the singleton `IJobRepository`.

## Design decisions

| Decision | Reason | Tradeoff |
|---|---|---|
| The journal is created by the first script, not by the runner | The SQL of every table is in a numbered script, and the journal's definition is frozen like every other script. | A database whose journal was dropped cannot be repaired by the runner. |
| A missing journal means no script is applied, found with a query that returns a value | The runner never runs a statement meant to fail, and never catches an error to carry on. | One query more on every run. |
| No script skips an object that exists | A plain statement fails when the database is not in the expected state. | A script cannot be run twice by hand. |
| An applied script is frozen by its hash, with line endings made the same first | A changed script is found on the next run, on Windows and on Linux alike. | A fix to a merged script must be a new script. |
| Numbers start at 1 with no gap and no repeat | A gap means a script was not embedded, and a repeat leaves the order to chance. | Two branches that each add a script must renumber one before merging. |
| A pending script that sorts before an applied one fails the run | Two databases with the same journal could otherwise reach it by different orders. | Such a script needs a new number. |
| Every check runs before the first script | A failed check changes nothing. | The whole list is read and hashed before anything runs. |
| One transaction per script, and the run stops at the first failure | A script and its journal row land together or not at all. | Scripts applied before a failure stay applied. |
| The time comes from the caller once per run and is stored in UTC | The runner reads no clock, so a test can pin the time. | The journal holds the start of the run, not the moment of each script. |
| A value list is `text` with a CHECK, stored in lower case | A list changes with one new script, while a value cannot be removed from an enum type without dropping and re-creating it. Lower case keeps a renamed C# member from changing what is stored. | Each value needs its text written in both directions in a mapping class in `Jobs/`. |
| The database checks shape only | Business limits change without a schema script. | A row the application would refuse can still be inserted by hand. |
| No foreign key names a delete action | With none named, a delete of a row that others point to ends in an error, so nothing is removed silently. | Rows are removed in the order entries, stages, job. |
| Every constraint has its own name | A test, and a person reading an error, can tell which rule refused a row. | The names are part of the schema and are listed in the tests. |
| `job_events.id` is `GENERATED ALWAYS` | No insert can supply an id. An insert that tries is refused unless it says `OVERRIDING SYSTEM VALUE`. | Copying rows with their ids needs that phrase. |
| The command's logic lives here, not in the console | Tests drive it against scratch databases. | The console project has no test of its own. |
| Scratch databases live in this project | `CreateWithSchemaAsync` builds on the runner here, and nothing in them is tied to a test framework. | A class that drops databases ships in a source project, kept safe by the name guard. |
| A scratch name is a fixed prefix and a new GUID, checked against one exact shape | Every name is new, a leftover is easy to find, and the name can go into SQL text safely. | A name says nothing about which test made it. |
| Every drop uses `WITH (FORCE)`, and a second `DisposeAsync` does nothing | A connection left open cannot keep a scratch database alive, and dispose is safe to call twice. | Sessions still using that database are ended, and a failed drop is not retried. |
| `ScaffoldAndDropAsync` disposes the scratch database it is given | A caller that created the database can see it exist and then be gone, by its name, without listing the databases of other callers. | A method that disposes what it is given is unusual, so its name and its comment say so. |
| Every `await` uses `ConfigureAwait(false)` | Nothing here needs to resume on a captured context. | Each `await using` takes the longer form. |
| The model is generated by EF Core's scaffolding service, called from this project's own code, not by the `dotnet ef` tool | The `scaffold` command and the drift test run the same code with the same options, so what the command writes and what the test expects cannot drift apart. | The service is put together by hand from the documented steps, which this project now has to keep working. |
| The reference to the design package is private | `PrivateAssets="all"` keeps the package from flowing into projects that reference Data, and a test checks that no public member of Data names one of its types. | Every project that runs the scaffolding code, the console and the test project, needs its own reference to the package. |
| Generated files and hand-written partial classes share one namespace and sit in two folders | The parts of a partial class must be in one namespace. A folder of generated files only lets the command and the drift test treat every file in it as generated. | The namespace of the generated files does not follow their folder. |
| The files are written by this project's writer, not by the scaffolder's own save method | The documentation does not say which encoding that method writes or what it does with a file that is there. Here both are fixed and tested. | The writer and its tests are code to keep. |
| A file the scaffolder no longer returns is reported, not deleted | The writer cannot tell a stale generated file from one a person put there. | The file waits for a hand delete, and the command exits with 1 until it is gone. |
| The root is found from the program's own folder, not from the working directory | A run started from any folder writes into the repository the program was built in. | `scaffold` works only from a build inside the repository. |
| The root search exists twice in the repository, here and in Harness | Data does not reference Harness. | Two copies of one search to keep in step. This one returns null where the Harness one throws. |
| The concurrency token is PostgreSQL's `xmin`, not a column of its own | PostgreSQL sets it on the insert and changes it on an update in a later transaction, so no schema script holds a version column and no code has to raise one. | It moves only when the job row itself is updated, so a save that changes only stage rows is not guarded, and the repository updates the job row on every save for that reason. The model maps one column more than `information_schema` lists. |
| The token is mapped with the Fluent API in `OnModelCreatingPartial`, not with an attribute | The scaffold puts every other mapping in the context and none in attributes, so the whole model is configured in one form. | `Job.cs` alone does not show that `Xmin` is a token: the context file has to be read too. |
| The property is named `Xmin`, after the column it maps to | A reader sees which value it holds, and the name does not suggest a version number that code raises. | The name is a PostgreSQL term, so code that uses the entity sees a database detail. |
| A save loads the rows first and replaces the token's original value | EF Core then sends only the values that changed, and a column the mapping does not know, such as the six payload columns, is never written. | One query for each save before the update. |
| Each call makes a context of its own from a factory | No call depends on what an earlier call left in a context. Microsoft's guide on the [infrastructure persistence layer](https://learn.microsoft.com/dotnet/architecture/microservices/microservice-ddd-cqrs-patterns/infrastructure-persistence-layer-design) shares one context among the repositories of a request scope instead. | No transaction spans two calls. |
| Entries are saved one at a time, inside one transaction for the call | When several entry rows went into one save, the entries about the job were observed to be stored before the entries about a stage. That order was observed, not documented, and the ids of the entries must follow the order the job recorded them in. | One round trip for each entry, and a transaction begun by hand in each call that writes. |
| The update time comes from a clock in the repository | The job has no update time, so the port carries no argument for a column the job does not have. | The repository needs a `TimeProvider`, and `updated_at` shows when a call ran, not when the job changed. |
| The key columns of an entry row are set as values, and no navigation is assigned | The row is complete before a context tracks it, and building an entry needs no loaded stage row. | A key that names a missing job or stage is found only by the database, when the row is inserted. |
| A job row that is gone is reported as a conflict | For the caller, a removed job and a changed job mean the same: its copy is out of date, and it has to load again. | The exception type does not tell the two apart. Only the missing inner exception shows that the row was gone at the load. |
| The mapping types are public | The tests call them directly, with no database. | They are part of the project's public surface, though only the tests use them. |
| The registration takes the connection string as an argument | The host decides where the value comes from, and this project reads no configuration. | Every host has to read the value itself before it calls `AddJobStore`. |
| The repository is a singleton | It keeps no state between calls, because each call makes and disposes a context of its own, so one instance serves the whole application. | A later change that keeps state in the repository would have to revisit the lifetime. |
| The system clock is added only when no clock is registered | A host or a test can supply its own clock by registering it first. | The order matters: this method looks only at the clocks registered before it runs. |
| The context factory gets `UseNpgsql` and no other option | The repository begins its transactions by hand, which does not go together with a retrying execution strategy. | A failed connection is not retried. The caller sees the error. |

## Known limits

- Nothing stops two runs from working on one database at the same moment.
- A database whose journal table was dropped needs repair by hand: the first script creates a new
  journal, and the second script then fails on every run because its tables exist.
- The database does not enforce that a job has exactly three stages. It allows at most one stage of
  each type.
- A script cannot be run twice by hand, because no script skips.
- The check for skipping phrases is simple: it also finds a phrase in a comment, and it cannot
  catch every way to skip.
- The schema scripts are applied to the development database by hand, with the console command.
  Automated code applies them to scratch databases only.
- A generated file that no longer compiles blocks `scaffold` until it is deleted by hand, because
  the command is built from this project.
- Warnings of the scaffolder are not shown: the design-time services are added with no reporter
  argument, and the command writes only its own lines.
- `scaffold` works only from a build inside the repository.
- A file that the scaffolder no longer returns is named and left for a hand delete.
- A project that runs the scaffolding code needs its own reference to the design package.
- Every Npgsql error in `scaffold` is written with the line for a database that could not be
  reached, also when the server answered and refused a statement. The PostgreSQL error code at the
  end of the line tells the two apart.
- The token does not see a save that changes only stage rows: two contexts that each change a
  different stage of one job both succeed, and the job row's `xmin` stays the same. So
  `JobRepository` marks `UpdatedAt` as modified on every save, which updates the job row and
  moves its `xmin`.
- A save after a property of the job was assigned the value it already held updates nothing: it
  returns 0 and `xmin` does not move. A property marked as modified makes the save update the row
  and move `xmin`, even when no value changed.
- Two updates of the job row inside one transaction, with no savepoint between them, leave the
  same `xmin`. Two saves of one context inside a transaction that the context began each gave the
  row a new `xmin`. EF Core's documentation says it creates a savepoint before each such save.
- A `jsonb` column returns the value, not the text: white space and the order of the keys change,
  and of a duplicate key only the last value is kept. Stored JSON has to be compared by value.
- The text `null` and a C# null are stored differently: the text as JSON null, a C# null as SQL
  NULL. A text that is not JSON is refused with SQLSTATE `22P02`, and the save stores nothing.
- A time must have the kind Utc. A time of kind Local or Unspecified is refused with a
  `DbUpdateException` around an `ArgumentException`, and nothing is stored. A seventh decimal digit
  of the seconds is cut, not rounded, so a time comes back unchanged only in whole microseconds.
- No transaction spans two repository calls. A caller that adds a job and then saves it again
  makes two separate units of work.
- A job row that disappears between the load and the update of one save is reported as a
  conflict, and no test reaches that moment through the repository.
- A duplicate id on an add cannot be reached through the public API, and it has no test.
- Every database error other than a conflict passes through the repository unchanged.
- The repository begins its transactions by hand. EF Core's documentation notes that this does not
  go together with a retrying execution strategy that is invoked implicitly, so a context factory
  for the repository must not turn one on. `AddJobStore` turns none on, and a test shows that the
  execution strategy of its contexts does not retry.
- A commit whose result never arrives, such as when the connection breaks during the commit,
  leaves the job without its new token, also when the commit took effect. The job's next save then
  meets a conflict, and the caller has to load the job again.
- The replaced original value of the token is documented for SQL Server's `rowversion`, in
  Microsoft's Razor Pages tutorial for EF Core. For `xmin` it is shown by tests in this repository.

## Dependencies

- Project references: `PromptToPixels.Domain`, for the job, its enums, its snapshots, and the
  port `IJobRepository`, which the code in `Jobs/` maps and implements.
- NuGet packages:
  - `Npgsql.EntityFrameworkCore.PostgreSQL` 10.0.4, the EF Core provider for PostgreSQL. The
    generated model uses EF Core 10.0.15 through it, and the scaffolding code adds its design-time
    services. It brings in `Npgsql` 10.0.4, whose connection, command, transaction, data reader,
    and connection string builder types the runner and the scratch database code use, and whose
    exception types the commands catch. `Microsoft.Extensions.DependencyInjection` 10.0.15, whose
    service collection the scaffolding code builds and `AddJobStore` adds to, also comes in
    through it.
  - `Microsoft.EntityFrameworkCore.Design` 10.0.15, EF Core's design-time services, used only by
    `Scaffolding/` and referenced with `PrivateAssets="all"`. As `dotnet package list` resolves
    them, it brings in `Humanizer.Core` 2.14.1, `Microsoft.Build.Framework` 18.0.2,
    `Microsoft.CodeAnalysis.Analyzers` 3.11.0, `Microsoft.CodeAnalysis.Common`,
    `Microsoft.CodeAnalysis.CSharp`, `Microsoft.CodeAnalysis.CSharp.Workspaces`,
    `Microsoft.CodeAnalysis.Workspaces.Common`, and `Microsoft.CodeAnalysis.Workspaces.MSBuild`
    (each 5.0.0), `Microsoft.Extensions.DependencyModel` 10.0.15,
    `Microsoft.VisualStudio.SolutionPersistence` 1.0.52, `Mono.TextTemplating` 3.0.0,
    `Newtonsoft.Json` 13.0.4, `System.CodeDom` 6.0.0, and six `System.Composition` packages (each
    9.0.0).
- The two scripts are `EmbeddedResource` items whose `LogicalName` is the file name, so each
  resource's name is its file name with no namespace or folder in front.
- Targets `net10.0` with nullable reference types and implicit usings on. The SDK is pinned in
  [global.json](../../global.json).

## Build and test

From the repository root:

```shell
dotnet build
dotnet test --filter-not-trait "Category=Benchmark" --max-parallel-test-modules 1
```

The tests, and the local Postgres that many of them need, are described in the
[test project README](../../tests/PromptToPixels.Data.Tests/README.md). Toolchain rules are in
[CLAUDE.md](../../CLAUDE.md).

## Not built yet

Nothing in this list exists today.

- A database role with fewer rights for the application. The one user that `compose.yaml` creates
  is a superuser.
