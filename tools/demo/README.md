# Local Windows 11 demo production pipeline (v1.1–v1.5.1)

Remote engineering (on a Linux engineering host) authors and reviews this pipeline but never
operates the laptop desktop, OBS or FFmpeg. Everything below runs **locally on the Windows 11
reference laptop** in an unlocked interactive session under an operator-approved 40-hex SHA.

## Prerequisites

- Windows 11 x64, unlocked session, AC power, ≥10 GB free disk.
- .NET 10 Desktop Runtime x64, PowerShell 7, Git, FFmpeg 7+ on PATH.
- OBS Studio 30+ with **Tools → WebSocket Server Settings** enabled, bound to `127.0.0.1`,
  authentication on. Set the password only in the local environment:
  `$env:AETHER_OBS_WEBSOCKET_PASSWORD = '<local password>'`.
- Local LLM provider configuration for Track B in a git-ignored `.env` at the trusted repository
  root. For the default OpenAI-compatible path the WPF shell reads **`OPENAI_API_KEY`,
  `OPENAI_BASE_URL` and `OPENAI_MODEL`** (`AETHER_MODEL_PROVIDER=openai`); `AETHER_CLOUD_*` may be
  used as endpoint/model fallbacks. For Gemini use `AETHER_MODEL_PROVIDER=gemini` plus
  `GEMINI_API_KEY/GEMINI_BASE_URL/GEMINI_MODEL`. Never commit or display it.

## Recording hygiene

`Record-Demo.ps1` temporarily enables Windows taskbar auto-hide through the documented shell
`SHAppBarMessage` API and restores the exact previous state in `finally` (even after a failed
scenario). Keep the mouse away from the bottom edge while recording so the hidden taskbar does not
reappear. No permanent setting, process restart or global display change is performed.

## 1. Prepare (trust + preflight + detached worktree)

```powershell
Set-Content C:\AetherWorkspace\automation\approved-revision.txt '<40-hex-approved-sha>' -Encoding ascii

pwsh -NoProfile -File tools/demo/Prepare-Demo.ps1 `
  -RepoRoot C:\AetherWorkspace\trusted `
  -ApprovedRevisionFile C:\AetherWorkspace\automation\approved-revision.txt
```

Creates `runs/demo-<stamp>-<sha8>` with a detached worktree, builds the solution and capture test
project, validates OBS WebSocket/FFmpeg/.NET/power/session and writes `demo-preparation.json`.

## 2. Record (v1.5.1 V151 is the current hero; Track B remains available)

```powershell
$env:AETHER_OBS_WEBSOCKET_PASSWORD = '<local OBS password>'
pwsh -NoProfile -File tools/demo/Record-Demo.ps1 `
  -RunDirectory C:\AetherWorkspace\runs\demo-<stamp>-<sha8> `
  -Scenario V151 `
  -EnvironmentFile C:\AetherWorkspace\trusted\.env
```

`Record-Demo.ps1` starts OBS locally, runs the real named-pipe desktop workflow
(`Category=DemoCapture`), drives the real WPF sample windows for the VEGA/ORIN ticker scene, stops
OBS, copies the raw MKV and writes `capture-V151-<stamp>.json`. v1.5.1 `V151` is deterministic
(`usedModel=false`) and includes the AI Command Center preset + WebView2 chart; `TrackA`/`TrackB`
remain available for the historical v1.1 tracks, and Track B still requires the local provider env.

## 2b. 25-second live-LLM demo (LiveShort25, v1.1)

`Record-Demo.ps1 -Scenario LiveShort25` captures the live PUBLIC LLM workflow with WebView2 and the
strict scope required for the short social demo. It **fails** on deterministic fallback, a WPF chart
substitution, missing Run click, stale/contradictory runtime state, unordered/missing stage timeline
or a repeat PID-set change. Use the operator runbook
[`docs/demo/live-short25-runbook.md`](../../docs/demo/live-short25-runbook.md).

The v1.1 builder is a real-UI scene compositor driven by
[`short25-timeline.json`](short25-timeline.json):

```bash
python3 tools/demo/build_short_video.py \
  --capture <capture-LiveShort25-*.json> \
  --events  <demo-events-LiveShort25-*.json> \
  --raw     <raw-LiveShort25-*.mp4> \
  --output-dir docs/assets \
  --approval approved-both --approval-date 2026-12-15
