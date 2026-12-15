# 25-second live-LLM demo — publication metadata and approval

Status: **v1.1 final-quality-correction release approved by the owner on 2026-12-15** for the exact
new SHA-256 values listed below (AC-R07), and **published on YouTube by the owner** at
[https://youtu.be/Ie9wS5eE4F0](https://youtu.be/Ie9wS5eE4F0) (25-second live demo; linked from the
README and v1.5.3 release notes). GitHub Quick Demo and docs are published by the repository PR; the
agent did not perform the YouTube upload or visibility change, and no Reddit, LinkedIn or X post has
been made by the agent. Remaining external posting is an owner action. The v1.5.2 full walkthrough
stays available at [https://youtu.be/gYbkSSczabY](https://youtu.be/gYbkSSczabY).

The previously approved **v1.0** short is preserved unchanged under
[`docs/assets/archive/v1.0/`](../assets/archive/v1.0/README.md); its approval applies only to those
archived hashes and does not carry forward.

## Deliverables (v1.1, approved)

- Landscape master (Reddit / GitHub): `docs/assets/AetherWorkspace_Demo_25s_16x9.mp4`
  (byte-identical to approved `AetherWorkspace_Demo_25s_16x9_v1.1.mp4`)
  — SHA-256 `4701889422aea74568b50be0c90e3cf49d3aee3b54d9bc7950d9484f730f8888`
- Vertical Short (YouTube Shorts): `docs/assets/AetherWorkspace_Demo_25s_9x16.mp4`
  (byte-identical to approved `AetherWorkspace_Demo_25s_9x16_v1.1.mp4`)
  — SHA-256 `aeb03cad63200d886770e13fcf48d0f2149bd84690ec1ad05e6e2e90257de6b3`
- Optional captioned 16:9 Reddit variant (EN SRT burned into the bottom margin):
  `docs/assets/AetherWorkspace_Demo_25s_16x9_v1.1_captioned.mp4`
  — SHA-256 `f4b69c36226f1b86b87f2ed76c9e9344c755473a876f192fc1b27e8daefdeac7`
- Thumbnails: `docs/assets/thumbnail-16x9.png`, `docs/assets/thumbnail-9x16.png`
  — `ff554be7172e33ebc517d68073ee8975fc9a408c89f86509691c514b2092ba0d`,
  `38ef985a3ccd541b3984ea98cc989425b11065b6cacaedf41443159793d2af44`
- Speech/subtitle sidecar: `docs/assets/EN.srt` (not burned into the primary masters)
  — `4d8f61a46e909ed312799e92b72f91fb458a72c4551da189c03999b3731ca2bd`
- Sanitized manifest: `docs/assets/AetherWorkspace_Demo_25s_manifest.json`
  — `cf68a138ccaf278fc5a667ac3bee9ac4d66642e79719e04e978b6f261b5c19f2`
- Acceptance evidence:
  [`2026-12-15-live-short25-v1.1-gate.md`](../testing/evidence/2026-12-15-live-short25-v1.1-gate.md)

Canonical unsuffixed master/manifest names are byte-identical copies of the approved `_v1.1` files.
The v1.1 capture is from approved commit `23ea502c531bd80742539afc4498ce1745aea6d7`, trace
`90a3fe45c970f03b75b56bc945c50d6d`, run `demo-20261215-143943-23ea502c`; current PIDs Watchlist
22640, Risk 27836, WebView2 25680 (legacy WPF chart STOPPED); repeat run trace
`e84d31d9a05c24dd1845e78baf529f54` reused the same PIDs.

## Owner-published YouTube video (25-second live demo)

Published URL: **[https://youtu.be/Ie9wS5eE4F0](https://youtu.be/Ie9wS5eE4F0)** (owner action; the
agent did not upload or change visibility). The metadata and settings below are retained for
handover/verification; the vertical Short is the primary YouTube asset and the landscape master is
for Reddit/GitHub.

**Title**

```text
One AI Instruction. Three Windows Apps. | AetherWorkspace #Shorts
```

**Description**

```text
A live language model proposes an ActionPlan. AetherWorkspace validates and authorizes it before independent WPF and WebView2 apps launch and synchronize VEGA -> ORIN through local IPC. The read-only stage timeline shows validation and whole-plan authorization before execution; fresh broker state shows the three selected apps HEALTHY with current PIDs.

Synthetic data; edited for brevity, not a benchmark. Live provider/model: openai/gpt-4o-mini (usedModel=true). Timing was edited for a 25-second master; voiceover is synthetic English TTS. No production, FDC3-conformance, PII or latency claims.

MIT open source: https://github.com/SergeyGer/AetherWorkspace
Full walkthrough: https://youtu.be/gYbkSSczabY
Evidence: https://github.com/SergeyGer/AetherWorkspace/blob/main/docs/testing/evidence/2026-12-15-live-short25-v1.1-gate.md
```

**Visibility / settings**

- The owner-published video is at [https://youtu.be/Ie9wS5eE4F0](https://youtu.be/Ie9wS5eE4F0). If
  re-uploading, use `AetherWorkspace_Demo_25s_9x16.mp4` (Unlisted for review, then Public).
- Audience: not made for kids; category: Science & Technology; language: English.
- Captions: upload `EN.srt`; do not burn captions into the primary masters. The optional captioned
  variant is only for the landscape Reddit export.
- Hashtags: `#AgenticAI #DotNet #OpenSource #DesktopAutomation`.
- Tags: `AetherWorkspace, .NET 10, CSharp, WPF, WebView2, gRPC, FDC3, LLM, AI Safety, Desktop Interoperability`.
- Do not publish both aspect ratios to YouTube by default; the landscape cut is for Reddit/GitHub.
- Confirm playback on a mobile device and the final visibility after switching to Public. Agent
  review covered 1080p frames and a 360 px-wide preview; actual-phone playback was NOT RUN.

## Reddit metadata (landscape)

**Title**

```text
I gave one instruction to a live LLM: it proposed a plan, policy authorized it, and three Windows apps synchronized (25s, synthetic data)
```

**Body**

```text
Short 25-second demo of AetherWorkspace (MIT, .NET 10/WPF/WebView2, local gRPC over Windows named pipes).

A live model proposes a 5-step ActionPlan; the deterministic policy/executor validates and authorizes it before any app launches. Three independent Windows apps (WPF Watchlist, WPF Risk, WebView2 Chart) then launch and synchronize VEGA -> ORIN through local IPC. This corrected take shows fresh broker state: all three selected apps HEALTHY with current PIDs, the legacy WPF chart STOPPED, and the read-only stage timeline proving validation/authorization before execution. The old stale STOPPED display is gone.

Live provenance: cloud-plan, usedModel=true, openai/gpt-4o-mini, one egress call, PUBLIC synthetic data with explicit consent. Timing was edited for 25s; voiceover is synthetic; not a benchmark and not production software. No FDC3-conformance or latency claims.

AI proposes. Policy decides. Code executes.

GitHub: https://github.com/SergeyGer/AetherWorkspace
Full walkthrough: https://youtu.be/gYbkSSczabY
```

**Posting notes**

- Verify the target community's current rules, flair and self-promotion policy first; use native
  video upload where permitted, or a permitted link in weekly showcase/comment threads.
- Do not mass-post identical content or post the same copy across multiple communities.
- Use the landscape master and `thumbnail-16x9.png`; the optional
  `AetherWorkspace_Demo_25s_16x9_v1.1_captioned.mp4` is the muted-friendly variant. Keep the
  synthetic-data/edited-for-brevity disclosure in the post.
- Both versions were approved 2026-12-15 for the exact hashes above; the owner has published the
  YouTube link. Reddit posting remains an owner action following community rules.

## GitHub / docs handover

- Keep the v1.5.2 hero and YouTube walkthrough unchanged.
- v1.1 is the current **Quick Demo** in README and Wiki (`Narrated-Demo`, `Home`, `Roadmap`,
  `Demo-and-Video-Production`). Canonical `docs/assets/` names hold v1.1; v1.0 is archived.
- Update `docs/assets/README.md` with the v1.1 hashes and archive note; link the v1.1 evidence.
- Track/FIX/VID/QA work is under issue **#165** (children #162–#164); earlier #156 is historical.

## LinkedIn / X

Reuse the approved landscape cut later as a distinct technical follow-up (trust boundary: model
proposal vs. deterministic authorization), not as a duplicate of the launch post. Add the same
synthetic-data/edited-for-brevity disclosure and link the evidence.

## Claim and privacy checklist (for the owner's review)

- [x] Real live response (`cloud-plan`, `usedModel=true`, `openai/gpt-4o-mini`); no fallback/replay.
- [x] Strict scope: Watchlist + Risk + `sample.chart.webview2`; no legacy WPF chart substitution.
- [x] Fresh broker state in Applications/Processes/Timeline: three selected apps HEALTHY with current
  PIDs; legacy chart STOPPED; historical execution PIDs labelled separately; no STOPPED/live-PID
  contradiction after convergence.
- [x] Actual Run click observed (`run-click` event; controls disabled / `PLANNING` visible) and full
  instruction typed live; no fake typed overlay.
- [x] Recorded Timeline and plan close-ups show validation + whole-plan authorization before
  execution; denied/fallback states never claim a model run (labelled in UI/evidence).
- [x] PUBLIC synthetic data with explicit consent; one egress attempt; no credentials or endpoint
  URLs shown.
- [x] No unrelated windows, browser tabs, IDE, chat, notifications, private paths or infrastructure
  names in the media/evidence.
- [x] Ticker state verified after VEGA→ORIN: Risk selected instrument `ORIN`, WebView2 bridge ack
  `ORIN` + 12 JS points.
- [x] Time editing, synthetic TTS, clean backdrop and real-UI reframing disclosed; no fake status/plan;
  no editorial lower-third covers status.
- [x] Labels only `ONE INSTRUCTION` / `LIVE LLM PLAN` / `POLICY AUTHORIZED` / `SYNCHRONIZED
  WORKSPACE` in reserved negative space; vertical sync uses same-frame stacked Watchlist/Risk/
  WebView2 bands.
- [x] Closing repository URL visible on the end card for 4.0 s; larger project/URL, especially 9:16;
  MIT and slogan retained.
- [x] No production, compliance, PII, FDC3-conformance, zero-latency or benchmark claims.
- [x] Both versions reviewed at 1080p; 360 px-wide preview reviewed (dense Timeline/Processes require
  full resolution); actual-phone playback NOT RUN.
- [x] Owner approved each exact new SHA-256 on 2026-12-15, including optional captioned export.
- [x] Owner published the 25-second demo on YouTube: [https://youtu.be/Ie9wS5eE4F0](https://youtu.be/Ie9wS5eE4F0)
  (owner action; agent did not upload). Reddit/LinkedIn/X posting remains an owner action following
  community rules.
- [x] T04 empty-selection preservation and broker-restart reconnect are automated (PR #172; T04/T04b)
  and pass CI + physical reference-desktop runs; these post-capture hardening changes do not alter the
  approved media bytes or the `23ea502…` capture provenance.
- [ ] Actual-phone playback and platform overlay review remain NOT RUN (see evidence residual notes).

## Approval record

### v1.1 (current, 2026-12-15)

- Owner (`SergeyGer`) explicitly approved all exact new SHA-256 values listed under **Deliverables
  (v1.1, approved)** in-session on 2026-12-15: landscape, vertical, both thumbnails, EN.srt and the
  optional captioned 16:9 export, for GitHub Quick Demo and publication metadata.
- Scope: `ownerApproval=approved-both`; `approval.scope.captionedLandscapeOptional=true`;
  `approval.recordedDateUtc=2026-12-15`.
- Manifest: `docs/assets/AetherWorkspace_Demo_25s_manifest.json` (`approved-both`).
- Earlier v1.0 approval was not copied forward (`previousReleaseApprovalDoesNotCarryForward=true`).

### v1.0 (historical, archived)

- Landscape `archive/v1.0/AetherWorkspace_Demo_25s_16x9.mp4` (`be2a7fc6…`) and vertical
  `archive/v1.0/AetherWorkspace_Demo_25s_9x16.mp4` (`532a5766…`): approved 2026-12-15 for the then-
  current release; superseded by v1.1 and preserved under
  [`docs/assets/archive/v1.0/`](../assets/archive/v1.0/README.md).
- External uploads: the owner published the 25-second demo on YouTube at
  [https://youtu.be/Ie9wS5eE4F0](https://youtu.be/Ie9wS5eE4F0); the agent did not perform uploads or
  visibility changes for either release. Reddit/LinkedIn/X remain owner actions.
