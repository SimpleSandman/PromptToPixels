# PromptToPixels: Instructions for Claude Code

Personal portfolio project. It is not employer work. Keep employment details out of every file.

## Toolchain and commands

- .NET 10 (LTS). global.json pins the SDK to the 10.0 line and every project targets net10.0. `Directory.Build.props` in the repo root sets the target framework, nullable reference types, and implicit usings for every project, so a project file does not set them. Never retarget or use a newer SDK without asking.
- Package versions are set in `Directory.Packages.props` in the repo root, with one `PackageVersion` line for each package. A project file names a package in a `PackageReference` with no `Version` attribute. `nuget.config` makes nuget.org the only package source. Do not add a package source or a `Version` attribute. If a restore or a build shows a NuGet warning, stop and ask.
- Tests: xunit.v3 version 4.0.3 on Microsoft Testing Platform. Its version is the `xunit.v3` line in `Directory.Packages.props`, and a test project names it in a `PackageReference` with no `Version` attribute. Test projects need <OutputType>Exe</OutputType>. Do not add xunit.runner.visualstudio or Microsoft.NET.Test.Sdk, which are for VSTest. If a build or test run seems to need them, stop and ask.
- Build: `dotnet build`
- Tests for every change: `dotnet test --filter-not-trait "Category=Benchmark"` (xUnit on MTP does not accept the VSTest `--filter` syntax)
- The tests in `PromptToPixels.Data.Tests` and `PromptToPixels.Api.Tests` that touch a database need the local Postgres from `compose.yaml`. The user starts it with `docker compose up -d --wait`. If those tests fail with `No connection string for the test database` or `Could not connect to the test database`, stop and ask the user. Do not start, stop, or remove the container yourself, and never run `docker compose config`, which prints the file with the password filled in.
- Never start the API by a command: no `dotnet run` for `src/PromptToPixels.Api`, no start of its built program, and no launch profile. Tests start it inside the test process: in memory, and in `KestrelBodyLimitTests` on Kestrel at the loopback address with a port that the system picks.
- The user applies the schema scripts to the development database, with `dotnet run --project src/PromptToPixels.SchemaTool -- apply`. Never run the `apply` command yourself. Tests apply the scripts to scratch databases only.
- The EF Core model in `src/PromptToPixels.Data/Persistence/Generated` is written by `dotnet run --project src/PromptToPixels.SchemaTool -- scaffold`. The command builds a scratch database from the schema scripts, generates the model from it, and drops that database. It does not change the development database. Run it only when a task asks for it. If it prints a line that does not start with `Wrote`, stop and ask.
- Benchmarks and the measurement harness load and unload models on the real GPU. The Benchmark-tagged test runs only when the environment variable `PROMPTTOPIXELS_RUN_BENCHMARK` is exactly `1`, and only `scripts/run-gpu-handoff-benchmark.ps1` sets it. The user runs that script by hand. Never run it and never set that variable, even when a task seems to call for it. Stop and ask instead.
- Run each command by itself, exactly as the task or a skill gives it. No loops, shell variables, command substitution, pipes, or appended `echo`.
- Change files with the edit tool, never with `sed`, `Set-Content`, or shell redirection. `sed` once rewrote the line endings of 14 files in this repo.

## Working rules

Start every task by proposing a plan. Do not create, edit, or delete any file until the user approves it. This holds in every permission mode, because a session does not always open in Plan mode.

Before you plan, run these three commands, each by itself, and compare each result with what the task gives: `git branch --show-current` for the branch, `git rev-parse --short HEAD` for the commit, and `git status --short`, which prints nothing unless the task says otherwise. On any other result, stop (see "Decisions"). A check that the task gives no value for is left out.

Your plan lists every file you will create, change, or delete, with each deletion named as one. For a task with a test table it holds a table that maps every row to its test method name, with the case count of each row and the totals for each class. It names anything in the task that you had to interpret, and anything you would add, such as a rule with no test or a helper that two test classes share, with the new totals. An addition is made only when the approved plan holds it.

