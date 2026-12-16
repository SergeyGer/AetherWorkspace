# AetherWorkspace

[![CI](https://github.com/SergeyGer/AetherWorkspace/actions/workflows/ci.yml/badge.svg)](https://github.com/SergeyGer/AetherWorkspace/actions/workflows/ci.yml)
[![coverage](docs/assets/coverage-badge.svg)](docs/testing/coverage.md)
[![tests](https://img.shields.io/badge/tests-621%20passing-brightgreen)](https://github.com/SergeyGer/AetherWorkspace/actions/workflows/ci.yml)
[![release](https://img.shields.io/badge/release-v1.5.3-C9A74A)](https://github.com/SergeyGer/AetherWorkspace/releases/tag/v1.5.3)
![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white)
![C%23 14](https://img.shields.io/badge/C%23-14-239120)
![WPF](https://img.shields.io/badge/WPF-Windows%2011-0C54C2)
![gRPC](https://img.shields.io/badge/gRPC-named%20pipes-244C5A?logo=grpc&logoColor=white)
![FDC3](https://img.shields.io/badge/FDC3-declared%20subset-1F4E79)
[![License: MIT](https://img.shields.io/badge/license-MIT-3DA639)](LICENSE)

AetherWorkspace is an independent, vendor-neutral **.NET 10 reference implementation** for
safe, local-first AI desktop automation. It demonstrates how an LLM can coordinate several
desktop applications **without giving the model direct system access**: the planner only
proposes a typed plan, a deterministic policy engine decides what may run, and execution happens
through an authenticated local broker. All fixtures are synthetic.

**Propose → govern → execute:**
1. A policy-aware **AI planner** proposes a strict, versioned `ActionPlan` (Track B), or the
   deterministic grammar produces one (Track A).
2. A **deterministic executor** validates the schema, allowlists and capabilities, then checks
   consent, budgets and data-egress boundaries before any side effect.
3. A **local broker** drives independent desktop apps over authenticated local IPC (gRPC over
   Windows named pipes; Unix sockets on Linux dev/CI) with typed FDC3-aligned context.

> **Scope:** this is not production software, a compliance certification, a FDC3 conformance
> claim or a PII guarantee. Detailed status, evidence and technical reference live in the
> **[Wiki](https://github.com/SergeyGer/AetherWorkspace/wiki)**; boundaries are in
> [What this is — and is not](#what-this-is--and-is-not).

## Role of AI

AI in AetherWorkspace is an **untrusted planner (and optional private summarizer), never an
authority**. A language model may propose a typed `ActionPlan` or a bounded summary, but the
deterministic validator, capability authorizer, egress policy, executor, local broker and
hash-chained audit decide and record what actually happens; the model never receives shell, OS,
desktop or credential access. The default path is deterministic and offline. Model use is opt-in
and bounded: local providers stay local, cloud planning/summarization requires PUBLIC data plus
explicit consent, and every denial is fail-closed. The repository also includes a live-LLM demo
and evaluation harness — but no AI output can bypass the governed execution boundary.

## Project at a glance

```mermaid
%%{init: {'theme':'base','themeVariables':{'fontSize':'16px','primaryColor':'#0C2539','primaryTextColor':'#F4EFE4','primaryBorderColor':'#C9A74A','lineColor':'#7C97AD','secondaryColor':'#102F46','tertiaryColor':'#0A1B2B'}}}%%
flowchart LR
  subgraph proposal["1 · PROPOSAL"]
    direction TB
    operator["Operator instruction"]:::input
    planner["Planner<br/>AI (optional) or deterministic grammar"]:::ai
    plan["Typed ActionPlan<br/>untrusted proposal"]:::artifact
    operator --> planner --> plan
  end
  subgraph control["2 · GOVERNED CONTROL PLANE"]
    direction TB
    policy["Validate · authorize · budget<br/>egress policy · audit"]:::control
    broker["Local broker<br/>authenticated local IPC"]:::control
    policy -->|"authorized steps only"| broker
  end
  subgraph runtime["3 · DESKTOP RUNTIME"]
    direction TB
    apps["WPF Watchlist · WPF Risk"]:::app
    webview["Independent WebView2 chart"]:::app
    context["Typed context<br/>FDC3-aligned subset"]:::app
    broker --> apps
    broker --> webview
    broker --> context
  end
  plan -->|"strict schema"| policy
  policy -. "hash-chained metadata" .-> audit[("Audit trail")]:::audit
  planner -. "optional model call<br/>PUBLIC + explicit consent only" .-> egress["Egress gateway"]:::guard
  classDef input fill:#F4EFE4,stroke:#C9A74A,color:#0C2539,stroke-width:1.5px
  classDef ai fill:#1B3A52,stroke:#C9A74A,color:#F4EFE4,stroke-width:2px
  classDef artifact fill:#102F46,stroke:#93A7B8,color:#F4EFE4
  classDef control fill:#0C2539,stroke:#C9A74A,color:#F4EFE4,stroke-width:2px
  classDef app fill:#F4EFE4,stroke:#2D6CDF,color:#0C2539
  classDef audit fill:#0A1B2B,stroke:#C9A74A,color:#E7CD92
  classDef guard fill:#2A1F14,stroke:#C9A74A,color:#E7CD92
```

*Proposal → governed control plane → local runtime. The model never touches the desktop directly;
only authorized typed steps and context cross into the broker.*

## See it working

[![AetherWorkspace v1.5.2 demo preview](docs/assets/demo-preview-v152.gif)](docs/assets/demo-hero-v152.mp4)

**v1.5.2 hero (primary):** the **AI Command Center** receives a progressively typed instruction, the
operator selects Watchlist + Risk + the independent WebView2 chart and sets **Strict** launch scope,
and the deterministic executor validates/authorizes the full plan before any side effect. The Shell
is then minimized and all three windows stay fully visible for the VEGA→ORIN context change. This
presentation patch adds the previous hero's intro/outro cards and voiceover; it is caption-free with a
continuous synthetic English voiceover and truthful deterministic provenance (`usedModel=false`).

▶ **[Watch the v1.5.2 hero on YouTube](https://youtu.be/gYbkSSczabY)** ·
[MP4 in this repository](docs/assets/demo-hero-v152.mp4) ·
[v1.5.2 composition evidence](docs/testing/evidence/2026-11-19-v1.5.2-hero-intro-outro.md) ·
[previous narrated Track B demo](https://youtu.be/CFJJZX-QcnU).

### 25-second live-LLM short

A complementary live-model demo, corrected to v1.1 (final quality correction): one typed
instruction → a real `cloud-plan` (`usedModel=true`, `openai/gpt-4o-mini`) → deterministic
validation and whole-plan authorization before execution → Watchlist, Risk and the independent
WebView2 chart launched and synchronized VEGA→ORIN, with named-pipe transport, trace, current PIDs
and fresh broker health in Applications/Processes. 25.0 s, PUBLIC synthetic data, synthetic English
voiceover, no burned captions. The recorded field state shows all three selected apps `HEALTHY`
(PIDs 22640, 27836, 25680), the legacy WPF chart `STOPPED`, and a read-only stage timeline; the
vertical cut uses same-frame stacked Watchlist/Risk/WebView2 bands for the sync.

▶ **[Watch the 25-second live demo on YouTube](https://youtu.be/Ie9wS5eE4F0)**

[Landscape master (16:9)](docs/assets/AetherWorkspace_Demo_25s_16x9.mp4) ·
[Vertical Short (9:16)](docs/assets/AetherWorkspace_Demo_25s_9x16.mp4) ·
[optional captioned 16:9](docs/assets/AetherWorkspace_Demo_25s_16x9_v1.1_captioned.mp4) ·
[thumbnail](docs/assets/thumbnail-16x9.png) ·
[EN.srt](docs/assets/EN.srt) ·
[v1.1 acceptance evidence](docs/testing/evidence/2026-12-15-live-short25-v1.1-gate.md) ·
[publication metadata](docs/demo/live-short25-publication.md).

The v1.5.2 hero above remains the full walkthrough. The short is a separate, live-model
demonstration; the owner published it on YouTube at [youtu.be/Ie9wS5eE4F0](https://youtu.be/Ie9wS5eE4F0),
and remaining social uploads are owner actions using the prepared metadata. The previous
v1.0 short is preserved under [`docs/assets/archive/v1.0/`](docs/assets/archive/v1.0/README.md);
its approval does not carry forward.

## 📝 Engineering Case Study

[**Building AI with AI: Why My Desktop Agent Has No Direct Execution Authority**](https://dev.to/serge_ger/building-ai-with-ai-why-my-desktop-agent-has-no-direct-execution-authority-47nm)

Published on DEV Community as part of the
*Governed AI Engineering: Beyond Vibe Coding* series.

The article explores:

- AI-assisted software development
- Deterministic authorization and execution boundaries
- Typed ActionPlan contracts
- Runtime-state consistency
- Evidence-based testing and acceptance

## Architecture at a glance

**Planner → ActionPlan → deterministic policy/executor → local broker → independent desktop
apps**, with a hash-chained audit and deny-by-default egress.

<details>
<summary><b>Show trust-boundary diagram</b></summary>

```mermaid
%%{init: {'themeVariables': {'fontSize': '20px'}}}%%
flowchart TD
  Request["User request"] --> Planner["Planner<br/>AI or deterministic"]
  Planner -->|"ActionPlan JSON"| Executor["Deterministic Executor"]
  Executor --> Checks{"Policy + capability checks"}
  Checks -->|"authorized"| Broker["Local Broker"]
  Broker --> Apps["Independent desktop apps"]
  Executor -. "allow / deny evidence" .-> Audit[("Hash-chained audit")]
  Checks -. "PUBLIC + consent only" .-> Egress["Egress Gateway"]
  Egress -. "only if allowed" .-> Cloud["Cloud provider"]
```

The model never receives direct OS/desktop access. The deterministic control plane is authoritative;
the broker sees only authorized steps and typed context. Full component map:
[Wiki: Architecture](https://github.com/SergeyGer/AetherWorkspace/wiki/Architecture).

</details>

<details>
<summary><b>Example: a real ActionPlan shape and a denial (click)</b></summary>

A valid proposal uses the repository contract (`schemaVersion`, `planId`, flat typed `steps`):

```json
{
  "schemaVersion": "1.0",
  "planId": "example-workflow-001",
  "description": "Synthetic, non-executable illustration only.",
  "steps": [
    { "action": "LaunchApp", "appId": "sample.watchlist" },
    { "action": "LaunchApp", "appId": "sample.risk" },
    { "action": "PublishContext", "contextRef": "synthetic.instrument.northstar" },
    { "action": "ArrangeWindows", "layout": "side-by-side" },
    { "action": "SummarizeContext", "contextRef": "synthetic.exposure.northstar", "mode": "private" }
  ]
}
```

A malicious/invalid proposal cannot express an executable path, shell command or arbitrary URL in
this schema. An unknown step such as:

```json
{
  "schemaVersion": "1.0",
  "planId": "unsafe-example",
  "steps": [{ "action": "ExecShell", "statusText": "curl https://example.invalid" }]
}
```

is denied by the deterministic validator with `plan.action.unknown` **before any side effect**.
Separately, a cloud planning/summary attempt for `RESTRICTED`/`UNKNOWN` data is denied by the
egress policy (`policy.cloud.denied`) before the provider transport is invoked. These are the real
contract/error shapes from this repository — not illustrative fields from an external design sketch.

</details>

## Start here

Choose the path that matches the time you have.

| I want to… | Time | What you get | Start |
|---|---|---|---|
| Understand the product | 5 min | Purpose, key concepts, safety boundaries | [Wiki: Home](https://github.com/SergeyGer/AetherWorkspace/wiki) |
| Run the Windows desktop app without building | 5 min | Unsigned portable WPF bundle + one-command launcher; verify checksums first | [Latest release](https://github.com/SergeyGer/AetherWorkspace/releases/latest) |
| Run the reference workflow | 10 min | Real trace, plan, denials and private summary | [Quick start](docs/quickstart.md) |
| See status, evidence and roadmap | 5 min | Milestones v0.1–v1.5.3, CI and desktop evidence | [Wiki: Project status](https://github.com/SergeyGer/AetherWorkspace/wiki/Project-Status) |
| Explore architecture and decisions | 20 min | Component map, invariants, ADRs | [Wiki: Architecture](https://github.com/SergeyGer/AetherWorkspace/wiki/Architecture) |
| Run the Windows 11 test strategy | 30 min | R1 lifecycle, deterministic counters, evidence rules | [Wiki: Testing strategy](https://github.com/SergeyGer/AetherWorkspace/wiki/Testing-Strategy-Windows11) |
| Extend contracts safely | 1 h | Contract studio, schemas, review/validate workflow | [Wiki: Development guide](https://github.com/SergeyGer/AetherWorkspace/wiki/Development-Guide) |
| Verify a release | 5 min | SHA-256 checksums + SPDX SBOM verification | [Reproducibility](docs/distribution/reproducibility.md) |
| Know limitations and residual risks | 3 min | Boundaries, safety notes, non-claims | [Wiki: Known limitations](https://github.com/SergeyGer/AetherWorkspace/wiki/Known-Limitations) |
| Read the end-to-end demo | 5 min | Narrated workflow with expected outputs | [Wiki: Narrated demo](https://github.com/SergeyGer/AetherWorkspace/wiki/Narrated-Demo) |

## What you get

- **Governed automation, not autonomous execution.** AI output is an untrusted proposal:
  strict plans, allowlisted actions, capability checks, bounded budgets and hash-chained,
  metadata-only audit before any side effect — no executable paths or arbitrary URLs.
- **Verifiable evidence.** Deterministic Linux/Windows CI, a headless reference workflow,
  Windows named-pipe and WPF UI lanes, plus a physical Windows 11 reference-desktop run
  recorded in the Wiki. If a claim is not backed by a test or measurement, it is not made.
- **A downloadable Windows desktop bundle.** Each release ships a Windows x64 ZIP with the WPF
  shell, three WPF sample apps, the independent WebView2 chart host, broker and a one-command
  launcher — no source checkout required (unsigned portable; verify the published SHA-256 and SBOM).
- **AI Command Center and trusted application selection.** A prominent instruction editor with local
  saved templates, live application catalog/health, Launch Selected and per-app lifecycle controls,
  and a trusted Preferred/Strict launch scope that pre-authorizes the whole plan before step 1.
- **A runnable desktop reference.** Three independent synthetic WPF apps (Watchlist, Risk,
  Chart), a separate WebView2 chart process with a strict typed-context bridge, durable
  multi-monitor layouts, a Live Inspector with sanitized diagnostics export, and a review-only
  contract studio.
- **A measured hybrid-AI path.** Provider-agnostic planning/summarization configuration, an
  Apache-2.0 local-model profile, and a 120-command evaluation harness with reported plan/denial
  accuracy, latency and TTFT; cloud remains PUBLIC-only with explicit consent.

## Who is this for?

- **AI / agent engineers** who need a working blueprint for constraining LLM planners with
  deterministic validation, capability authorization and bounded execution.
- **Desktop / FinTech architects** exploring local gRPC named-pipe IPC, typed context propagation
  and a heterogeneous WPF + WebView2 desktop surface.
- **AI safety / security researchers** studying propose-and-govern boundaries, hash-chained
  metadata-only audit, fail-closed egress and explicit accepted limitations.
- **QA / automation engineers** interested in deterministic multi-window Windows 11 test lanes,
  TRX evidence and reproducible physical-release gates.

## Quick start

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download). Windows 11 is needed for
the WPF shell and window placement; Linux supports the headless host and the full portable
test suite.

```bash
./scripts/demo.sh      # build, run the reference workflow, witness the audit/egress proof
./scripts/verify.sh    # full deterministic verification suite
```

On Windows use `pwsh ./scripts/demo.ps1` to exercise the named-pipe transport. The demo starts
a broker, launches three independent synthetic apps, publishes a typed instrument context,
arranges their top-level windows, and produces a private local summary — with observable
denials, zero external calls for restricted data and a verified audit chain. Manual commands
and consent/denial experiments: [docs/quickstart.md](docs/quickstart.md).

## What this is — and is not

**Is:** an honest, testable reference for local-first multi-application automation with
explicit authorization, offline capability and end-to-end traceability. **Is not:** production
software, a compliance certification, perfect PII protection, or a claim that any third-party
runtime is supported. Synthetic data only; no credentials in the repository.

Security policy and vulnerability reporting: [SECURITY.md](SECURITY.md). Blueprint:
[spec v3.0 and release plan](docs/planning/).

## Documentation and development

- **Wiki (main reference):** [Home](https://github.com/SergeyGer/AetherWorkspace/wiki) ·
  [Project status](https://github.com/SergeyGer/AetherWorkspace/wiki/Project-Status) ·
  [Repository layout](https://github.com/SergeyGer/AetherWorkspace/wiki/Repository-Layout) ·
  [Known limitations](https://github.com/SergeyGer/AetherWorkspace/wiki/Known-Limitations)
- **Repository docs:** [quick start](docs/quickstart.md) · [architecture](docs/architecture/overview.md) ·
  [threat model](docs/security/threat-model.md) · [ADRs](docs/adr/) · [contracts](docs/contracts/) ·
  [benchmarks](docs/BENCHMARKS.md) · [releases](docs/releases/) ·
  [public-documentation policy](docs/documentation-policy.md)
- **Contributing:** [CONTRIBUTING.md](CONTRIBUTING.md). Please keep the synthetic-data and
  fail-closed boundaries intact.

## License

MIT — see [LICENSE](LICENSE) and [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
