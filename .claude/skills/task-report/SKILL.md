---
name: task-report
description: Write the final report for a task as text. Use at the end of every task, after the last change, after a stop, and whenever the user asks for the task report.
---

# Task report

The user pastes this report into a review. Every item is plain text, and every number
comes from a command that ran in this session.

## Before writing

1. If any file changed since your last `solution-check` run, run the `solution-check`
   skill now. After a stop, leave this step out (see "After a stop").
2. Run these two commands, each by itself:
   - `git status --short --branch --untracked-files=all`
   - `git diff --stat`

## After a stop

The section "Decisions" of `CLAUDE.md` says what a stop is. When the report follows a
stop, three things change:

- Do not run the `solution-check` skill for this report. Run the two git commands of
  step 2: they change nothing.
- Open the report with an item 0, **Stop.** Name the stop condition, by its number in
  `CLAUDE.md` or in the task's own words. Give the command or the action that led to it,
  exactly as run, and its output or the refusal as text. Say what state the files are
  in: which planned changes are done, which are half done, and which are not started.
- Write items 1 to 14 as far as they apply. Item 4 gives the last `solution-check` run,
  if there was one, and names every file changed since that run. An item that the stop
  left empty gets "not reached".

## The report, in this order

1. **Summary.** What changed and why, in a few lines, and which tests cover it.
2. **Plan differences.** Anything you added, left out, or did differently from the
   approved plan, and why. Write "none" if there are none.
3. **Commands.** Every command you ran, exactly as run, with its pass or fail result.
4. **Check results.** Everything the `solution-check` skill reports, from the run made
   after your last change.
5. **Test counts against the task.** The expected counts the task gave beside the actual
   counts, for each project and in total, with skipped tests counted separately. Explain
   any difference.
6. **Git state.** The full output of the two commands above. The first line of the
   status output names the branch. `git diff --stat` leaves out new files that git does
   not track yet, and the status output lists those with `??`.
7. **Interpretations.** Anything in the task you had to interpret, and how.
8. **Sentences beyond the facts.** Every comment or README sentence about an external
   system (ComfyUI, LM Studio, Windows, a NuGet package, the SDK) that the task's facts
   list does not give, quoted, with what it rests on. Write "none" if there are none.
9. **Outside the repo.** What you put in your session scratchpad, or "scratchpad not
   used". Any file you read outside the repo, or "no reads outside the repo".
   The plan file, if plan mode wrote one, by its shortened location (see the rules).
10. **Not verified.** Anything you could not run or check, and the statements you are
    least sure of.
11. **Corrected sentences.** Every sentence you corrected under rule 14 of `CLAUDE.md`,
    old and new, with its file. Write "none" if there are none.
12. **Dialogs.** Every permission dialog you know you caused: its command or its file,
    and whether the user allowed or declined it. Write "none known" if you know of none.
13. **Diagrams.** Every Mermaid diagram you added or changed in a README, each in a code
    block of its own, with its file. Write "none" if there are none.
14. **Task extras.** Any further items the task asks for in its report.

## Rules

- Report only what ran in this session. Never copy a count from the task or from an
  earlier session.
- Do not run `git add`, including `git add -N`, to make the diff output fuller.
- Write no local path in the report. In every path, also inside quoted command
  output, replace the part before the repository folder with `<repo>` and the user
  profile folder with `<user profile>`. A plan file is
  `<user profile>\.claude\plans\<file name>`. This rule comes before "exactly as
  run" in item 3.
- Do not ask whether to commit and do not offer to. The report is the last thing you
  write.
