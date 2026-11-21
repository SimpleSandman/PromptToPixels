# GPU handoff measurements

Recorded results of the GPU round-trip benchmark: four real runs on one machine, copied here by
hand so that a reader can see what the harness measures. They are evidence. No code reads them.

## What a run is

ComfyUI (image generation) and a local LLM share one 16 GB GPU, so they take turns. One run drives
that handoff once: two image generations, a ComfyUI `/free` call, an LLM load, and an LLM eject.
The runner in [PromptToPixels.Harness](../../src/PromptToPixels.Harness/README.md) samples memory
after each step. The Benchmark test in
[PromptToPixels.Harness.Tests](../../tests/PromptToPixels.Harness.Tests/README.md) checks the
samples against six limits and writes two files per run:

- `<run id>.csv`: one row per step, with the dedicated and shared memory of the whole GPU (read
  from the Windows performance counters), the system RAM in use (total minus available), ComfyUI's
  own free-memory figure, and the time the step took.
- `<run id>.json`: the run id, the software stack, the six limits, and the result.

The run id is the UTC start time. Sizes are in GB of 1024 x 1024 x 1024 bytes.

| Step in the CSV | Sample taken after |
|---|---|
| `start` | Nothing. The run has changed nothing yet |
| `baseline` | An LLM unload, a `/free` call, and a 2 second wait |
| `generate_cold` | The first image generation of the run |
| `generate_warm` | The second image generation, with the next seed |
| `after_free` | A `/free` call and a 2 second wait |
| `llm_loaded` | The LLM load |
| `llm_ejected` | The LLM eject and a 2 second wait |

## How these runs were made

By hand with [scripts/run-gpu-handoff-benchmark.ps1](../../scripts/run-gpu-handoff-benchmark.ps1),
four times back to back on 2026-11-21. A run writes its files to the `artifacts/harness` folder,
which git ignores. These eight files were copied from there without edits.

| Condition | Value |
|---|---|
| GPU | AMD Radeon RX 9070 XT, 16 GB |
| GPU driver | 32.0.32015.16001 |
| Image generation | ComfyUI 0.44.2 with PyTorch 2.12.0+rocm7.14.0 |
| Workflow | `text-to-image.json` from PromptToPixels.Integrations, with a new seed for every generation |
| LLM | `qwen/qwen3.5-9b` at context length 8192, loaded through the LM Studio CLI on the `llama.cpp-win-x86_64-vulkan-avx2` runtime, version 2.71.0 |
| Before the first run | A cold restart of the PC. The other three runs followed with no restart |
| Session | Remote Desktop, which is why the driver string in the JSON files lists a Microsoft Remote Display Adapter |

## Results

All four runs passed all six limits. Every run id starts with `20261121T`, so the columns show
only the time part.

| Reading | `151154Z` | `151311Z` | `151448Z` | `151542Z` | Limit |
|---|---|---|---|---|---|
| Dedicated GPU memory after `/free` | 5.237 GB | 5.242 GB | 5.242 GB | 5.242 GB | 5.5 GB |
| Dedicated GPU memory with the LLM loaded | 11.688 GB | 11.693 GB | 11.693 GB | 11.693 GB | 12.5 GB |
| Shared memory growth on the LLM load | 0.043 GB | 0.043 GB | 0.043 GB | 0.043 GB | 0.5 GB |
| After the eject, above the after-free reading | 0.000 GB | 0.000 GB | 0.000 GB | 0.000 GB | 0.5 GB |
| LLM load time | 6.576 s | 4.446 s | 4.427 s | 4.434 s | 8 s |
| Second (warm) generation | 16.479 s | 16.543 s | 16.570 s | 16.551 s | 22 s |
| First generation of the run | 22.947 s | 17.619 s | 17.655 s | 17.633 s | None |
| Dedicated GPU memory at the start | 2.901 GB | 5.242 GB | 5.242 GB | 5.242 GB | None |

## What the runs show

- `/free` released 4.95 GB each time and left about 5.24 GB in use. That is 2.34 GB more than the
  2.90 GB the first run started from, and the level did not grow over the next three runs.
- The LLM load added 6.45 GB of dedicated memory each time, with 0.04 GB of shared memory growth.
  So the model fit in dedicated memory beside what ComfyUI left behind.
- The eject returned dedicated memory to the after-free reading at three decimals.
- The first generation after the restart took 22.9 s. After a `/free` it took 17.6 to 17.7 s, about
  1.1 s more than a warm generation.
- The first LLM load after the restart took 6.6 s. The later loads took 4.4 s.

## Limits of this evidence

- One machine, one driver version, one session, and four runs.
- The six limits were set from earlier readings taken by hand, not from these runs.
- The time recorded for `after_free` is the time of the `/free` call itself, under 6 ms here. It
  is not the time until the memory is released. The sample is taken 2 seconds after the call.
- A generation time is found by polling every 250 ms, so it can read up to that much too long.
- Why about 2.3 GB stays in use after `/free` is not explained.
- In the JSON files the plus sign in the PyTorch version is written as a JSON escape sequence.