```

It validates the live/WebView2 plan, fresh authoritative runtime states, ordered stage timeline,
Run-click evidence and repeat PID reuse; then renders both masters plus the optional captioned 16:9
variant, thumbnails, `EN-v1.1.srt` and a sanitized manifest. Outputs are
`AetherWorkspace_Demo_25s_16x9_v1.1.mp4`, `AetherWorkspace_Demo_25s_9x16_v1.1.mp4`,
`AetherWorkspace_Demo_25s_16x9_v1.1_captioned.mp4`, `thumbnail-*-v1.1.png`,
`EN-v1.1.srt`, `AetherWorkspace_Demo_25s_v1.1_manifest.json`. Canonical unsuffixed assets are
byte-identical copies created for publication; v1.0 is archived under `docs/assets/archive/v1.0/`.
Builder approval is recorded in the manifest only; do not publish new media until the owner approves
each exact new SHA-256. `--work-dir` keeps per-scene intermediates; `--raw`/`--events` override the
capture paths.

## 3. Build and validate media

```powershell
pwsh -NoProfile -File tools/demo/Build-Video.ps1 `
  -CaptureManifest C:\AetherWorkspace\runs\<demo-run>\capture-V151-<stamp>.json
pwsh -NoProfile -File tools/demo/Validate-Video.ps1 `
  -VideoBuildManifest C:\AetherWorkspace\runs\<demo-run>\video-build.json
```

Produces `demo-hero.mp4` (H.264/yuv420p/1920×1080, 60–95 s) and `demo-preview.gif` (8–12 s,
≤8 MB). **V151 is caption-free**: it mixes `docs/demo/media/narration-v151.mp3` and does not burn
scene captions. Historical Track A/Track B builds keep the legacy captions. Validation requires an AAC
48 kHz stereo audio stream for narrated builds and does not publish: human review of the MP4/GIF and
provenance is mandatory before README/Wiki publication.

## One-command physical gate (recommended)

`tools/windows-test/Run-PhysicalReleaseGate.ps1` chains the approved-SHA reference-desktop suite,
per-WT ledger, 100-cycle UI measurement and the V151 capture/build/validate into one local
`results\physical-gate-<stamp>` directory with `gate-summary.json`:

```powershell
$env:AETHER_OBS_WEBSOCKET_PASSWORD = '<local OBS password>'
cd C:\AetherWorkspace\trusted
pwsh -NoProfile -File tools\windows-test\Run-PhysicalReleaseGate.ps1 `
  -RepoRoot C:\AetherWorkspace\trusted `
  -ApprovedRevisionFile C:\AetherWorkspace\automation\approved-revision.txt `
  -ConfigPath C:\AetherWorkspace\automation\test-config.json `
  -EnvironmentFile C:\AetherWorkspace\trusted\.env `
  -ManualLedgerPath C:\AetherWorkspace\wt-manual-ledger.json
```

OBS must already run with WebSocket enabled and the MKV/1080p profile/scene configured. Add
`-SkipMeasurements` or `-SkipCapture` for partial runs; `-CaptureScenarios V151` records the v1.5.1
hero; `-CaptureScenarios TrackA,TrackB` records the historical tracks
tracks. Add `-PromptObsPassword` if the OBS WebSocket password is not already in this PowerShell
process: the runner prompts once (hidden input) and passes it to child processes. Share
`gate-summary.json` and the sanitized manifests only.

## Failure/skip codes

`SKIPPED_UNAPPROVED_SHA`, `SKIPPED_ENVIRONMENT`, `FAIL_HARNESS`, `FAIL_PRODUCT`, `FAIL_MEDIA`.
Raw media and logs stay local; only sanitized manifests/screenshots approved by the operator are
committed.

## Files

| File | Purpose |
|---|---|
| `Prepare-Demo.ps1` | approved-SHA trust, detached worktree, build, preflight, preparation manifest |
| `Obs-Control.ps1` | minimal local OBS WebSocket 5.x start/stop control (localhost only) |
| `Record-Demo.ps1` | OBS recording + demo scenario + raw capture manifest |
| `Build-Video.ps1` | FFmpeg hero MP4 + GIF; V151 caption-free narrated mix, legacy Track A/B captions |
| `Validate-Video.ps1` | codec/dimensions/duration/pixel-format/GIF-size/black-frame QA |
| `demo-scenes.json` | V151/Track A/Track B captions and scene timing source of truth |
| `obs-profile.example.json` | documented OBS setup; never contains the password |
