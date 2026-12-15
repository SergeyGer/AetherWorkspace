# Brand and repository preview assets

## Social preview

- [`social-preview.png`](social-preview.png) — **1280 × 640** raster for GitHub's repository
  social preview (link unfurls on social platforms).
- [`social-preview.svg`](social-preview.svg) — editable vector source (same layout).

Design language (v1.1 final-state refresh, 2026-11-18): strict banking/institutional template —
deep navy field, restrained gold rules and guilloche ornament, serif wordmark and **large mobile-first
typography** with no fine print. Primary message: “AI proposes. Policy decides. Execution is
enforced.” Secondary product line: “Hybrid AI · Privacy gateway · Heterogeneous UI” (the v1.1→v1.5
direction). Every text element is at least 42 px at 1280×640 so the preview stays legible on a
smartphone. Palette: `#06131F`–`#0C2539` (navy), `#C8A45C` / `#E7CD92` (gold), `#F4EFE4` (ivory),
`#93A7B8` (muted slate). Type: DejaVu Serif for the wordmark, DejaVu Sans Bold for messaging.

**Set it on GitHub:** repository → **Settings → General → Social preview → Edit → Upload**
`docs/assets/social-preview.png`. (GitHub has no API for this setting.)

Regenerate after editing the SVG with any SVG rasterizer; the committed PNG was rendered with
`sharp` at 2× then downscaled to 1280 × 640:

```bash
npm install sharp
node -e "const sharp=require('sharp');const fs=require('fs');sharp(fs.readFileSync('docs/assets/social-preview.svg'),{density:288}).resize(1280,640,{fit:'cover'}).png().toFile('docs/assets/social-preview.png')"
```

## Coverage badge

[`coverage-badge.svg`](coverage-badge.svg) is generated from measured portable-suite coverage by
`tools/coverage/summarize-coverage.py` (see [`docs/testing/coverage.md`](../testing/coverage.md)).
Do not hand-edit it; regenerate after a coverage measurement.

## Demo media — 25-second live-LLM short, v1.1 final quality correction (2026-12-15)

**Current** live-model short, captured on the physical Windows 11 reference desktop from approved
commit `23ea502c531bd80742539afc4498ce1745aea6d7`. Provenance: `planner=cloud-plan`,
`usedModel=true`, `openai/gpt-4o-mini`, PUBLIC synthetic data, one egress attempt; strict Watchlist +
Risk + WebView2 scope; fresh runtime state shows all three selected apps HEALTHY with current PIDs
(22640, 27836, 25680), legacy WPF chart STOPPED; ordered stage timeline (validation + whole-plan
authorization before execution); repeat run reused the same PIDs. Synthetic English voiceover;
primary masters are caption-free; an optional separately approved captioned 16:9 Reddit export burns
the EN SRT into the bottom margin. Reddit/YouTube uploads are owner actions.

Owner approval (2026-12-15) covers the exact SHA-256 values below for landscape, vertical, both
thumbnails, EN.srt and the optional captioned export. The canonical unsuffixed masters/manifest are
byte-identical copies of the approved `_v1.1` files.

| File | Description | SHA-256 |
|---|---|---|
| `AetherWorkspace_Demo_25s_16x9.mp4` / `AetherWorkspace_Demo_25s_16x9_v1.1.mp4` | Landscape master (1920×1080, 25.000 s, H.264 yuv420p 30 fps + AAC 48 kHz stereo, 3.30 MB) | `4701889422aea74568b50be0c90e3cf49d3aee3b54d9bc7950d9484f730f8888` |
| `AetherWorkspace_Demo_25s_9x16.mp4` / `AetherWorkspace_Demo_25s_9x16_v1.1.mp4` | Vertical Short (1080×1920, 25.000 s, same-frame stacked Watchlist/Risk/WebView2 sync bands; 2.84 MB) | `aeb03cad63200d886770e13fcf48d0f2149bd84690ec1ad05e6e2e90257de6b3` |
| `AetherWorkspace_Demo_25s_16x9_v1.1_captioned.mp4` | Optional captioned 16:9 Reddit variant (EN SRT burned into bottom margin; 25.000 s, 2.75 MB) | `f4b69c36226f1b86b87f2ed76c9e9344c755473a876f192fc1b27e8daefdeac7` |
| `thumbnail-16x9.png` / `thumbnail-16x9-v1.1.png` | 1280×720 landscape thumbnail | `ff554be7172e33ebc517d68073ee8975fc9a408c89f86509691c514b2092ba0d` |
| `thumbnail-9x16.png` / `thumbnail-9x16-v1.1.png` | 1080×1920 vertical thumbnail | `38ef985a3ccd541b3984ea98cc989425b11065b6cacaedf41443159793d2af44` |
| `EN.srt` / `EN-v1.1.srt` | English speech/subtitle sidecar (not burned into masters) | `4d8f61a46e909ed312799e92b72f91fb458a72c4551da189c03999b3731ca2bd` |
| `AetherWorkspace_Demo_25s_manifest.json` / `AetherWorkspace_Demo_25s_v1.1_manifest.json` | Sanitized capture/edit/probe/approval manifest (`ownerApproval=approved-both`) | `cf68a138ccaf278fc5a667ac3bee9ac4d66642e79719e04e978b6f261b5c19f2` |

