# Durable Task Scheduler Demos

A collection of demos for the **Azure Durable Task Scheduler (DTS)** built on the portable Durable Task SDK.
Every demo **runs locally against the DTS emulator** (Docker) with no Azure resources required; Azure hosting is
a phase-2 concern. See [`.github/copilot-instructions.md`](.github/copilot-instructions.md) for conventions.

## Demos

| Demo | Pattern | Status |
| --- | --- | --- |
| [`prior-auth-approval`](demos/prior-auth-approval) | Human-in-the-loop (external events) — healthcare prior authorization | Runs locally (emulator) |

## Prerequisites

- .NET SDK 8+ · Node.js 18+ · Docker (for the DTS emulator)

## Quick start

Each demo is self-contained under `demos/<name>/` with its own README. Start with
[`demos/prior-auth-approval/README.md`](demos/prior-auth-approval/README.md).

## License

Licensed under the [MIT License](LICENSE).
