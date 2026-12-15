# 25-second live-LLM demo — narration script (v1.1)

Target:
`AetherWorkspace_Demo_25s_16x9.mp4` (landscape master, byte-identical to approved
`AetherWorkspace_Demo_25s_16x9_v1.1.mp4`) and `AetherWorkspace_Demo_25s_9x16.mp4`
(independently reframed vertical Short), 25.0 s ± 0.5 s. A separately approved optional captioned
16:9 Reddit variant burns `EN.srt` into the bottom margin; the two primary masters are caption-free.
The voiceover is the explanation; concise labels and the end card carry the message when muted.

## Voiceover (synthetic English TTS)

1. **00.20–03.32** — “One instruction. Three independent Windows apps.”
2. **03.45–05.32** — “Watch what happens.”
3. **06.10–08.52** — “A live LLM proposes a plan.”
4. **09.05–12.27** — “Policy validates and authorizes before execution.”
5. **13.05–17.30** — “Select an instrument. Risk and chart update through local IPC.”
6. **17.90–20.16** — “The execution trace is visible.”
7. **20.20–24.99** — “AI proposes. Policy decides. Code executes. AetherWorkspace.”

Voice: Microsoft Edge neural TTS, `en-US-AndrewNeural`, rate +3%, pitch −2 Hz (synthetic; no human
voice claimed). The closing slogan is rendered at +15% with a 1.05× tempo trim so it completes within
the 25-second master. Audio is mixed to −16 LUFS / AAC 48 kHz stereo, true peak −1.9 dBTP. The seven
cues are unchanged from v1.0 and match `EN-v1.1.srt`; no speech was accelerated beyond the disclosed
closing trim.

## Visual timeline (v1.1)

| Time | Footage | Reserved label |
|---|---|---|
| 0–2 s | real AI Command Center with empty instruction field, PUBLIC/consent/LLM controls and configuration hint | ONE INSTRUCTION |
| 2–6 s | real progressive typing (source starts 1.0 s into the typing beat) → complete instruction field and Run Instruction click; controls disable and `PLANNING` appears | ONE INSTRUCTION |
| 6–8.4 s | dedicated close-up of the real plan preview: `plan`, `planner=cloud-plan`, `usedModel=true`, `providerModel=openai/gpt-4o-mini`, validation, authorization, execution, five steps | LIVE LLM PLAN |
| 8.4–10.2 s | dedicated close-up of the read-only **recorded** stage Timeline: all 10 actual rows, `VALIDATING`/`AUTHORIZING` success before `EXECUTING`, `COMPLETED SUCCEEDED` | POLICY AUTHORIZED |
| 10.2–13 s | tiled Watchlist + Risk + WebView2 workspace after launch/arrangement | SYNCHRONIZED WORKSPACE |
| 13–18 s | VEGA → ORIN; Watchlist selection, Risk metrics and WebView2 chart/ack update | SYNCHRONIZED WORKSPACE |
| 18–21 s | Processes close-up: named-pipe transport, requested mode, trace/plan/result, planner/model, current app statuses/PIDs, legacy chart STOPPED, historical execution PIDs | — |
| 21–25 s | v1.1 end card: larger AETHERWORKSPACE and URL, slogan, MIT marker | — |

The recorded Timeline is explicitly labelled read-only and timestamps are actual stage boundaries;
the in-process validation/authorization stages finish too quickly for a live pre-launch shot. Plan
preview and Timeline are shown before the tiled workspace, and neither replaces or mocks live UI.
No editorial lower-third covers status; the corrected Shell itself shows fresh requested/actual
provenance.

## Vertical reframing (9:16)

- 0–2 s: real AI Command Center card + Planner/Selection/Run controls, framed on dark canvas with
  the label in reserved top space.
- 2–6 s: the real instruction field is split into two overlapping, same-frame crops (left/right) so
  the complete instruction is large and unwrapped across stacked bands; Run controls are a separate
  real-UI crop showing the click effect (disabled controls, `PLANNING`).
- 6–8.4 s: plan-preview close-up with full model name and validation/authorization/execution.
- 8.4–10.2 s: Timeline close-up with all 10 rows and the recorded-sequence header.
- 10.2–13 s and 13–18 s: **synchronized stacked crops from the same source frame at each moment** —
  top Watchlist (selection/rows), middle Risk Monitor (instrument, selected notional/market value),
  bottom WebView2 Chart (title, changed plotted series, `JS rendered VEGA/ORIN` acknowledgement) —
  with reserved `WATCHLIST` / `RISK MONITOR` / `WEBVIEW2 CHART` band captions. No fixed full-height
  crop and no shrunken desktop.
- 18–21 s: Processes close-up (full log, current PIDs/statuses and trace).
- 21–25 s: end card with larger wordmark and split URL.

The 9:16 edit uses dark reserved top/bottom space for labels/end card safe areas. Labels are only the
four approved strings plus the three band captions above; they are never drawn over window titles,
ticker, chart, trace, timeline, buttons or status.

## Accepted capture and edit notes (v1.1)

- Approved SHA `23ea502c531bd80742539afc4498ce1745aea6d7`; run
  `demo-20261215-143943-23ea502c`; trace `90a3fe45c970f03b75b56bc945c50d6d`; stage run
  `run-da7c62d8833d`; provider/model `openai/gpt-4o-mini`; five-step plan; egress attempts=1.
- Fresh runtime state after convergence: Watchlist 22640, Risk 27836, WebView2 25680 HEALTHY and
  registered; legacy WPF chart STOPPED with no PID; `healthy 3/4` in the observation strip.
- Six independent browser/desktop surfaces are not shown; raw capture stays local. Only the Shell
  and the three selected synthetic apps are on the recorded backdrop.
- Timing is edited for 25 s: idle waits are trimmed; the typing beat starts 1.0 s into the real
  typing so the complete instruction, Run click effect (`PLANNING`) and plan/timeline reads fit.
  Typing itself is not accelerated; voiceover is synthetic TTS.
- Repeat live run trace `e84d31d9a05c24dd1845e78baf529f54` reused PIDs `22640, 25680, 27836`
  (`samePids=true`), outside the 25 s edit.
- End card is 4.0 s; owner approval covers exact v1.1 SHAs on 2026-12-15. Raw capture and OBS
  credentials remain local; see
  [`docs/testing/evidence/2026-12-15-live-short25-v1.1-gate.md`](../testing/evidence/2026-12-15-live-short25-v1.1-gate.md).

## Previous v1.0 capture (superseded)

The v1.0 capture (`ad649464…`, trace `dd647429…`, PIDs 3920/15416/28636, `samePids=true`) and its
masters are preserved under [`docs/assets/archive/v1.0/`](../assets/archive/v1.0/README.md) with
[`2026-12-15-live-short25-gate.md`](../testing/evidence/2026-12-15-live-short25-gate.md). v1.0
showed `STOPPED` with no live PID for running apps, stale status wording and sequential full-height
vertical crops; its approval was not copied forward.

## Claim guardrails

- Live capture only: `planner=cloud-plan`, `usedModel=true`, actual provider/model and trace; no
  deterministic fallback or replayed plan.
- PUBLIC synthetic data with explicit consent; RESTRICTED/UNKNOWN never leave the machine.
- No production, compliance, PII, FDC3-conformance or latency claims.
- Owner approved the landscape, vertical, both thumbnails, EN.srt and optional captioned export by
  exact SHA-256 on 2026-12-15 (AC-R07); see
  [`live-short25-publication.md`](live-short25-publication.md). Actual-phone playback was NOT RUN;
  360 px-wide preview and 1080p frames were reviewed.
