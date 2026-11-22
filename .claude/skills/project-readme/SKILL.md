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
- Keep it under about 150 lines, or about 250 where the project covers
  several subsystems. Short sentences, plain words, no em dashes.
- No secrets, no local machine paths or usernames, and no employment
  details.
- Respect the content scope in CLAUDE.md. No image prompts or sample outputs.
- Do not repeat CLAUDE.md or another README. Link to it.
- When a change makes any statement false, fix the README in the same change.

## Sections for a source project, in this order

1. `# <Project name>` and a two or three sentence summary: what it is for and
   what calls it.
2. `## Status`: what works today, as a short list.
3. `## What is in here`: a table with columns Folder, Responsibility, Key types.
4. `## How it works`: the main flow or ideas, in a few short paragraphs.
5. `## Design decisions`: a table with columns Decision, Reason, Tradeoff.
6. `## Dependencies`: project references and NuGet packages, and why each is
   needed. Say "none" if there are none.
7. `## Build and test`: the exact commands from CLAUDE.md that apply here.
8. `## Not built yet`: what later work will add, clearly marked as not existing.

## Sections for a test project, in this order

1. `# <Project name>` and a summary: which project it tests and what kind of
   tests these are.
2. `## How to run`: the exact commands, including the trait filter, and what
   the Benchmark category means.
3. `## What is covered`: a table with columns Test class, Covers, Notable cases.
4. `## Conventions`: naming pattern, the "Interview angle" comment, boundary
   tests, culture-sensitive tests.
5. `## Fixtures`: each fixture file, where it came from, how it was sanitized.
6. `## Toolchain`: test framework and runner versions, and anything unusual
   in the project file.
7. `## Not covered yet`: gaps, clearly marked.

## Before finishing

- Re-read each claim against the code. Remove anything you cannot point to in
  a file.
- Check that relative links resolve.
- Tell the user which statements you are least sure of.
