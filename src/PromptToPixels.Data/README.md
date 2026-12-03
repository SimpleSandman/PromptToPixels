# PromptToPixels.Data

The data project. It holds the numbered schema scripts that create the database's tables, the
runner that applies them and records each one in a journal, the logic of the console command that
runs the runner, and the code that creates and drops scratch databases on a PostgreSQL server. Its
callers are [PromptToPixels.SchemaTool](../PromptToPixels.SchemaTool/README.md) and
[PromptToPixels.Data.Tests](../../tests/PromptToPixels.Data.Tests/README.md). No EF Core model or
repository exists yet.

## Status

- Two schema scripts create the journal table `schema_journal` and the three job tables `jobs`,
  `job_stages`, and `job_events`. The assembly embeds them under their file names.
- `SchemaScriptRunner.ApplyAsync` applies the scripts the journal does not hold yet, in order, and
  records each one. It refuses a list or a journal that breaks a rule before any script runs.
- `SchemaToolCommand` holds everything the console command does except reading the configuration
  and the clock.
- `ScratchDatabase.CreateAsync` creates an empty scratch database, `CreateWithSchemaAsync` creates
  one and applies the embedded scripts, and `DropAsync` or disposing drops one. A name guard limits
  dropping to names of the scratch shape.

## What is in here

| Folder | Responsibility | Key types |
|---|---|---|
| `Schema/Scripts/` | The numbered schema scripts, embedded in the assembly | [0001-create-schema-journal.sql](Schema/Scripts/0001-create-schema-journal.sql), [0002-create-job-tables.sql](Schema/Scripts/0002-create-job-tables.sql) |
| `Schema/` | The rules for a list of scripts, the hash, the runner, and the console command's logic | [SchemaScriptRunner](Schema/SchemaScriptRunner.cs), [SchemaScriptList](Schema/SchemaScriptList.cs), [SchemaScriptName](Schema/SchemaScriptName.cs), [SchemaScriptHash](Schema/SchemaScriptHash.cs), [SchemaScriptException](Schema/SchemaScriptException.cs), [EmbeddedSchemaScripts](Schema/EmbeddedSchemaScripts.cs), [SchemaToolCommand](Schema/SchemaToolCommand.cs) |
| `Scratch/` | Naming, creating, and dropping scratch databases | [ScratchDatabase](Scratch/ScratchDatabase.cs), [ScratchDatabaseName](Scratch/ScratchDatabaseName.cs) |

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
string to a message, a log, or the console. The command writes rules, script names, and PostgreSQL
error codes, never an exception message.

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
| A value list is `text` with a CHECK, stored in lower case | A list changes with one new script, while a value cannot be removed from an enum type without dropping and re-creating it. Lower case keeps a renamed C# member from changing what is stored. | The mapping to the Domain enums is planned and not built. |
| The database checks shape only | Business limits change without a schema script. | A row the application would refuse can still be inserted by hand. |
| No foreign key names a delete action | With none named, a delete of a row that others point to ends in an error, so nothing is removed silently. | Rows are removed in the order entries, stages, job. |
| Every constraint has its own name | A test, and a person reading an error, can tell which rule refused a row. | The names are part of the schema and are listed in the tests. |
| `job_events.id` is `GENERATED ALWAYS` | No insert can supply an id. An insert that tries is refused unless it says `OVERRIDING SYSTEM VALUE`. | Copying rows with their ids needs that phrase. |
| The command's logic lives here, not in the console | Tests drive it against scratch databases. | The console project has no test of its own. |
| Scratch databases live in this project | `CreateWithSchemaAsync` builds on the runner here, and nothing in them is tied to a test framework. | A class that drops databases ships in a source project, kept safe by the name guard. |
| A scratch name is a fixed prefix and a new GUID, checked against one exact shape | Every name is new, a leftover is easy to find, and the name can go into SQL text safely. | A name says nothing about which test made it. |
| Every drop uses `WITH (FORCE)`, and a second `DisposeAsync` does nothing | A connection left open cannot keep a scratch database alive, and dispose is safe to call twice. | Sessions still using that database are ended, and a failed drop is not retried. |
| Every `await` uses `ConfigureAwait(false)` | Nothing here needs to resume on a captured context. | Each `await using` takes the longer form. |
| The EF Core provider is referenced although nothing uses EF Core | The EF Core model is planned for this project, at this pinned version. | The project carries packages it does not use yet. |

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

## Dependencies

- Project references: none. It does not reference `PromptToPixels.Domain`.
- NuGet packages: `Npgsql.EntityFrameworkCore.PostgreSQL` 10.0.4, the EF Core provider for
  PostgreSQL, referenced for the planned EF Core model. Nothing uses EF Core yet. It brings in
  `Npgsql` 10.0.4, whose connection, command, transaction, data reader, and connection string
  builder types the runner and the scratch database code use.
- The two scripts are `EmbeddedResource` items whose `LogicalName` is the file name, so each
  resource's name is its file name with no namespace or folder in front.
- Targets `net10.0` with nullable reference types and implicit usings on. The SDK is pinned in
  [global.json](../../global.json).

## Build and test

From the repository root:

```shell
dotnet build
dotnet test --filter-not-trait "Category=Benchmark"
```

The tests, and the local Postgres that many of them need, are described in the
[test project README](../../tests/PromptToPixels.Data.Tests/README.md). Toolchain rules are in
[CLAUDE.md](../../CLAUDE.md).

## Not built yet

Nothing in this list exists today.

- The EF Core model.
- The repositories.
- The mapping between the Domain enums and the stored lower-case values.
- The `scaffold` command of the console tool.
- A database role with fewer rights for the application. The one user that `compose.yaml` creates
  is a superuser.
