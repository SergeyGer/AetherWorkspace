# 25s live-LLM planner smoke — WebView2 short instruction

Pre-capture contract verification for issue #156. This is a **Linux headless live-provider smoke**,
not the final video: it proves the live planning contract and WebView2 target before the physical
Windows Short recording.

## Configuration

| Item | Value |
|---|---|
| Classification / consent | `PUBLIC` / explicit cloud consent |
| Provider / model | `openai` / `gpt-4o-mini` |
| Planner mode | cloud preferred (`--planner cloud --cloud-enabled --cloud-consent`) |
| Instruction | `Open Vega analytics with Watchlist, Risk Monitor and WebView2 Chart. Arrange and synchronize all three applications.` |
| Transport | Linux headless broker over Unix domain socket (test-only registry includes `sample.chart.webview2` as a chart-role process) |
| Secrets | loaded from local git-ignored `.env`; never printed or committed |

## Result

- `success=true`, `status=succeeded`, `planner=cloud-plan`, `usedModel=true`, `planId=plan-1`.
- Model-generated plan: 5 steps — LaunchApp Watchlist, LaunchApp Risk, LaunchApp
  **`sample.chart.webview2`**, PublishContext `synthetic.instrument.vega`, ArrangeWindows
  `side-by-side`; **no** WPF `sample.chart` and **no** deterministic fallback.
- Deterministic executor validated and authorized all five steps; all succeeded.
- Egress: attempts=1, externalAttempts=1, denied=0; PUBLIC-only policy unchanged.
- Sanitized trace id: `367699e088cdb48e55067d909d3c085`.

This does not replace the physical Windows capture for AC-01/AC-03/AC-04; the final capture shows the
real WPF Shell, live `cloud-plan`, the independent WebView2 host process and the repeat-run reuse
gate — see [`2026-12-15-live-short25-gate.md`](2026-12-15-live-short25-gate.md).
