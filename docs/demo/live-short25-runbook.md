# 25-second live-LLM demo — operator capture runbook

Operator-owned capture for the 25-second live-LLM social demo (landscape + vertical Short). The
Linux engineering host prepares code, media tooling and the edit; the Windows 11 reference desktop
performs the interactive capture with OBS and a real configured provider.

## Preconditions

- Approved full 40-hex SHA on `origin/main` (use the SHA from the corrective PR that adds
  `LiveShort25` and the WebView2 live-planning contract).
- Windows 11 x64, unlocked interactive session, AC power, OBS with WebSocket on `127.0.0.1:4455`,
  FFmpeg on PATH, and a real provider configured in the git-ignored `.env` (OpenAI-compatible or
  Gemini). Never print or commit credentials or the endpoint.
- No unrelated windows on the captured display; the taskbar is auto-hidden/restored by the demo tools.

## 1. Trust and prepare

```powershell
cd C:\AetherWorkspace\trusted
git fetch origin
git checkout <approved-full-sha>
Set-Content -LiteralPath C:\AetherWorkspace\approved-revision.txt -Value '<approved-full-sha>' -Encoding ascii

$secure = Read-Host -AsSecureString 'OBS WebSocket password'
$env:AETHER_OBS_WEBSOCKET_PASSWORD = [System.Net.NetworkCredential]::new('', $secure).Password

pwsh -NoProfile -File .\tools\demo\Prepare-Demo.ps1 `
  -RepoRoot C:\AetherWorkspace\trusted `
  -ApprovedRevisionFile C:\AetherWorkspace\approved-revision.txt
```

Keep the password environment variable set for the recording process.

## 2. Record `LiveShort25`

```powershell
$run = Get-ChildItem C:\AetherWorkspace\runs -Directory |
  Where-Object { Test-Path (Join-Path $_.FullName 'demo-preparation.json') } |
  Sort-Object LastWriteTime | Select-Object -Last 1 -ExpandProperty FullName

pwsh -NoProfile -File .\tools\demo\Record-Demo.ps1 `
  -RunDirectory $run `
  -Scenario LiveShort25 `
  -EnvironmentFile C:\AetherWorkspace\trusted\.env
```

The scenario drives the real WPF Shell over named pipes:

1. PUBLIC classification, explicit cloud consent, LLM-assisted planner, WebView2 preset;
2. progressive typing of the fixed instruction;
3. a real provider call; the capture **fails** unless `planner=cloud-plan`, `usedModel=true`,
   Strict scope, and a five-step plan targeting `sample.chart.webview2`;
4. plan preview, validation, minimization and side-by-side layout;
5. Watchlist VEGA → ORIN with Risk + WebView2 bridge acknowledgement;
6. Processes/Inspector/trace close-up and capture events;
7. a second live run that must keep the same Watchlist/Risk/WebView2 host PIDs (AC-03 repeat-run
   reuse gate; the extra raw segment is outside the 25 s edit).

A provider timeout/fallback, a WPF-chart substitution or changed PIDs on the repeat run is a failed
capture; do not relabel it.

### Clean capture stage

- Ensure OBS's Display Capture source is bound to the **currently attached** monitor; a stale monitor
  id records black. Verify the first frames before trusting a take.
- The Windows desktop must be unlocked and interactive. If it is locked, OBS records the lock screen;
  stop and ask the owner to sign in. Do not attempt unattended unlocking.
- Minimise unrelated windows (browser, IDE, chat, terminal) and use a plain backdrop behind the real
  Shell/sample windows. Do not mock the UI. The accepted take used a solid dark backdrop and an
  editorial lower-third for the opening 6 s; both are disclosed in the evidence and publication
  metadata.
- Keep the display awake for the take; do not touch the desktop during capture.

## 3. Hand-off

The capture test writes `demo-events-LiveShort25-*.json`; `Record-Demo.ps1` writes
`capture-LiveShort25-*.json` and the raw recording. The test also writes the second live run's trace,
PIDs and plan preview under `repeat`; the builder requires `samePids=true`. Zip the **whole prepared
run directory** (raw, events, capture and `demo-preparation.json`) and return it to the engineering
host:

```powershell
Compress-Archive -Path "$run\*" -DestinationPath C:\AetherWorkspace\live-short25-capture.zip -Force
```

Raw media and provider credentials stay local; do not upload raw captures, secrets, or unrelated
screen content to GitHub. The engineering host builds both MP4s, SRT, thumbnails and the sanitized
evidence manifest, then requests individual owner approval for landscape and vertical publication.
