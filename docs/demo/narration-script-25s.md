# 25-second live-LLM demo — narration script

Target:
`AetherWorkspace_Demo_25s_16x9.mp4` (landscape master) and
`AetherWorkspace_Demo_25s_9x16.mp4` (independently reframed vertical Short), 25.0 s ± 0.5 s.
No text captions are burned in; the voiceover is the explanation. Short on-screen labels and the end
card carry the visual message for muted viewing.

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
the 25-second master. Audio is mixed to −16 LUFS / AAC 48 kHz stereo.

## Visual timeline

| Time | Footage | Label |
|---|---|---|
| 0–2 s | live AI Command Center (Strict preset, live planner selected); editorial lower-third “One instruction. Three apps.” | ONE INSTRUCTION |
| 2–6 s | progressive instruction typing → Run Instruction; editorial lower-third “Watch what happens.” | ONE INSTRUCTION |
| 6–9 s | validated plan preview with live provider/model and `usedModel=True` | LIVE LLM PLAN |
| 9–13 s | Watchlist + Risk + WebView2 windows side-by-side | POLICY VALIDATED |
| 13–18 s | VEGA → ORIN; Risk and WebView2 chart update | SYNCHRONIZED WORKSPACE |
| 18–21 s | Processes close-up: named-pipe transport, trace, planner/model, result and process IDs | EXECUTION TRACE |
| 21–25 s | clean end card: AI proposes. Policy decides. Code executes. MIT, repository URL | — |

The vertical cut uses sequential full-height crops (no shrunken desktop): command center/typing,
plan panel, Watchlist, Risk, WebView2 chart, and Processes. Its 0–6 s lower bar is textless so
editorial text stays in the top safe area; the landscape cut carries the two title lines. Both cuts
show the project name, slogan, MIT licence marker and repository URL; the closing URL is visible
for the final four seconds.

## Accepted capture and edit notes

- Approved SHA `ad64946451a43b8555716c4de23fb31c57e9f5f8`; trace `dd647429e20a6b7c1976b46ed6cd8f87`;
  provider/model `openai/gpt-4o-mini`; five-step plan; egress attempts=1. The repeat live run kept
  PIDs `3920, 15416, 28636` unchanged.
- Timing is edited for 25 s: idle periods are removed and the typing beat begins 0.45 s into the real
  typing so the Run click is included; typing is not otherwise accelerated. Not a benchmark.
- The 0–6 s lower-third titles cover the stale preset status line; the planner selector already shows
  `LLM-assisted (PUBLIC, consent)`. Plan preview and Processes frames show true live provenance.
- Raw capture stays local; see [`docs/testing/evidence/2026-12-15-live-short25-gate.md`](../testing/evidence/2026-12-15-live-short25-gate.md).

## Claim guardrails

- Live capture only: `planner=cloud-plan`, `usedModel=true`, actual provider/model and trace; no
  deterministic fallback or replayed plan.
- PUBLIC synthetic data with explicit consent; RESTRICTED/UNKNOWN never leave the machine.
- No production, compliance, PII, FDC3-conformance or latency claims.
- Owner approved the landscape and vertical versions **separately** on 2026-12-15 (AC-08); see
  [`live-short25-publication.md`](live-short25-publication.md).
