# 25-second live-LLM demo — operator capture runbook (v1.1)

Operator-owned capture for the 25-second live-LLM social demo (landscape + vertical Short). The
Linux engineering host prepares code, media tooling and the edit; the Windows 11 reference desktop
performs the interactive capture with OBS and a real configured provider. The v1.1 media is built
from approved commit `23ea502c531bd80742539afc4498ce1745aea6d7`; evidence is
[`2026-12-15-live-short25-v1.1-gate.md`](../testing/evidence/2026-12-15-live-short25-v1.1-gate.md).

## Preconditions

- Approved full 40-hex SHA on `origin/main` (the corrective PR merge that includes FIX-01/02/03 and
  the T09 capture harness).
- Windows 11 x64, unlocked interactive session, AC power, OBS with WebSocket on `127.0.0.1:4455`,
  FFmpeg on PATH, and a real provider configured in the git-ignored `.env` (OpenAI-compatible or
  Gemini). Never print or commit credentials or the endpoint.
- No unrelated windows on the captured display; the taskbar is auto-hidden/restored by the demo tools.
- OBS must be running with its WebSocket server listening before the capture; if OBS reports a
  startup/crash error after an unclean shutdown, restart OBS cleanly (closing the error dialog) and
  verify port 4455 before recording. Do not start a second OBS instance.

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
4. wait for authoritative runtime convergence: selected Watchlist/Risk/WebView2 `HEALTHY` with
   current PIDs, legacy WPF chart `STOPPED`; capture Applications, Processes, plan preview and the
   full read-only stage Timeline;
5. real Run click event; plan/Timeline close-ups; minimization and side-by-side layout;
6. Watchlist VEGA → ORIN with Risk + WebView2 bridge acknowledgement;
7. Processes/Inspector/trace close-up and capture events;
8. a second live run that must keep the same Watchlist/Risk/WebView2 host PIDs (AC-03 repeat-run
   reuse gate; the capture compares sorted PID sets and records `samePids=true`; the extra raw
   segment is outside the 25 s edit).

A provider timeout/fallback, a WPF-chart substitution, a missing Run click, a STOPPED/live-PID
contradiction, an unordered/missing stage timeline or changed PIDs on the repeat run is a failed
capture; do not relabel it.

### Clean capture stage

- Ensure OBS's Display Capture source is bound to the **currently attached** monitor; a stale monitor
  id records black. Verify the first frames before trusting a take.
- The Windows desktop must be unlocked and interactive. If it is locked, OBS records the lock screen;
  stop and ask the owner to sign in. Do not attempt unattended unlocking.
- Minimise unrelated windows (browser, IDE, chat, terminal) and use a plain dark backdrop behind the
  real Shell/sample windows. Do not mock the UI or add status overlays. The accepted v1.1 take used a
  solid dark backdrop; the edit adds only reserved labels/band captions and real-UI close-ups.
- Keep the display awake for the take; do not touch the desktop during capture.

## 3. Hand-off

The capture test writes `demo-events-LiveShort25-*.json`; `Record-Demo.ps1` writes
`capture-LiveShort25-*.json` and the raw recording. The test also writes the second live run's trace,
sorted PIDs and plan preview under `repeat`; the builder requires `samePids=true`. Copy the raw,
events, capture and preparation manifest to the engineering host for the edit; raw media and
credentials stay local and must not be pushed to GitHub.

```powershell
Compress-Archive -Path "$run\*" -DestinationPath C:\AetherWorkspace\live-short25-capture.zip -Force
```

The engineering host builds both masters, the optional captioned variant, SRT, thumbnails and the
sanitized manifest with `python3 tools/demo/build_short_video.py` (see
[`tools/demo/README.md`](../../tools/demo/README.md)). Revised media stays pending until the owner
approves **each exact new SHA-256**; earlier approval does not carry forward. After approval the
assets/docs evidence are published by PR, and raw captures/credentials remain local.
