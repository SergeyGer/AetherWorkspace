# 25-second live-LLM demo — acceptance evidence (2026-12-15)

> **Historical v1.0 evidence.** The v1.0 masters/thumbnails/SRT/manifest were moved unchanged to
> [`docs/assets/archive/v1.0/`](../../assets/archive/v1.0/README.md) when the owner approved the v1.1
> final-quality-correction release on 2026-12-15. Canonical `docs/assets/` names now hold the v1.1
> assets; the hashes and approval below apply only to the archived v1.0 bytes and were not copied
> forward. Current evidence: [`2026-12-15-live-short25-v1.1-gate.md`](2026-12-15-live-short25-v1.1-gate.md).

Physical Windows 11 capture and dual-aspect edit for issue **#156**:
`AetherWorkspace_Demo_25s_16x9.mp4` (landscape master) and
`AetherWorkspace_Demo_25s_9x16.mp4` (independently reframed vertical Short).

## Live capture provenance

| Field | Value |
|---|---|
| Approved commit | `ad64946451a43b8555716c4de23fb31c57e9f5f8` |
| Run ID | `demo-20261215-110601-ad649464` |
| Capture UTC | `2026-12-15T10:07:15Z` |
| Scenario | `LiveShort25` — real WPF Shell, real broker, real sample processes, real OBS capture |
| Instruction | `Open Vega analytics with Watchlist, Risk Monitor and WebView2 Chart. Arrange and synchronize all three applications.` |
| Planning | `planner=cloud-plan`, `usedModel=true`, provider/model `openai/gpt-4o-mini` |
| Classification / consent | `PUBLIC` synthetic data, explicit cloud consent (`externalConsent=true`) |
| Egress | attempts=1, succeeded=1, denied=0 |
| Plan | `plan-1`, five steps in order: LaunchApp `sample.watchlist` → LaunchApp `sample.risk` → LaunchApp `sample.chart.webview2` → PublishContext `synthetic.instrument.vega` → ArrangeWindows `side-by-side` |
| Validation / result | `validation=PASS`, `Result: success`; all five executed steps `Succeeded` |
| Trace | `dd647429e20a6b7c1976b46ed6cd8f87` |
| Distinct host PIDs | `3920` (Watchlist), `28636` (Risk), `15416` (WebView2 chart) |
| Ticker transition | `VEGA -> ORIN`; Risk selected instrument asserted `ORIN`; `WebView2 ack ORIN | JS points 12` |
| Repeat run | live `cloud-plan` re-run, trace `8e8a7d5d40c3ea0c8e64502bf1c1fdbd`; PIDs before/after identical (`3920, 15416, 28636`), samePids=true — no duplicate processes |
| Raw capture | `raw-LiveShort25-20261215-110619.mp4`, 52.833 s, SHA-256 `66a73d889c8946269f6a74116f569751c3a2592ce2f32781418bd13f1c7c9afc` (kept local, not committed) |
| OBS/libobs | 1920×1080 output, 30 fps, H.264 + AAC |

Raw events, capture manifest and the live plan preview are in the local run directory; the public
sanitized record is [`docs/assets/archive/v1.0/AetherWorkspace_Demo_25s_manifest.json`](../../assets/archive/v1.0/AetherWorkspace_Demo_25s_manifest.json) (v1.0; current manifest: [`docs/assets/AetherWorkspace_Demo_25s_manifest.json`](../../assets/AetherWorkspace_Demo_25s_manifest.json)).
Credentials, endpoint URLs and raw media are not public.

### Capture notes and rejected take

- The first physical take was rejected: the interactive desktop was locked, so OBS recorded the
  lock screen/black and UI automation was slow. OBS's display source was also still bound to a
  previously attached monitor. The operator unlocked the reference desktop; the capture tooling
  was pointed at the current monitor and the take was repeated.
