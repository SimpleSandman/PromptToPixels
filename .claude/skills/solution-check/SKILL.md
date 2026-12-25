---
name: solution-check
description: Build the solution, run the non-benchmark tests for the solution and for each test project, check the READMEs and whitespace, then report the results as text. Use after any code change, before the task report, and whenever the user asks whether the build or tests pass.
---

# Solution check

Run these from the repository root, in order, each command by itself. When a command fails, run none of the later ones:

1. `dotnet build --nologo --no-incremental` (a full rebuild, so that the warning count comes from a compile made in this run)
2. `dotnet test --filter-not-trait "Category=Benchmark"`
3. One command for each test project under `tests/`: `dotnet test --project <path to the .csproj> --filter-not-trait "Category=Benchmark"`. A test project is a project file whose name ends in `.Tests.csproj`. A project under `tests/` with any other name is a helper library with no tests of its own, so it gets no command. Find the .csproj files with your file search tool, not a shell loop.
4. `powershell -NoProfile -File scripts/check-readmes.ps1`, run with the Bash tool and typed exactly as written. An allow rule covers that exact text in the Bash tool only, so the same command in the PowerShell tool stops at a permission dialog (fails if any project folder, meaning any folder with a .csproj, has no README.md; exit code 1 lists those folders, and exit code 2 means the check could not run)
5. `git diff --check` (lists trailing whitespace and similar errors in changed files that git already tracks, and prints nothing when there are none. It does not look at new files that git does not track yet)

Report:

- each command exactly as it was run
- the warning and error counts from the build
- for the solution run and for each test project: total, passed, failed, and skipped
- whether the per-project totals add up to the solution total
- each skipped test's name and the reason it reported
- for each failure: the test name and its first error message, as text
- the README check output: every project folder it lists as missing a README.md, or the folder count when none are missing
- the `git diff --check` output, or "no output". Say so when the change adds new files, because that command did not check them

Rules:

- Never describe a failure as fixed unless these commands were re-run after the fix and passed.
- Never run benchmark-tagged tests or the measurement harness from this skill. They load models on the real GPU and run only when the user asks.
- Whether a failure ends the task is decided by the section "Decisions" of `CLAUDE.md`, not by this skill.