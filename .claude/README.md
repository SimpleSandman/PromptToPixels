# Claude Code guardrails for this repo

`settings.json` holds permission rules that Claude Code enforces. `CLAUDE.md` holds instructions, which guide behavior but do not block anything. Rules are evaluated deny, then ask, then allow, and deny and explicit ask rules apply in every permission mode.

## The rules and why

| Group | Rules | Why |
|---|---|---|
| Default mode | `plan` | The mode a session starts in when nothing overrides it. The desktop app can override it (see the known limits). Switch modes in the session's mode picker |
| Allow | build, test, restore, `dotnet package list`, `git status`, `git diff`, `git log`, `git switch -c` | Read-only or routine commands, so they do not interrupt work |
| Ask | commit, push, merge, rebase, reset, checkout, restore, clean, branch deletes | Anything that records, publishes, or discards work needs a human decision |
| Ask | `rm`, `rmdir`, `Remove-Item`, `del` | Deleting files or folders |
| Ask | `sed`, `Set-Content`, `Add-Content`, `Clear-Content` | Changing files from the shell. File changes go through the edit tool (`CLAUDE.md`). `sed` once rewrote the line endings of 14 files here |
| Ask | Docker removals, `docker compose down` | Containers and volumes may hold local database state |
| Ask | `dotnet add`, `dotnet tool`, `winget`, `npm install`, `pip install` | Installing packages or tools |
| Ask | `lms` | Starting, stopping, or loading models in LM Studio |
| Ask | any command that names `run-gpu-handoff-benchmark` or `PROMPTTOPIXELS_RUN_BENCHMARK` | The hand script and the opt-in variable start the real GPU round trip, which the user runs by hand (`CLAUDE.md`). The `dotnet test` allow rule stays, because the Benchmark test skips itself unless that variable is exactly `1` |
| Deny | force push | Never rewrite remote history |
| Deny | `dotnet user-secrets` | Secrets are set and read by the user only |
| Deny | reading or writing `.env` and `.env.*` files in any folder | Secrets do not belong in the repo |
| Deny | reading or writing under any `bin` or `obj` folder | Build output is not source, and files such as `obj/project.assets.json` hold absolute local paths. `dotnet package list` shows the resolved packages instead (`CLAUDE.md`, rule 12) |
| Deny | editing this `settings.json` | The agent must not loosen its own guardrails. The user edits it by hand |

## Known limits (be honest about these)

- **Rules are a seatbelt, not a sandbox.** Shell rules match command text, so an equivalent command written differently can slip past a pattern. The real protection is keeping secrets out of the repo and reviewing every diff.
- **Bash rules do not cover PowerShell on Windows.** That is why every shell rule appears twice. A user report describes Claude switching from Bash to PowerShell after a Bash deny rule blocked it.
- **PowerShell allow rules may still prompt.** Several open reports describe allow-listed PowerShell commands prompting anyway. That costs convenience, not safety.
- **Accept edits mode approves more than edits.** Claude Code's docs list `mkdir`, `touch`, `rm`, `rmdir`, `mv`, `cp`, and `sed` as running without a prompt in that mode for paths in the working folder, and `Set-Content`, `Add-Content`, `Clear-Content`, and `Remove-Item` in PowerShell. An ask rule prompts in every mode, which is why `sed`, `rmdir`, and the three cmdlets are in the ask list. `mkdir`, `touch`, `mv`, and `cp` have no rule here.
- **The desktop app can start a session in another mode.** Claude Code's docs say the desktop app remembers the mode last picked for a folder, except Plan, and opens new sessions there in that mode ahead of `defaultMode`. On 2026-11-17 a new session in this repo opened in Accept edits. So the user sets Plan before pasting a task, and `CLAUDE.md` tells the agent to propose a plan before changing any file. Neither is enforced.
- **The two benchmark ask rules are not proven by a test.** In Manual and Accept edits modes a command that runs the hand script or sets the variable prompts anyway, so a prompt there does not show that the rule matched. Claude Code's docs do not describe how a PowerShell assignment such as `$env:NAME = '1'` is matched. The rules also prompt for a read-only shell command that names either one.
- **The `bin` and `obj` rules cover Claude's file tools, not every process.** Claude Code's docs say a `Read` deny rule applies to the built-in file tools (best effort for the search tools), also blocks the edit and write tools on the same path, and applies to file commands Claude Code recognizes in Bash, such as `cat`, `head`, and `tail`. It does not apply to a command that reads files without naming them or to a subprocess, which is why `dotnet build` and `dotnet test` still work. The docs do not say whether PowerShell file cmdlets are covered. The two patterns start with `**/`, which matches at any depth under the session's current directory, so they assume a session opened at the repo root. `dotnet package list` restores first unless `--no-restore` is passed (Microsoft Learn), and restore is already allowed.
- **Path rules here are relative to the current directory.** Claude Code's docs say a `path` or `./path` rule is relative to the session's current directory, a `/path` rule in this file is relative to the project root, and Windows paths are converted to POSIX form before matching. The docs give `Read(./.env)` as matching only the `.env` file in the current directory, and `Read(**/.env)` as matching any `.env` at or under it. So the two `.env` rules start with `**/`, like the `bin` and `obj` rules, and all four assume a session opened at the repo root. They do not block a `.env` file in a folder above it. `Read(**/.env.*)` also blocks a template such as `.env.example`. The rule for `settings.json` still uses `./`.