- The accepted take used a clean stage: unrelated desktop windows were minimised before the test
  and a solid dark backdrop was placed behind the real Shell and sample windows. No UI was mocked
  or altered. A short editorial lower-third title covers the status panel during the first 6 s of
  the edit (the status line still shows the preset's deterministic-planner note before Run; the
  planner selector already reads `LLM-assisted (PUBLIC, consent)`). Plan preview, processes/trace
  and all app frames are unobstructed.
- The 25 s edit trims idle time and starts the typing beat 0.45 s into the real typing so the Run
  Instruction click is included. Typing is otherwise real time; no accelerated speech or fabricated
  plan/status is used. The capture is not a latency or performance benchmark.
- Voiceover is synthetic English TTS (`en-US-AndrewNeural`, rate +3%, pitch −2 Hz; closing slogan
  +15% and a 1.05× tempo trim to fit). Source segments live under
  `docs/demo/media/short25/voiceover/`; the mixed narration is
  `docs/demo/media/short25/narration-25s.mp3`.
- Raw capture and OBS credentials remain local; only the sanitized manifest, events and final media
  are delivered.

## Final media

| File | Description | SHA-256 |
|---|---|---|
| `docs/assets/archive/v1.0/AetherWorkspace_Demo_25s_16x9.mp4` | 1920×1080, 30 fps, H.264 yuv420p, AAC 48 kHz stereo, 25.000 s, 1.55 MB | `be2a7fc6b2b63d4904330f67d7c754681bc1c058057ea5d4790d04c54741dfdf` |
| `docs/assets/archive/v1.0/AetherWorkspace_Demo_25s_9x16.mp4` | 1080×1920, 30 fps, H.264 yuv420p, AAC 48 kHz stereo, 25.000 s, 1.74 MB | `532a57663f31553f50aa6616cb561017dc7846da81965006452a7405492ff96e` |
| `docs/assets/archive/v1.0/thumbnail-16x9.png` | 1280×720 landscape thumbnail | `3dc3c9c5ee905ee951bf16bd1fa1ca267dff3e8a6b30f4b0964d174cb944354f` |
| `docs/assets/archive/v1.0/thumbnail-9x16.png` | 1080×1920 vertical thumbnail | `c45474cf9db1c987e420f484f4f78759b84e06b3e3fa1411ad584a812dd89fd5` |
| `docs/assets/archive/v1.0/EN.srt` | English subtitle/speech sidecar (not burned in) | `4d8f61a46e909ed312799e92b72f91fb458a72c4551da189c03999b3731ca2bd` |
| `docs/assets/archive/v1.0/AetherWorkspace_Demo_25s_manifest.json` | Sanitized capture/edit/probe/approval manifest (`ownerApproval=approved-both`) | `99b2043743f88ba551863f331618034448fcba3613811195896b06a27014276c` |
| `docs/demo/media/short25/narration-25s.mp3` | Mixed synthetic English narration master | `b39b54f2d7a80ffe7b7c8486338b386c5d63b9e816b554916a2c0f95c84a8724` |

Validation: integrated loudness **−16.0 LUFS**, true peak **−1.9 dBFS** (target ≈ −16 LUFS, ≤ −1 dBTP);
both masters report **0 black intervals** (`blackdetect d=0.4 pix_th=0.10`); both are **25.000 s** and
carry yuv420p H.264 + AAC 48 kHz stereo; each is well below the 25 MB target. No captions are burned
in; speech is carried by the voiceover and `EN.srt`, with editorial labels and an end card.

## Acceptance matrix

