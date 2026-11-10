# Claude Code guardrails for this repo

`settings.json` holds permission rules that Claude Code enforces. `CLAUDE.md` holds instructions, which guide behavior but do not block anything. Rules are evaluated deny, then ask, then allow, and deny and explicit ask rules apply in every permission mode.

## The rules and why

| Group | Rules | Why |
|---|---|---|
| Default mode | `plan` | Every session starts by proposing a plan for the user to approve. Switch modes in the session's mode picker |
| Allow | build, test, restore, `git status`, `git diff`, `git log`, `git switch -c` | Read-only or routine commands, so they do not interrupt work |
| Ask | commit, push, merge, rebase, reset, checkout, restore, clean, branch deletes | Anything that records, publishes, or discards work needs a human decision |
| Ask | `rm`, `Remove-Item`, `del` | Deleting files |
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
- **Unverified:** the exact path semantics of `Read(...)` and `Edit(...)` on Windows. The guardrail smoke test checks them.