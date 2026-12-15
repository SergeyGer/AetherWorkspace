# 25-second live-LLM demo — publication metadata and approval

Status: **both versions individually approved by the owner on 2026-12-15** (AC-08). GitHub Quick
Demo and docs are published by the repository PR; no Reddit, YouTube, LinkedIn or X post has been
made by the agent. External posting is an owner action; the existing v1.5.2 full walkthrough stays
available at [https://youtu.be/gYbkSSczabY](https://youtu.be/gYbkSSczabY).

## Deliverables under review

- Landscape master (Reddit / GitHub): `docs/assets/AetherWorkspace_Demo_25s_16x9.mp4`
- Vertical Short (YouTube Shorts): `docs/assets/AetherWorkspace_Demo_25s_9x16.mp4`
- Thumbnails: `docs/assets/thumbnail-16x9.png`, `docs/assets/thumbnail-9x16.png`
- Speech/subtitle sidecar: `docs/assets/EN.srt`
- Sanitized manifest: `docs/assets/AetherWorkspace_Demo_25s_manifest.json`
- Acceptance evidence: [`2026-12-15-live-short25-gate.md`](../testing/evidence/2026-12-15-live-short25-gate.md)

## YouTube Shorts metadata (live take)

**Title**

```text
One AI Instruction. Three Windows Apps. | AetherWorkspace #Shorts
```

**Description**

```text
A live language model proposes an ActionPlan. AetherWorkspace validates and authorizes it before independent WPF and WebView2 apps share context via local IPC. AI proposes. Policy decides. Code executes.

Synthetic data; edited for brevity, not a benchmark. Live provider/model: openai/gpt-4o-mini (usedModel=true). Timing was edited for a 25-second master; voiceover is synthetic English TTS. No production, FDC3-conformance, PII or latency claims.

MIT open source: https://github.com/SergeyGer/AetherWorkspace
Full walkthrough: https://youtu.be/gYbkSSczabY
Evidence: https://github.com/SergeyGer/AetherWorkspace/blob/main/docs/testing/evidence/2026-12-15-live-short25-gate.md
```

**Visibility / settings**

- Upload `AetherWorkspace_Demo_25s_9x16.mp4` as **Unlisted** for owner review (not confidential);
  after approval, switch the same upload to **Public**.
- Audience: not made for kids; category: Science & Technology; language: English.
- Captions: upload `EN.srt`; do not burn captions into the master.
- Hashtags: `#AgenticAI #DotNet #OpenSource #DesktopAutomation`.
- Tags: `AetherWorkspace, .NET 10, CSharp, WPF, WebView2, gRPC, FDC3, LLM, AI Safety, Desktop Interoperability`.
- Do not publish both aspect ratios to YouTube by default; the landscape cut is for Reddit/GitHub.
- Confirm playback on a mobile device and the final visibility after switching to Public.

## Reddit metadata (landscape)

**Title**

```text
I gave one instruction to a live LLM: it proposed a plan, policy authorized it, and three Windows apps synchronized (25s, synthetic data)
```

**Body**

```text
Short 25-second demo of AetherWorkspace (MIT, .NET 10/WPF/WebView2, local gRPC over Windows named pipes).

A live model proposes a 5-step ActionPlan; the deterministic policy/executor validates and authorizes it before any app launches. Three independent Windows apps (WPF Watchlist, WPF Risk, WebView2 Chart) then synchronize VEGA -> ORIN through local IPC, with an execution trace and PIDs visible in the Shell.

Live provenance: cloud-plan, usedModel=true, openai/gpt-4o-mini, one egress call, PUBLIC synthetic data with explicit consent. Timing was edited for 25s; voiceover is synthetic; not a benchmark and not production software. No FDC3-conformance or latency claims.

AI proposes. Policy decides. Code executes.

GitHub: https://github.com/SergeyGer/AetherWorkspace
Full walkthrough: https://youtu.be/gYbkSSczabY
```

**Posting notes**

- Verify the target community's current rules, flair and self-promotion policy first; use native
  video upload where permitted, or a permitted link in weekly showcase/comment threads.
- Do not mass-post identical content or post the same copy across multiple communities.
- Use the landscape master and `thumbnail-16x9.png`; keep the synthetic-data/edited-for-brevity
  disclosure in the post.
- Do not post until the owner has approved both versions for publication.

## GitHub / docs handover

- Keep the v1.5.2 hero and YouTube walkthrough unchanged.
- Add the approved short as a separate **Quick Demo** link in README and Wiki (`Narrated-Demo`,
  `Roadmap`, `Home` as appropriate).
- Update `docs/assets/README.md` with the hashes above and link the acceptance evidence.
- Close issue **#156** only after AC-08 approval is recorded and the public links are updated.

## LinkedIn / X

Reuse the approved landscape cut later as a distinct technical follow-up (trust boundary: model
proposal vs. deterministic authorization), not as a duplicate of the launch post. Add the same
synthetic-data/edited-for-brevity disclosure and link the evidence.

## Claim and privacy checklist (for the owner's review)

- [x] Real live response (`cloud-plan`, `usedModel=true`, `openai/gpt-4o-mini`); no fallback/replay.
- [x] Strict scope: Watchlist + Risk + `sample.chart.webview2`; no legacy WPF chart substitution.
- [x] PUBLIC synthetic data with explicit consent; one egress attempt; no credentials or endpoint URLs shown.
- [x] No unrelated windows, browser tabs, IDE, chat, notifications, private paths or infrastructure names.
- [x] Ticker state verified after VEGA→ORIN: Risk selected instrument `ORIN`, WebView2 bridge ack `ORIN` + 12 JS points.
- [x] Time editing, synthetic TTS, clean backdrop and editorial lower-third titles disclosed; no fake status/plan.
- [x] Closing repository URL visible on the end card for 4 s; project, slogan and MIT marker visible.
- [x] No production, compliance, PII, FDC3-conformance, zero-latency or benchmark claims.
- [x] Both versions reviewed at 1080p; 9:16 uses sequential crops (not a shrunken desktop).
- [x] Owner approves landscape and vertical **separately** (AC-08): both approved 2026-12-15.
- [ ] YouTube upload switched from Unlisted to Public only after approval; Reddit post follows community rules (owner action; not performed by the agent).

## Approval record

- Landscape: **approved — 2026-12-15**
- Vertical Short: **approved — 2026-12-15**
- Approved by: project owner (`SergeyGer`), explicit in-session approval for GitHub Quick Demo and
  publication metadata. Manifest: `ownerApproval=approved-both`.
- External uploads: **not performed** (owner action).
