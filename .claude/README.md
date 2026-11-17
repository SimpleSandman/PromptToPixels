# Claude Code guardrails for this repo

`settings.json` holds permission rules that Claude Code enforces. `CLAUDE.md` holds instructions, which guide behavior but do not block anything. Rules are evaluated deny, then ask, then allow, and deny and explicit ask rules apply in every permission mode.

## The rules and why

| Group | Rules | Why |
|---|---|---|
| Default mode | `plan` | Every session starts by proposing a plan for the user to approve. Switch modes in the session's mode picker |
| Allow | build, test, restore, `git status`, `git diff`, `git log`, `git switch -c` | Read-only or routine commands, so they do not interrupt work |
| Ask | commit, push, merge, rebase, reset, checkout, restore, clean, branch deletes | Anything that records, publishes, or discards work needs a human decision |
| Ask | `rm`, `rmdir`, `Remove-Item`, `del` | Deleting files or folders |
| Ask | `sed`, `Set-Content`, `Add-Content`, `Clear-Content` | Changing files from the shell. File changes go through the edit tool (`CLAUDE.md`). `sed` once rewrote the line endings of 14 files here |
| Ask | Docker removals, `docker compose down` | Containers and volumes may hold local database state |
| Ask | `dotnet add`, `dotnet tool`, `winget`, `npm install`, `pip install` | Installing packages or tools |
| Ask | `lms` | Starting, stopping, or loading models in LM Studio |
| Deny | force push | Never rewrite remote history |
| Deny | `dotnet user-secrets` | Secrets are set and read by the user only |
| Deny | reading `.env` files | Secrets do not belong in the repo |
| Deny | editing this `settings.json` | The agent must not loosen its own guardrails. The user edits it by hand |

## Known limits (be honest about these)

- **Rules are a seatbelt, not a sandbox.** Shell rules match command text, so an equivalent command written differently can slip past a pattern. The real protection is keeping secrets out of the repo and reviewing every diff.
- **Bash rules do not cover PowerShell on Windows.** That is why every shell rule appears twice. A user report describes Claude switching from Bash to PowerShell after a Bash deny rule blocked it.
- **PowerShell allow rules may still prompt.** Several open reports describe allow-listed PowerShell commands prompting anyway. That costs convenience, not safety.
- **Accept edits mode approves more than edits.** Claude Code's docs list `mkdir`, `touch`, `rm`, `rmdir`, `mv`, `cp`, and `sed` as running without a prompt in that mode for paths in the working folder, and `Set-Content`, `Add-Content`, `Clear-Content`, and `Remove-Item` in PowerShell. An ask rule prompts in every mode, which is why `sed`, `rmdir`, and the three cmdlets are in the ask list. `mkdir`, `touch`, `mv`, and `cp` have no rule here.
- **Path rules here are relative to the current directory.** Claude Code's docs say a `./path` rule is relative to the session's current directory, a `/path` rule in this file is relative to the project root, and Windows paths are converted to POSIX form before matching. The three path rules use `./`. Unverified: whether `Read(./.env)` also matches a `.env` file in a subfolder.