Evidence: [`2026-12-15-live-short25-v1.1-gate.md`](../testing/evidence/2026-12-15-live-short25-v1.1-gate.md) ·
Publication metadata: [`live-short25-publication.md`](../demo/live-short25-publication.md) ·
Voiceover sources: `../demo/media/short25/voiceover/`, `../demo/media/short25/narration-25s.mp3`;
v1.1 end cards: `../demo/media/short25/endcard-16x9-v1.1.png`, `endcard-9x16-v1.1.png`.

Mobile note: labels, hook/plan provenance, synchronized bands and end card were reviewed on a
representative 360 px-wide preview; the dense Timeline/Processes close-ups are complete and legible at
1080p but require full resolution at 360 px. Actual-phone playback was NOT RUN.

## Demo media — 25-second live-LLM short, v1.0 (archived)

The previously approved v1.0 assets are preserved unchanged under
[`archive/v1.0/`](archive/v1.0/README.md) with their original hashes (`be2a7fc6…`, `532a5766…`,
`3dc3c9c5…`, `c45474cf…`, `99b20437…`). Their approval does **not** carry forward; v1.0 showed
`STOPPED` with no live PID for running apps and used sequential full-height vertical crops.
Evidence: [`2026-12-15-live-short25-gate.md`](../testing/evidence/2026-12-15-live-short25-gate.md).

## Demo media (v1.5.2)

**v1.5.2 presentation patch:** the reviewed V151 hero with the previous hero's intro and outro
cards/voiceover added. No runtime changes. Caption-free; synthetic English voiceover.
**Watch:** [https://youtu.be/gYbkSSczabY](https://youtu.be/gYbkSSczabY).

| File | Description | SHA-256 |
|---|---|---|
| `demo-hero-v152.mp4` | V151 hero + previous intro/outro (84.9 s, H.264 1080p30 + AAC 48 kHz stereo) | `799d686b0f7fcddd8e3338b861d1424f94d9683699a6c128875f34f48c974fcf` |
| `demo-preview-v152.gif` | 10 s preview of the composed hero | `3c024d196026da5cb6e4c267a4f29fb7ba9b9a7732f86150b5a6a3821f43ed24` |

Evidence: [`2026-11-19-v1.5.2-hero-intro-outro.md`](../testing/evidence/2026-11-19-v1.5.2-hero-intro-outro.md).

## Demo media (v1.5.1)

**v1.5.1 hero:** AI Command Center → Strict workspace → WPF + WebView2 execution. Synthetic English
voiceover, **no on-screen captions**; deterministic provenance (`usedModel=false`). The approved MP4
was reviewed on a physical Windows 11 render; the composed v1.5.2 revision is published at
[YouTube](https://youtu.be/gYbkSSczabY).

| File | Description | SHA-256 |
|---|---|---|
| `demo-hero-v151.mp4` | Approved v1.5.1 hero (76.8 s, H.264 1080p30 + AAC 48 kHz stereo, caption-free synthetic English voiceover) | `90eac9809d44b4e9adefb6e8426173679f06035dd81242d46afafded00f813b3` |
| `demo-preview-v151.gif` | Animated 10 s preview re-derived from the approved MP4 (960×540, no captions) | `a341b70cc5544d403ba74d1855ceb24bfdbc01d3985c23f398d3b8133b623bde` |
| `../demo/media/narration-v151.mp3` | Synthetic English voiceover source | `a31f43a43d5003b4f7e4e7d46e76debc413f1f06df672d452c6c2851274f93d1` |

Evidence: [`2026-11-19-v1.5.1-final-gate.md`](../testing/evidence/2026-11-19-v1.5.1-final-gate.md)
and [`narration-script-v151.md`](../demo/narration-script-v151.md). The prior v1.1 narrated Track B
hero remains below as historical media.

## Demo media (v1.1)

**Published narrated demo:** [YouTube — AetherWorkspace Track B](https://youtu.be/CFJJZX-QcnU)
(English synthetic voiceover). The repository MP4 is the same final media derived from the validated
capture.

| File | Description | SHA-256 |
|---|---|---|
| `demo-hero.mp4` | **Narrated final hero** (English neural voiceover, social-preview intro, 1 s crossfades, GitHub outro; H.264 1080p30 + AAC 48 kHz, 93.37 s) | `81a50060edf3ce59de9a894eae239669a35f47471efba005bc3028f209ccdc16` |
| `demo-hero-capture.mp4` | Validated clean Track B interface capture with corrected captions (H.264/1080p30, 81.37 s, taskbar hidden, planner readable) | `9a036a92d773321674063f2a8e733a49b798d6cf861cf942c926b719442ecf24` |
| `demo-preview.gif` | Animated ticker preview from the same rebuilt capture | `13022461e3b7c3120a4138dd4f70d6785623c27826fb68efb3f955d3600ca8c4` |
| `social-preview.png` | Mobile-first final-state social preview (1280×640) | `efa6c3640cfce32ba07d784636126f520a804ba4ec661067f329a6b6701a5c9f` |

Source evidence: `docs/testing/evidence/2026-11-18-v1.1-track-b-demo-gate.md` (capture) and
`docs/testing/evidence/2026-11-18-v1.1-narrated-demo.md` (narrated derivative). The voiceover is
synthetic neural TTS; no human voice is claimed. Raw recordings and provider credentials remain local.
