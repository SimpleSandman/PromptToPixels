---
name: verify
description: Build the solution and run the non-benchmark tests, then report the results as text. Use after any code change, before any commit, and whenever the user asks whether the build or tests pass.
---

# Verify

Run these from the repository root, in order, and stop at the first failure:

1. `dotnet build --nologo`
2. `dotnet test --filter-not-trait "Category=Benchmark"`
3. `powershell -NoProfile -File scripts/check-readmes.ps1` (fails if any project folder, meaning any folder with a .csproj, has no README.md; exit code 1 lists those folders, and exit code 2 means the check could not run)

Report:

- each command exactly as it was run
- pass or fail, with the test counts (passed, failed, skipped)
- for each failure: the test name and its first error message, as text
- the README check output: every project folder it lists as missing a README.md, or the folder count when none are missing

Rules:

- Never describe a failure as fixed unless these commands were re-run after the fix and passed.
- Never run benchmark-tagged tests or the measurement harness from this skill. They load models on the real GPU and run only when the user asks.
- If no solution exists yet, say so instead of creating one.