1. Work on a branch, never on main. Never stage, commit, push, or merge. The user reviews every diff in Visual Studio and commits by hand. Do not ask whether to commit and do not offer to.
2. Small changes, one concern each. No reformatting churn or unrelated whitespace edits.
3. Every deterministic behavior gets an xUnit test in the same change. Bug fixes start with a failing test. Three limits apply. Write no test for what the language guarantees, such as record equality or a required member, and none that only says a constant's value again. A null guard keeps its test. A helper or a test double gets tests of its own only when it compares, decides, or guards. A test that only observes how the framework or a package behaves is written only where product code or a README sentence depends on that behavior.
4. Comment everything you write: what it proves and why. Each test class gets a short "Interview angle" comment. Write for a reader who never saw the task: no row id of a test table, no step number, and no "this task" in a committed file.
5. After a change, run the `solution-check` skill. End every task with the `task-report` skill, which reports the commands, the results, and any failures as text. Never say tests passed unless they ran in this session.
6. Never read, create, or commit secrets (`.env` files, tokens, connection strings with passwords). Connection strings come from user secrets through `Name=ConnectionStrings:...`, which the user sets. The one exception is `.env.example`, a committed template that holds placeholder values only: you may read and edit it, and you never put a real value in it.
7. Stay inside this repo, for reads as well as writes. Do not open or search files anywhere else, including the NuGet package cache and the SDK folders. If you need a package or SDK fact that the task does not give, say so in your plan or report. There are two exceptions. The first is your session scratchpad, for throwaway checks only: say in your report what you put there, and never move anything from it into the repo without asking. The second is the plan file that plan mode keeps outside the repo: write your plan there and nothing else, and say in your report that it exists. Name that file as `<user profile>\.claude\plans\<file name>` in every message, never by its full path. Ask before installing anything, deleting files, or touching LM Studio, ComfyUI, or Docker containers and volumes.
8. The versioned SQL scripts are the schema source of truth. A merged schema script is never edited, renamed, or moved: a change is a new script with the next number. A schema script uses no `IF NOT EXISTS` and no `IF EXISTS`. Never create, edit, or delete a file in `src/PromptToPixels.Data/Persistence/Generated`: the `scaffold` command writes those files, and a test compares them with a fresh scaffold. That folder holds generated files only. Customize in partial classes in `src/PromptToPixels.Data/Persistence` and in `OnModelCreatingPartial`.
9. Every project folder (any folder with a .csproj) has a README.md written with the `project-readme` skill. Update it in the same change whenever the project's behavior, structure, or dependencies change.
10. Windows-only APIs live in classes marked `[SupportedOSPlatform("windows")]`, behind an interface. Outside tests, only a factory that checks `OperatingSystem.IsWindows()` creates them. CA1416 is a build error (`.editorconfig`). Never suppress it or change its severity.
11. State a fact about an external system (ComfyUI, LM Studio, Windows, a NuGet package, the SDK) in a comment or README only when the task's facts list gives it or a command you ran in this session shows it. Keep what was observed and the reason for a design in separate sentences. Quote every other such sentence in your report so it can be checked.
12. Do not open or search anything under a `bin` or `obj` folder. They hold build output, and files there contain local paths. To see which packages a project resolves, run `dotnet package list --project <path to the csproj> --include-transitive --no-restore` and take only package names and versions from its output.
13. New code uses no reflection: no `using System.Reflection`, no call to a member of that namespace, and no test that inspects a type through it. `Assert.IsType<T>` is allowed. The uses that exist stay as they are unless the task names one. If the work seems to need reflection, stop.
14. A sentence that your change makes false may be corrected, text only: a sentence in a comment or in a project README, in any file that rule 16 does not close. Change no code for it, and quote each such sentence in your report, old and new, with its file.
15. In `src/PromptToPixels.Domain` and `src/PromptToPixels.Data` every `await` uses `ConfigureAwait(false)`. Test code does not use it. In any other project, follow the files that are there. New code under `src` takes the current time from a `TimeProvider` that it is given, and never from `DateTime.UtcNow`, `DateTimeOffset.UtcNow`, or `DateTime.Now`.
16. Off limits unless the task names the file: the repo-root `README.md`, `CLAUDE.md`, everything under `.claude` and under `scripts`, `compose.yaml`, `Directory.Packages.props`, `Directory.Build.props`, `nuget.config`, every project file, the schema scripts in `src/PromptToPixels.Data/Schema/Scripts`, and the generated model (rule 8). Add no package and no project unless the task names it.

## Decisions

Design decisions and specs come from the user. If a spec is missing or ambiguous, ask instead of guessing. If an approach, command form, or package version that the task specifies fails, stop and report it. Do not switch to another by yourself.

Stop means: change nothing more, and report what you saw with the `task-report` skill. Do not try another way, another package version, or another command form. A command that a permission rule refuses and a dialog that the user declines are stops as well: do not retry the command, and do not try another spelling or another tool.

Stop when any of these happens, and when anything happens that the task lists as a stop condition:

1. A check before the plan, or a baseline run that the task asks for, gives another result than the task names.
2. A build or a restore shows a warning or an error that the task does not explain.
3. A test that the task specifies fails while the code follows the task. Do not change the expected result, and do not change the rule.
4. A test that existed before the task fails. Never run again for a pass.
5. A result differs between two runs of the same test.
6. The work seems to need a file that rule 16 closes, a package, a project, or reflection.

## Content scope (details in the project's content policy)

- SFW only: the only rating in scope is Anima's `safe` tag (Gelbooru General). Never write prompts, workflow fixtures, test data, or sample text outside it. When in doubt, treat it as out of scope.
- No artist tags anywhere. Rating tags are added by code, never by the LLM.
- No model files (.safetensors, .gguf, .ckpt) in the repo or Docker images. Generated images stay in ComfyUI's output folder, not the repo.