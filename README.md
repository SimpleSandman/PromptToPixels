# PromptToPixels

A .NET 10 backend around local AI image generation, built one phase at a time. The goal is one
coherent system: a client submits a prompt, the request is stored and queued, and a worker runs it
through a prompt refiner, an image generator, and a captioner that take turns on a single GPU.

Most of that does not exist yet. This README says what is built today and what is not. It is a
personal project and not employer work.

## Status as of 2026-12-03

| Area | What exists today | Where |
|---|---|---|
| GPU handoff measurement | A harness that drives one round trip on the real GPU (two image generations, a free, an LLM load, and an eject), samples memory after each step, checks the rows against limits, and writes them to files. Four recorded runs from one machine are committed as evidence. | [src/PromptToPixels.Harness](src/PromptToPixels.Harness/README.md), [measurements/gpu-handoff](measurements/gpu-handoff/README.md) |
| External systems | A ComfyUI HTTP client with parsers for the responses it reads, the committed ComfyUI workflow graph, an LM Studio controller that drives the `lms` command-line tool, and Windows-only readers for GPU memory and system memory. | [src/PromptToPixels.Integrations](src/PromptToPixels.Integrations/README.md) |
| Domain model | One `Job` with three stages (Refine, Generate, Caption), the rules that move it from Queued to a final status, the status changes it records, and the rules that say whether a request for a job is valid. | [src/PromptToPixels.Domain](src/PromptToPixels.Domain/README.md) |
| Data | Two numbered SQL schema scripts that create four tables: jobs, their stages, a log of their status changes, and a journal of applied scripts. A runner that applies the scripts in order, one transaction per script, and records each one with a hash of its text, so that a changed script fails the next run. The code that creates and drops scratch databases on a local PostgreSQL, for tests. No EF Core model or repository exists yet. | [src/PromptToPixels.Data](src/PromptToPixels.Data/README.md) |
| Schema tool | A console project with one command, `apply`, which applies the schema scripts to a database. Its logic is a class in the Data project, where the tests run it. | [src/PromptToPixels.SchemaTool](src/PromptToPixels.SchemaTool/README.md) |
| Tests | 1280 tests in four test projects, counted without the one Benchmark test. The schema tool has no test project of its own. Most tests are deterministic and run in process. The exceptions are named in the test READMEs: database tests that need the local PostgreSQL, and two live tests that read the real machine. The Benchmark test drives the real GPU and runs only by hand. | [tests](tests) |

## Not built yet

Planned, in this order. None of it exists in this repository yet, and any of it may change.

1. The rest of the first backend slice: an EF Core model and an HTTP API for jobs.
2. An identity provider and JWT-protected endpoints.
3. A message queue and a worker that runs the three stages, with real and stub versions of the
   image and LLM backends.
4. Dockerfiles and a CI pipeline with security scanning.
5. Tracing, metrics, and health checks.
6. A deployment to Azure that runs the stub backends only.

## Build and test

You need the .NET 10 SDK. `global.json` pins the SDK to the 10.0 line. From the repository root:

```shell
dotnet build
dotnet test --filter-not-trait "Category=Benchmark"
```

- The tests use xunit.v3 on Microsoft Testing Platform, so the VSTest `--filter` syntax does not
  apply.
- The database tests in `PromptToPixels.Data.Tests` need the local PostgreSQL from
  [compose.yaml](compose.yaml) and one connection string. The steps are in the
  [Data.Tests README](tests/PromptToPixels.Data.Tests/README.md#how-to-run). Without them those
  tests fail.
- The schema scripts are applied to the local development database by hand, with
  `dotnet run --project src/PromptToPixels.SchemaTool -- apply`. The command reads the same
  connection string as the database tests. The tests do not need this step, because they apply
  the scripts to scratch databases of their own. See the
  [SchemaTool README](src/PromptToPixels.SchemaTool/README.md).
- The one `Benchmark` test loads and unloads models on a real GPU. The filter above leaves it out.
  It runs only when a hand script sets an opt-in variable. See the
  [Harness.Tests README](tests/PromptToPixels.Harness.Tests/README.md#how-to-run).
- Development happens on Windows. [scripts/check-linux-build.ps1](scripts/check-linux-build.ps1)
  builds the committed code and runs the everyday tests in a Linux container, with a throwaway
  PostgreSQL for the database tests.

## Models and content scope

- No model files are in this repository. The committed ComfyUI workflow expects the
  [Anima](https://huggingface.co/circlestone-labs/Anima) image model and its companion files, and
  the harness expects ComfyUI and LM Studio to run on the same machine.
- Anima has its own license, which is not the license of this repository. Read it on the model
  page before you use the model.
- The image backend is for one user on one local machine. Nothing here exposes it to other people.
- Content is safe-for-work only. The rules for prompts, fixtures, and test data are under
  "Content scope" in [CLAUDE.md](CLAUDE.md).

## How the code is written

This project is written with AI assistance, and the history shows where.

- **Specs.** Each task starts from a spec that is drafted with an AI chat assistant and that I
  review before it is used.
- **Code.** Claude Code, running locally in this repository, proposes a plan first. After I approve
  the plan, it writes the code and the tests and runs the build and the tests.
- **Review.** Each change comes with tests for its deterministic behavior. I review every plan and
  every diff, and I make every commit by hand. The agent does not commit, push, or merge.
- **Trailers.** A commit message ends with an `Assisted-by:` line when a tool wrote the change:
  `Claude Code` for an agent session, or `Claude (chat)` for text or a script written in a chat.
- **Guardrails.** The agent's standing rules are in [CLAUDE.md](CLAUDE.md). Its permission rules,
  and their known limits, are in [.claude/README.md](.claude/README.md).
- **Limits.** The GPU benchmark is run by hand, never by the agent. This way of working began in
  November 2026 and has been used on this repository only.

Test classes carry a short comment named "Interview angle": a question a reviewer might ask about
that code, and the answer in a sentence or two. They are there on purpose, as study notes.

## Repository layout

| Path | What it holds |
|---|---|
| `src/` | Five projects: Domain, Data, SchemaTool, Integrations, and Harness |
| `tests/` | One test project for each of them except SchemaTool, whose command is tested in the Data tests |
| `measurements/` | Recorded benchmark results. They are evidence, and no code reads them |
| `scripts/` | Three PowerShell scripts: the Linux build check, the README check, and the hand script for the GPU benchmark |
| `CLAUDE.md`, `.claude/` | Instructions and permission rules for Claude Code |
| `compose.yaml`, `.env.example` | The local PostgreSQL for development and for the database tests |

## License

The code in this repository is under the MIT License. See [LICENSE](LICENSE). That license covers
this repository only, and not any model or tool that the code talks to.
