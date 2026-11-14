# PromptToPixels: Instructions for Claude Code

Personal portfolio project. It is not employer work. Keep employment details out of every file.

## Toolchain and commands

- .NET 10 (LTS). global.json pins the SDK to the 10.0 line and every project targets net10.0. Never retarget or use a newer SDK without asking.
- Tests: xunit.v3 version 4.0.3 on Microsoft Testing Platform. Add it only with `dotnet add package xunit.v3 --version 4.0.3`. Test projects need <OutputType>Exe</OutputType>. Do not add xunit.runner.visualstudio or Microsoft.NET.Test.Sdk, which are for VSTest. If a build or test run seems to need them, stop and ask.
- Build: `dotnet build`
- Tests for every change: `dotnet test --filter-not-trait "Category=Benchmark"` (xUnit on MTP does not accept the VSTest `--filter` syntax)
- Benchmarks and the measurement harness: only when the user asks, because they load and unload models on the real GPU

## Working rules

1. Work on a branch, never on main. Do not commit, push, or merge unless the user asks. The user reviews every diff in Visual Studio first.
2. Small changes, one concern each. No reformatting churn or unrelated whitespace edits.
3. Every deterministic behavior gets an xUnit test in the same change. Bug fixes start with a failing test.
4. Comment everything you write: what it proves and why. Each test class gets a short "Interview angle" comment.
5. After a change, run the `verify` skill and report the commands, the pass or fail summary, and any failures as text. Never say tests passed unless they ran in this session.
6. Never read, create, or commit secrets (`.env` files, tokens, connection strings with passwords). Connection strings come from user secrets through `Name=ConnectionStrings:...`, which the user sets.
7. Stay inside this repo. The one exception is your session scratchpad, for throwaway checks only: say in your report what you put there, and never move anything from it into the repo without asking. Ask before installing anything, deleting files, or touching LM Studio, ComfyUI, or Docker containers and volumes.
8. The versioned SQL scripts are the schema source of truth. Never hand-edit scaffolded EF Core files; customize in partial classes and `OnModelCreatingPartial`.
9. Every project folder (any folder with a .csproj) has a README.md written with the `project-readme` skill. Update it in the same change whenever the project's behavior, structure, or dependencies change.

## Decisions

Design decisions and specs come from the user. If a spec is missing or ambiguous, ask instead of guessing.

## Content scope (details in the project's content policy)

- SFW only: the only rating in scope is Anima's `safe` tag (Gelbooru General). Never write prompts, workflow fixtures, test data, or sample text outside it. When in doubt, treat it as out of scope.
- No artist tags anywhere. Rating tags are added by code, never by the LLM.
- No model files (.safetensors, .gguf, .ckpt) in the repo or Docker images. Generated images stay in ComfyUI's output folder, not the repo.