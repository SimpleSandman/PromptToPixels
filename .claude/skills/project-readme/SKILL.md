---
name: project-readme
description: Write or update the developer README.md at the root of a project folder (a folder containing a .csproj). Use when creating a project, when a change alters a project's behavior, structure, public types, or dependencies, or when asked for project documentation.
---

# Project README

Each project folder gets one README.md for developers. It explains what the
code does today and why it is shaped that way. It is not marketing and not a
changelog.

## Rules

- Describe only what exists in the code and tests right now. Read them first.
  Never describe planned work as if it exists.
- Planned or missing work goes only in the "Not built yet" section.
- Explain responsibilities and decisions. Do not list every member or copy
  method signatures, because they drift. Link to files with relative paths.
- Every design decision gets its reason and its tradeoff in a sentence or two.
- The file has no line limit. Each section below has a size of its own.
  When a change touches a section, bring that section to its size, and
  leave the sections it does not touch as they are.
- Short sentences, plain words, no em dashes.
- No secrets, no local machine paths or usernames, and no employment
  details.
- Respect the content scope in CLAUDE.md. No image prompts or sample outputs.
- Do not repeat CLAUDE.md or another README. Link to it.
- When a change makes any statement false, fix the README in the same change.
- Use a pattern word only where the code makes it true, and beside the
  type it names: "aggregate", "repository" in the pattern sense, "port",
  and "value object". "Entity" means a generated EF Core class. A recorded
  status change is an "event", the code's word. Say once that nothing
  subscribes to it. In a section that a change touches, replace "entry"
  where it means such a change.
- Do not write "domain event", "domain service", "bounded context", or
  "ubiquitous language" about this repository, and do not call the
  project "DDD" or "Domain-Driven Design". The code has none of the
  four today. The list changes only when a task builds one of them
  and says so.

## Diagrams

A Mermaid diagram earns its place when it shows what prose shows badly:
the order of calls between several types, the states of a value and the
moves between them, or the branches of a decision.

- Draw one only for a flow that crosses three or more types, for a state
  machine, or for a decision with three or more outcomes. A flow that one
  sentence can give gets no diagram.
- A flow or a state machine goes in "How it works". The branches of a
  decision go directly under the "Design decisions" table. A test project
  gets a diagram only for a fixture or a host that several test classes
  share, in "Fixtures".
- A diagram replaces prose and does not repeat it. Put one or two
  sentences above it that say what it shows and what it leaves out.
- Every box, participant, and state carries the name of a type, a method,
  or a state that exists in the code today, written as in the code.
  Nothing planned appears in a diagram, also not marked as planned.
- Use only `sequenceDiagram`, `stateDiagram-v2`, and `flowchart TD` or
  `flowchart LR`. At most twelve boxes, participants, or states in one
  diagram, and at most two diagrams in one README. Split or simplify a
  larger one.
- Plain text only: labels of a few words that hold nothing besides
  letters, digits, spaces, and dots, so a generic type is named without
  its type argument. No colors, styles, themes, icons, links, HTML, or
  init directive.
- Write it as a fenced code block with the language `mermaid`.
- You cannot render a diagram in a session. Read it once more, line by
  line, against the code, and quote every new or changed diagram in your
  report.
- When a change makes a diagram false, fix or remove it in the same
  change, like any other statement.

## Sections for a source project, in this order

1. `# <Project name>` and a two or three sentence summary: what it is for and
   what calls it.
2. `## Status`: what works today, as a short list.
3. `## What is in here`: a table with columns Folder, Responsibility, Key types.
4. `## How it works`: the main flow, in a few short paragraphs. Give the
   order in which things happen and name the class that does each part.
   The detail lives in the class comments: point to the file, and do not
   retell it. A diagram can carry the flow (see "Diagrams").
5. `## Design decisions`: a table with columns Decision, Reason, Tradeoff.
   One row for each decision, with a sentence or two in each cell.
6. `## Dependencies`: first the project's side of the reference rule, as its
   row in `tests/PromptToPixels.Solution.Tests/References/ReferenceTable.cs`
   gives it: core, adapter, host, or tool, with a relative link to that file.
   Then project references and NuGet packages, and why each is needed. Say
   "none" if there are none.
7. `## Build and test`: the exact commands from CLAUDE.md that apply here.
8. `## Not built yet`: what later work will add, clearly marked as not existing.

## Sections for a test project, in this order

1. `# <Project name>` and a summary: which project it tests and what kind of
   tests these are.
2. `## How to run`: the exact commands, including the trait filter, and what
   the Benchmark category means.
3. `## What is covered`: a table with columns Test class, Covers, Notable cases.
   One row for each test class. Name the notable cases in a few words, and
   do not list the cases one by one.
4. `## Conventions`: naming pattern, the "Interview angle" comment, boundary
   tests, culture-sensitive tests. Only what a reader needs to write the
   next test in the same way, in a sentence or two each.
5. `## Fixtures`: each fixture file, where it came from, how it was sanitized.
6. `## Toolchain`: test framework and runner versions, and anything unusual
   in the project file.
7. `## Not covered yet`: gaps, clearly marked.

## Before finishing

- Re-read each claim against the code. Remove anything you cannot point to in
  a file.
- Check that relative links resolve.
- Tell the user which statements you are least sure of.
