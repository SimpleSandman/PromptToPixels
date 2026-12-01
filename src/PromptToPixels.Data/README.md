# PromptToPixels.Data

The data project. Today it holds only the code that creates and drops scratch databases on a
PostgreSQL server: databases of their own that a test class uses and then drops. Its only caller is
[PromptToPixels.Data.Tests](../../tests/PromptToPixels.Data.Tests/README.md). No schema, EF Core
model, or repository exists yet.

## Status

- `ScratchDatabaseName` makes a scratch database name, `p2p_test_` followed by 32 lower-case
  hexadecimal digits, and checks that a text has exactly that shape.
- `ScratchDatabase.CreateAsync` creates a new scratch database and returns an object with its name
  and a connection string for it.
- `ScratchDatabase.DropAsync` drops a scratch database by name, and disposing the object drops its
  database.
- This code can drop databases. The name guard limits it to names of the scratch shape. It needs a
  database user who may create databases.

## What is in here

| Folder | Responsibility | Key types |
|---|---|---|
| `Scratch/` | Naming, creating, and dropping scratch databases | [ScratchDatabase](Scratch/ScratchDatabase.cs), [ScratchDatabaseName](Scratch/ScratchDatabaseName.cs) |

## How it works

**Creating.** `CreateAsync` takes a connection string for the server that names an existing
database, in this repository the development database of [compose.yaml](../../compose.yaml). It
makes a new name and checks it, builds the scratch connection string from the server one with only
the database changed, opens a connection with the server string, and runs `CREATE DATABASE` with
the name. `CREATE DATABASE` clones `template1` by default and needs superuser power or the
`CREATEDB` right, so the user in the connection string needs one of them. The returned connection
string keeps the host, the port, the user, and the password.

**Dropping.** `DropAsync` runs `DROP DATABASE IF EXISTS`, the name, and `WITH (FORCE)` on a
connection opened with the server connection string, because a database cannot be dropped while
connected to it. `IF EXISTS` makes a missing database not an error. `FORCE` makes the drop try to
end the connections still open to the database, which would otherwise make the drop fail.
`DisposeAsync` runs the same code with no cancellation, and a second call does nothing.

**The name guard.** The name is the only part of either SQL text that is not a constant, and it goes
into the text unquoted. So every name is checked against the exact scratch shape first: 41
characters, the prefix by an ordinal compare, then 32 characters that are each `0` to `9` or `a` to
`f`. The check uses no regular expression. `DropAsync` checks the name before any other argument
and before it opens a connection. The development database (`prompttopixels`) and the server's own
databases (`postgres`, `template1`) do not have that shape, so this code cannot drop them.

**Commands.** Each command runs on a connection that is opened and disposed in the same method. No
transaction is begun, because neither command can run inside a transaction block.

**Secrets.** `ConnectionString` holds the password. `ScratchDatabase` is a class, not a record, so
nothing prints its members by itself. `ToString` returns the name, and no member writes a
connection string to a message, a log, or the console. The message of a refused name describes the
shape and does not repeat the refused text.

## Design decisions

| Decision | Reason | Tradeoff |
|---|---|---|
| Scratch databases live in this project, not in a test project | A tool outside the tests is meant to use them too. | A class that drops databases ships in a source project, kept safe by the name guard alone. |
| A name is a fixed prefix and 32 lower-case hexadecimal digits from a new GUID | Every name is new, and a database left behind by a killed run is easy to find by its prefix. | A name says nothing about which test class made it. |
| The guard accepts one exact shape and refuses everything else | The name goes into SQL text, and the check is what keeps the development database safe from test code. | A database with any other name cannot be dropped through this class. |
| `DropAsync` checks the name first | A bad name is refused before the server is asked anything. | A caller with two bad arguments sees only the name's exception. |
| Every drop uses `WITH (FORCE)` | A connection left open, for example one a test forgot to close, cannot keep a scratch database alive. | Any session still using that database is ended. |
| A second `DisposeAsync` does nothing, also after a failed first one | Dispose is safe to call twice, for example by an `await using` after an explicit call. | A failed drop is not retried. The database keeps its scratch name and can be dropped by hand. |
| The scratch connection string is built before the database is created | A connection string the builder refuses fails before anything exists on the server. | The server string is parsed once more than the connection itself needs. |
| Every `await` uses `ConfigureAwait(false)` | It matches the library code of the other source projects, and nothing here needs to resume on a captured context. | Each `await using` takes the longer form with `ConfigureAwait(false)` on the object. |
| The EF Core provider is referenced although nothing uses EF Core | The EF Core model is planned for this project, at this pinned version. | The project carries packages it does not use yet. |

## Dependencies

- Project references: none. It does not reference `PromptToPixels.Domain` yet.
- NuGet packages: `Npgsql.EntityFrameworkCore.PostgreSQL` 10.0.4, the EF Core provider for
  PostgreSQL, referenced for the planned EF Core model. Nothing uses EF Core yet. It brings in
  `Npgsql` 10.0.4, whose connection, command, and connection string builder types
  `ScratchDatabase` uses.
- Targets `net10.0` with nullable reference types and implicit usings on. The SDK is pinned in
  [global.json](../../global.json).

## Build and test

From the repository root:

```shell
dotnet build
dotnet test --filter-not-trait "Category=Benchmark"
```

The tests, and the local Postgres that some of them need, are described in the
[test project README](../../tests/PromptToPixels.Data.Tests/README.md). Toolchain rules are in
[CLAUDE.md](../../CLAUDE.md).

## Not built yet

Nothing in this list exists today.

- The versioned schema scripts and the runner that applies them.
- The EF Core model.
- The repositories.
- A tool that uses scratch databases outside the tests.
- A database role with fewer rights for the application. The one user that `compose.yaml` creates
  is a superuser.