| ID | Check | Result | Proof |
|---|---|---|---|
| AC-01 | Fresh real LLM response, `usedModel=true`, provider/model correct | **PASS** | Live capture/plan preview: `planner=cloud-plan usedModel=True providerModel=openai/gpt-4o-mini`, trace `dd6474…`; `egress attempts=1`; repeat live run trace `8e8a7d…` |
| AC-02 | Validated/authorized before side effects; correct scope/budget | **PASS** | Plan preview `validation=PASS`; five-step order and execution states `Succeeded`; `Strict` selector; allowed apps `[sample.chart.webview2, sample.risk, sample.watchlist]`; egress only for planning |
| AC-03 | Three independent apps, real WebView2 host, no duplicates on repeat | **PASS** | Three distinct PIDs (`Watchlist 3920`, `Risk 28636`, `WebView2 15416`); `LiveShort25` asserts three windows and re-runs the live workflow with identical PID sets (`samePids=true`); no WPF `sample.chart` launch |
| AC-04 | VEGA → ORIN updates Risk and chart consistently | **PASS** | Capture events: `ticker-vega` then `ticker-orin` with `risk=ORIN`, `WebView2 ack ORIN`; frames show Watchlist VEGA→ORIN, Risk figures change (`selected notional 11,500,000 → 7,000,000`, market value `240,000 → -85,000`), chart title/series change, bridge chip `JS rendered ORIN`, JS points 12 |
| AC-05 | Real typed instruction, no fake response/overlay status | **PASS** | Raw capture timestamped events: `typing-started` → `instruction-typed` (2.8 s real typing) → `workflow-started`; plan preview and Processes tab are real Shell content; editorial lower-thirds are titles only, not status chips (see capture notes) |
| AC-06 | Both media meet codec/resolution/duration/audio/readability targets | **PASS** | ffprobe: 25.000 s, 1920×1080 / 1080×1920, H.264 yuv420p 30 fps, AAC 48 kHz stereo; −16.0 LUFS / −1.9 dBTP; 0 black intervals; desktop and 9:16 frames reviewed at 1080p |
| AC-07 | No credentials, personal data, misleading claims; closing URL ≥3 s | **PASS** | Clean backdrop; unrelated windows (browser/IDE/chat) excluded; synthetic data only; no credentials/private infra in media or manifest; no production/FDC3/PII/latency claims; repository URL visible on the end card for 4 s; TTS and time editing disclosed |
| AC-08 | Owner approves both versions individually before public publishing | **PASS** | Owner explicitly approved both versions individually in-session on 2026-12-15 for GitHub Quick Demo and publication metadata; recorded below and in the manifest (`ownerApproval=approved-both`) |

## Approval record

- Landscape (`archive/v1.0/AetherWorkspace_Demo_25s_16x9.mp4`): **approved — 2026-12-15**
- Vertical Short (`archive/v1.0/AetherWorkspace_Demo_25s_9x16.mp4`): **approved — 2026-12-15**
- Approved by: project owner (`SergeyGer`), explicit in-session approval for the GitHub Quick Demo
  and the prepared publication metadata; manifest `ownerApproval=approved-both`.
- External uploads (Reddit/YouTube): **not performed** by the agent; they remain owner actions using
  [`docs/demo/live-short25-publication.md`](../../demo/live-short25-publication.md). The existing
  v1.5.2 walkthrough remains unchanged.

## Reproduce

1. Follow [`docs/demo/live-short25-runbook.md`](../../demo/live-short25-runbook.md) on the reference
   desktop with the approved SHA and a configured live provider. A deterministic fallback or WPF
   chart substitution makes the capture test fail.
2. Build both masters on the engineering host:

```bash
python3 tools/demo/build_short_video.py \
  --capture <capture-LiveShort25-*.json> \
  --events  <demo-events-LiveShort25-*.json> \
  --raw     <raw-LiveShort25-*.mp4> \
  --output-dir docs/assets \
  --approval approved-both --approval-date 2026-12-15
```

The builder refuses non-live captures, missing WebView2 scope, or missing repeat-run reuse evidence.
The v1.0 build inputs and timeline are preserved in git history at the v1.0 merge
(`7c39097`/`25a9a698`); the current builder/timeline implement v1.1 (see the v1.1 evidence).
