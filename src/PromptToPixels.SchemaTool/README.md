# PromptToPixels.SchemaTool

A small console program with two commands for
[PromptToPixels.Data](../PromptToPixels.Data/README.md). `apply` applies the schema scripts to the
database its connection string names. `scaffold` generates Data's EF Core model from a scratch
database and writes it into the repository. A developer runs it by hand. Nothing else calls it.

## Status

- `apply` applies every embedded schema script the database's journal does not hold yet, in order,
  and writes one line for each.
- `scaffold` creates a scratch database from the schema scripts on the server the connection
  string names, writes the generated model into `src/PromptToPixels.Data/Persistence/Generated`,
  drops the scratch database, and writes one line for each file.
- Any other argument, or none, writes a usage line.
- The connection string comes from an environment variable or a user secret.

## What is in here

| Folder | Responsibility | Key types |
|---|---|---|
| (project root) | Reads the connection string, the clock, and its own folder, and hands them to the commands in Data | [Program.cs](Program.cs) |

## How it works

**Running it.** From the repository root:

```shell
dotnet run --project src/PromptToPixels.SchemaTool -- apply
dotnet run --project src/PromptToPixels.SchemaTool -- scaffold
```

Every argument after the bare `--` goes to the program. The schema scripts are applied to the
development database by hand, with `apply`. Automated code, the tests included, applies them to
scratch databases only. `scaffold` does not change the development database: it only connects
through it to create and drop its scratch database.

**The connection string.** [Program.cs](Program.cs) reads the key
`ConnectionStrings:PromptToPixels` from two sources, each on a configuration root of its own: the
environment variable `ConnectionStrings__PromptToPixels`, and the user secret of that name in the
secrets file that `UserSecretsId` names. The environment variable wins when it holds a value that
is not empty or only white space, as given and not trimmed. Otherwise the user secret is used under
the same condition. The id `prompttopixels-dev` is the one the PromptToPixels.Data.TestSupport
project file carries, so the secret is set once for both. How to set it is described in the
[Data.Tests README](../../tests/PromptToPixels.Data.Tests/README.md#once-start-postgres-and-store-the-connection-string).

**What it does.** `Program.cs` passes the arguments, the connection string, the current time in
UTC, its own folder (`AppContext.BaseDirectory`), and the console to `SchemaToolCommand.RunAsync`
in Data. The code that method returns is meant as the exit code of the process, and `Program.cs`
returns it from its top-level statements. All of the rules below live in that class.

| Code | When | Lines written |
|---|---|---|
| 0 | `apply` succeeded | `Applied <name>` for each applied script, in order, or `Nothing to apply.` |
| 0 | `scaffold` succeeded and the generated folder holds only the files it wrote | `Wrote src/PromptToPixels.Data/Persistence/Generated/<name>` for each file, in ordinal order |
| 1 | `scaffold` found other files in the generated folder | The `Wrote` lines, then `Not generated: src/PromptToPixels.Data/Persistence/Generated/<name>` for each other file, which is left as it is |
| 1 | A rule was broken or a script failed | For `apply`, `Applied <name>` for each script applied before the failure, then `Failed at <script>: <Rule>.` For `scaffold`, the `Failed at` line alone |
| 1 | The database could not be reached or refused the connection | `Failed: the database could not be reached, or it refused the connection.` |
| 2 | The arguments are not exactly `apply` or exactly `scaffold` | `Usage: dotnet run --project src/PromptToPixels.SchemaTool -- <command>, where <command> is apply or scaffold` |
| 2 | No connection string was found | `No connection string was found. Set the user secret ConnectionStrings:PromptToPixels, or the environment variable ConnectionStrings__PromptToPixels.` |
| 2 | `scaffold` found no `PromptToPixels.slnx` in the program's folder or above it | `Failed: PromptToPixels.slnx was not found in the program's folder or any folder above it. Run scaffold from a build inside the repository.` |
| 2 | `scaffold` found the solution file but no Data project file under it | `Failed: src/PromptToPixels.Data/PromptToPixels.Data.csproj was not found under the folder that holds PromptToPixels.slnx.` |

The arguments are checked first, then the connection string, then, for `scaffold`, the root and
the Data project file. `scaffold` writes files only after the scaffold succeeded, so a failed run
leaves the folder as it was. When the failure names a second script, the failure line reads
`Failed at <script>: <Rule>, see <other script>.` When PostgreSQL refused a statement, either
failure line ends with one space and `PostgreSQL error <code>.` The rules are described in the
[Data README](../PromptToPixels.Data/README.md#the-runner), and the scaffold in the
[same README](../PromptToPixels.Data/README.md#generating-the-ef-core-model).

**Secrets.** No line holds the connection string, a password, an exception message, a scratch
database name, or a full path.

## Design decisions

| Decision | Reason | Tradeoff |
|---|---|---|
| The command's logic lives in `SchemaToolCommand` in Data | Tests drive every rule against scratch databases, without starting a process. | `Program.cs` itself has no test. |
| `Program.cs` only reads the configuration and the clock | What cannot be tested stays as small as it can be. | The console needs Data for everything else. |
| The same `UserSecretsId` as PromptToPixels.Data.TestSupport | One secret serves the tests and the command. | Both projects reach the same database settings. |
| Each source is read on a root of its own | The choice between the two values is made in tested code. | Two configuration roots for one key. |
| Distinct codes for wrong use and for a failed run | A caller can tell a typo from a database problem. | Three codes to remember. |
| `Program.cs` passes its own folder, not the working directory | `scaffold` searches for the repository root from the folder the program was built into, so the folder a run starts from does not decide where the files go. | `scaffold` works only from a build inside the repository. |

## Dependencies

- Project references: [PromptToPixels.Data](../PromptToPixels.Data/README.md), for the schema
  scripts, the runner, the scaffolding code, and `SchemaToolCommand`.
- NuGet packages, each 10.0.15: `Microsoft.Extensions.Configuration` for `ConfigurationBuilder`,
  `Microsoft.Extensions.Configuration.EnvironmentVariables` for `AddEnvironmentVariables`,
  `Microsoft.Extensions.Configuration.UserSecrets` for `AddUserSecrets`, and
  `Microsoft.EntityFrameworkCore.Design`. Data references the design package privately, so it does
  not flow here, and this program runs Data's scaffolding code, so it brings the package itself.
- Targets `net10.0` with nullable reference types and implicit usings on. The SDK is pinned in
  [global.json](../../global.json).

## Build and test

From the repository root:

```shell
dotnet build
dotnet test --filter-not-trait "Category=Benchmark" --max-parallel-test-modules 1
```

This project has no test project. Every rule of the commands is tested through `SchemaToolCommand`
in [PromptToPixels.Data.Tests](../../tests/PromptToPixels.Data.Tests/README.md), and `Program.cs`
itself has no test. Toolchain rules are in [CLAUDE.md](../../CLAUDE.md).

## Not built yet

Nothing is listed for this project at the moment.
