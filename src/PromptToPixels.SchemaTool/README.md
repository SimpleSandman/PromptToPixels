# PromptToPixels.SchemaTool

A small console program with one command, `apply`, that applies the schema scripts of
[PromptToPixels.Data](../PromptToPixels.Data/README.md) to the database its connection string
names. A developer runs it by hand against the development database. Nothing else calls it.

## Status

- `apply` applies every embedded schema script the database's journal does not hold yet, in order,
  and writes one line for each.
- Any other argument, or none, writes a usage line.
- The connection string comes from an environment variable or a user secret.

## What is in here

| Folder | Responsibility | Key types |
|---|---|---|
| (project root) | Reads the connection string and the clock, and hands them to the command in Data | [Program.cs](Program.cs) |

## How it works

**Running it.** From the repository root:

```shell
dotnet run --project src/PromptToPixels.SchemaTool -- apply
```

Every argument after the bare `--` goes to the program. The schema scripts are applied to the
development database by hand, with this command. Automated code, the tests included, applies them
to scratch databases only.

**The connection string.** [Program.cs](Program.cs) reads the key
`ConnectionStrings:PromptToPixels` from two sources, each on a configuration root of its own: the
environment variable `ConnectionStrings__PromptToPixels`, and the user secret of that name in the
secrets file that `UserSecretsId` names. The environment variable wins when it holds a value that
is not empty or only white space, as given and not trimmed. Otherwise the user secret is used under
the same condition. The id `prompttopixels-dev` is the one the Data.Tests project file carries, so
the secret is set once for both. How to set it is described in the
[Data.Tests README](../../tests/PromptToPixels.Data.Tests/README.md#once-start-postgres-and-store-the-connection-string).

**What it does.** `Program.cs` passes the arguments, the connection string, the current time in
UTC, and the console to `SchemaToolCommand.RunAsync` in Data. The code that method returns is
meant as the exit code of the process, and `Program.cs` returns it from its top-level statements.
All of the rules below live in that class.

| Code | When | Lines written |
|---|---|---|
| 0 | The run succeeded | `Applied <name>` for each applied script, in order, or `Nothing to apply.` |
| 1 | A rule was broken or a script failed | `Applied <name>` for each script applied before the failure, then `Failed at <script>: <Rule>.` |
| 1 | The database could not be reached or refused the connection | `Failed: the database could not be reached, or it refused the connection.` |
| 2 | The arguments are not exactly `apply` | `Usage: dotnet run --project src/PromptToPixels.SchemaTool -- apply` |
| 2 | No connection string was found | `No connection string was found. Set the user secret ConnectionStrings:PromptToPixels, or the environment variable ConnectionStrings__PromptToPixels.` |

The arguments are checked before the connection string. When the failure names a second script,
the failure line reads `Failed at <script>: <Rule>, see <other script>.` When PostgreSQL refused a
statement, either failure line ends with one space and `PostgreSQL error <code>.` The rules are
described in the [Data README](../PromptToPixels.Data/README.md#the-runner).

**Secrets.** No line holds the connection string, a password, or an exception message.

## Design decisions

| Decision | Reason | Tradeoff |
|---|---|---|
| The command's logic lives in `SchemaToolCommand` in Data | Tests drive every rule against scratch databases, without starting a process. | `Program.cs` itself has no test. |
| `Program.cs` only reads the configuration and the clock | What cannot be tested stays as small as it can be. | The console needs Data for everything else. |
| The same `UserSecretsId` as Data.Tests | One secret serves the tests and the command. | Both projects reach the same database settings. |
| Each source is read on a root of its own | The choice between the two values is made in tested code. | Two configuration roots for one key. |
| Distinct codes for wrong use and for a failed run | A caller can tell a typo from a database problem. | Three codes to remember. |

## Dependencies

- Project references: [PromptToPixels.Data](../PromptToPixels.Data/README.md), for the schema
  scripts, the runner, and `SchemaToolCommand`.
- NuGet packages, each 10.0.15: `Microsoft.Extensions.Configuration` for `ConfigurationBuilder`,
  `Microsoft.Extensions.Configuration.EnvironmentVariables` for `AddEnvironmentVariables`, and
  `Microsoft.Extensions.Configuration.UserSecrets` for `AddUserSecrets`.
- Targets `net10.0` with nullable reference types and implicit usings on. The SDK is pinned in
  [global.json](../../global.json).

## Build and test

From the repository root:

```shell
dotnet build
dotnet test --filter-not-trait "Category=Benchmark"
```

This project has no test project. Every rule of the command is tested through `SchemaToolCommand`
in [PromptToPixels.Data.Tests](../../tests/PromptToPixels.Data.Tests/README.md), and `Program.cs`
itself has no test. Toolchain rules are in [CLAUDE.md](../../CLAUDE.md).

## Not built yet

Nothing in this list exists today.

- The `scaffold` command.
