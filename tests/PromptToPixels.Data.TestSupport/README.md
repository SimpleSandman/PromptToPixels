# PromptToPixels.Data.TestSupport

A helper library for tests that need the local Postgres. It reads the connection string for the
test database server, creates scratch databases on that server with a message that names the fix
when the server cannot be reached, and holds the one fixed time that the schema scripts are applied
with. It holds no test of its own. Its users are
[PromptToPixels.Data.Tests](../PromptToPixels.Data.Tests/README.md) and
[PromptToPixels.Api.Tests](../PromptToPixels.Api.Tests/README.md).

## Status

- `TestDatabaseSettings` reads the connection string from the environment variable
  `ConnectionStrings__PromptToPixels` or the user secret `ConnectionStrings:PromptToPixels`, and
  keeps which of the two gave it.
- `TestDatabaseSource` names those two sources.
- `TestDatabaseFactory` creates an empty scratch database, or one with the embedded schema scripts
  applied, through `ScratchDatabase` in [PromptToPixels.Data](../../src/PromptToPixels.Data/README.md).
- `FixedTime` holds 2026-01-02 03:04:05 UTC, the time the schema is applied with.

## What is in here

| Folder | Responsibility | Key types |
|---|---|---|
| (project root) | The connection string for the test database, scratch databases, and the fixed time | [TestDatabaseSettings](TestDatabaseSettings.cs), [TestDatabaseSource](TestDatabaseSource.cs), [TestDatabaseFactory](TestDatabaseFactory.cs), [FixedTime](FixedTime.cs) |

Every type is in the namespace `PromptToPixels.Data.TestSupport`.

## How it works

**The connection string.** `TestDatabaseSettings.Read` builds two configuration roots, one from the
environment variables and one from the user secrets, so it knows which source gave the value.
`Choose` takes the environment value when it is set, and the secret otherwise. With neither, it
throws with `NotConfiguredMessage`, which names the fix and points to the setup steps in the
[Data.Tests README](../PromptToPixels.Data.Tests/README.md#once-start-postgres-and-store-the-connection-string).
`ToString` names the source only, and no member writes the connection string to a message.

**The user secrets id.** `Read` calls `AddUserSecrets<TestDatabaseSettings>`, so the secrets id
comes from the assembly that holds that type. That is this library, so its project file carries
`UserSecretsId` `prompttopixels-dev`, and a test project that uses the helpers carries no id of its
own.

**Scratch databases.** `TestDatabaseFactory.CreateAsync` and `CreateWithSchemaAsync` call
`ScratchDatabase` and turn an `NpgsqlException` into an `InvalidOperationException` whose message
is `CannotConnectMessage` for the source, with the original exception inside. The message names the
source and the two likely causes, never the connection string. `CreateWithSchemaAsync` applies the
schema scripts with `FixedTime.Value` as the journal time.

**Where the helpers are tested.** In PromptToPixels.Data.Tests: `TestDatabaseSettingsTests` covers
`Choose`, the messages, `ToString`, and the constants. `ScratchDatabaseTests` covers the factory's
message for a wrong password. `SchemaJournalTests` checks that the fixture's journal rows hold the
fixed time. Every database test of that project reaches the server through these helpers, by way of
its fixtures. In PromptToPixels.Api.Tests, `ApiFixture` creates each class's scratch database with
`TestDatabaseFactory.CreateWithSchemaAsync` and `TestDatabaseSettings.Read`.

## Design decisions

| Decision | Reason | Tradeoff |
|---|---|---|
| The database helpers live in a library of their own | A second test project can use one copy of them. | One more project in the solution, and its types have to be public. |
| This library carries the `UserSecretsId` and the three configuration packages | `AddUserSecrets<TestDatabaseSettings>` takes the id from the assembly that holds that type, so the id belongs with the type. | A test project that uses the helpers does not show in its own project file where the connection string comes from. |
| Separate from [PromptToPixels.TestSupport](../PromptToPixels.TestSupport/README.md) | That library references only Domain and no package. These helpers need Data, and Npgsql through it, and the configuration packages. | Two helper libraries to know about. |
| `NotConfiguredMessage` points to the Data.Tests README | The setup steps are written once, beside the database tests they serve. | The message names the README of another project. |
| No test package and no `OutputType` | The library holds no tests, so it builds as a plain class library. | Its helpers are tested in a project that uses them, not here. |

## Dependencies

- Project references: `PromptToPixels.Data`, for `ScratchDatabase`, and for Npgsql's
  `NpgsqlException`, which comes in through Data's package reference.
- NuGet packages, each 10.0.15 as set in [Directory.Packages.props](../../Directory.Packages.props):
  - `Microsoft.Extensions.Configuration`, for `ConfigurationBuilder`.
  - `Microsoft.Extensions.Configuration.EnvironmentVariables`, for `AddEnvironmentVariables`.
  - `Microsoft.Extensions.Configuration.UserSecrets`, for `AddUserSecrets`.
- `<UserSecretsId>prompttopixels-dev</UserSecretsId>` names the user's secrets file. The id is not a
  secret.
- Targets `net10.0` with nullable reference types and implicit usings on. The SDK is pinned in
  [global.json](../../global.json).

## Build and test

From the repository root:

```shell
dotnet build
dotnet test --filter-not-trait "Category=Benchmark" --max-parallel-test-modules 1
```

The second command runs the tests of the projects that use this library. Those tests need the
local Postgres, described in the
[Data.Tests README](../PromptToPixels.Data.Tests/README.md#how-to-run). Toolchain rules are in
[CLAUDE.md](../../CLAUDE.md).

## Not built yet

Nothing in this list exists today.

- Tests of its own. Its helpers are tested in PromptToPixels.Data.Tests.
