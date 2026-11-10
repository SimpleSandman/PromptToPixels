---
name: verify
description: Build the solution and run the non-benchmark tests, then report the results as text. Use after any code change, before any commit, and whenever the user asks whether the build or tests pass.
---

# Verify

Run these from the repository root, in order, and stop at the first failure:

1. `dotnet build --nologo`
2. `dotnet test --nologo --filter "Category!=Benchmark"`

Report:

- each command exactly as it was run
- pass or fail, with the test counts (passed, failed, skipped)
- for each failure: the test name and its first error message, as text

Rules:

- Never describe a failure as fixed unless these commands were re-run after the fix and passed.
- Never run benchmark-tagged tests or the measurement harness from this skill. They load models on the real GPU and run only when the user asks.
- If no solution exists yet, say so instead of creating one.