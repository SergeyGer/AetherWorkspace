#!/usr/bin/env python3
"""Build the 25-second live-LLM AetherWorkspace demo (16:9 + 9:16) from a physical capture.

Requires ffmpeg/ffprobe on PATH. The capture must be a genuine LiveShort25 run (usedModel=true,
planner=cloud-plan, WebView2 chart selected); deterministic fallbacks, stale/contradictory runtime
state, missing Run click or an unordered stage timeline are rejected.

The v1.1 edit is a real-UI scene compositor:
* 16:9 uses tracked close-ups of the instruction field/Run controls, plan preview, recorded stage
  Timeline and Processes, plus the full workspace for launch and the VEGA->ORIN sync.
* 9:16 is a reframed vertical composition: split/tracked real-UI crops for the instruction and Run
  click, plan/Timeline close-ups, and stacked same-frame Watchlist / Risk Monitor / WebView2 bands
  for the launch and VEGA->ORIN beats.
* Labels are the four approved truthful labels, rendered only in reserved dark bands/caption strips.
* Overlay/crop decisions are disclosed in the edit manifest and evidence.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import re
import shutil
import subprocess
import sys
import tempfile
from datetime import datetime, timezone
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
DEFAULT_TIMELINE = Path(__file__).with_name("short25-timeline.json")
RELEASE = "v1.1"
LANDSCAPE_NAME = f"AetherWorkspace_Demo_25s_16x9_{RELEASE}.mp4"
VERTICAL_NAME = f"AetherWorkspace_Demo_25s_9x16_{RELEASE}.mp4"
MANIFEST_NAME = f"AetherWorkspace_Demo_25s_{RELEASE}_manifest.json"
SRT_NAME = f"EN-{RELEASE}.srt"
THUMB16_NAME = f"thumbnail-16x9-{RELEASE}.png"
THUMB9_NAME = f"thumbnail-9x16-{RELEASE}.png"


def run(cmd: list[str]) -> None:
    proc = subprocess.run(cmd, text=True, capture_output=True)
    if proc.returncode != 0:
        raise RuntimeError("command failed: " + " ".join(cmd) + "\n" + proc.stderr[-5000:])


def sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as handle:
        for chunk in iter(lambda: handle.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def probe(path: Path) -> dict:
    out = subprocess.check_output([
        "ffprobe", "-v", "error", "-show_streams", "-show_format", "-of", "json", str(path)
    ], text=True)
    data = json.loads(out)
    streams = data.get("streams", [])
    video = next((s for s in streams if s.get("codec_type") == "video"), None)
    audio = next((s for s in streams if s.get("codec_type") == "audio"), None)
    if video is None or audio is None:
        raise RuntimeError(f"{path}: missing video or audio stream")
    return {
        "durationSeconds": round(float(data["format"]["duration"]), 3),
        "bytes": path.stat().st_size,
        "video": {
            "codec": video.get("codec_name"),
            "width": int(video.get("width", 0)),
            "height": int(video.get("height", 0)),
            "pixFmt": video.get("pix_fmt"),
            "fps": video.get("r_frame_rate"),
        },
        "audio": {
            "codec": audio.get("codec_name"),
            "sampleRate": int(audio.get("sample_rate", 0)),
            "channels": int(audio.get("channels", 0)),
            "durationSeconds": round(float(audio.get("duration", 0)), 3),
        },
    }


def video_probe(path: Path) -> dict:
    out = subprocess.check_output([
        "ffprobe", "-v", "error", "-select_streams", "v:0", "-show_entries",
        "stream=width,height,duration,codec_name,pix_fmt,r_frame_rate", "-of", "json", str(path)
    ], text=True)
    stream = json.loads(out)["streams"][0]
    return {
        "width": int(stream["width"]),
        "height": int(stream["height"]),
        "codec": stream.get("codec_name"),
        "pixFmt": stream.get("pix_fmt"),
        "fps": stream.get("r_frame_rate"),
        "duration": float(stream.get("duration", 0)),
    }


def parse_time(value: str) -> datetime:
    return datetime.fromisoformat(value.replace("Z", "+00:00"))


def srt_time(seconds: float) -> str:
    milliseconds = int(round(max(0.0, seconds) * 1000))
    hours, milliseconds = divmod(milliseconds, 3_600_000)
    minutes, milliseconds = divmod(milliseconds, 60_000)
    secs, milliseconds = divmod(milliseconds, 1000)
    return f"{hours:02d}:{minutes:02d}:{secs:02d},{milliseconds:03d}"


def text_file(work: Path, name: str, text: str) -> Path:
    path = work / f"{name}.txt"
    path.write_text(text, encoding="utf-8")
    return path


def drawtext(path: Path, font: Path, size: int, x: int, y: int) -> str:
    return f"drawtext=fontfile={font}:textfile={path}:fontcolor=white:fontsize={size}:x={x}:y={y}"


def build_voiceover(timeline: dict, work: Path, duration: float) -> tuple[Path, list[dict]]:
    voiceover = timeline["voiceover"]
    inputs: list[str] = []
    filters: list[str] = []
    labels: list[str] = []
    entries: list[dict] = []
    for index, item in enumerate(voiceover):
        path = Path(item["file"])
        if not path.is_absolute():
            path = ROOT / path
        if not path.exists():
            raise RuntimeError(f"voiceover file missing: {path}")
        inputs += ["-i", str(path)]
        start = float(item["startSeconds"])
        delay = int(round(start * 1000))
        filters.append(f"[{index}:a]aresample=48000,aformat=sample_fmts=fltp:channel_layouts=stereo,adelay={delay}|{delay}[v{index}]")
        labels.append(f"[v{index}]")
        duration_seconds = float(subprocess.check_output([
            "ffprobe", "-v", "error", "-show_entries", "format=duration", "-of", "default=nw=1:nk=1", str(path)
        ], text=True).strip())
        entries.append({
            "file": path.relative_to(ROOT).as_posix() if path.is_relative_to(ROOT) else path.name,
            "sha256": sha256(path), "startSeconds": start,
            "durationSeconds": round(duration_seconds, 3),
            "endSeconds": round(min(duration, start + duration_seconds), 3), "text": item["text"],
        })
    filter_complex = (
        ";".join(filters)
        + ";" + "".join(labels)
        + f"amix=inputs={len(labels)}:duration=longest:normalize=0,apad=whole_dur={duration:.3f},"
        + f"atrim=0:{duration:.3f},loudnorm=I=-16:TP=-1.5:LRA=11[a]"
    )
    voice_path = work / "voiceover.wav"
    run(["ffmpeg", "-y", "-v", "error", *inputs, "-filter_complex", filter_complex, "-map", "[a]",
         "-ar", "48000", "-ac", "2", "-c:a", "pcm_s16le", str(voice_path)])
    return voice_path, entries


def mux(video_only: Path, voice: Path, output: Path, duration: float) -> None:
    run([
        "ffmpeg", "-y", "-v", "error", "-i", str(video_only), "-i", str(voice),
        "-map", "0:v:0", "-map", "1:a:0", "-c:v", "copy", "-c:a", "aac", "-b:a", "192k",
        "-ar", "48000", "-ac", "2", "-t", f"{duration:.3f}", "-movflags", "+faststart",
        "-fflags", "+bitexact", "-flags:a", "+bitexact", str(output),
    ])


def black_intervals(path: Path) -> list[dict]:
    out = subprocess.run([
        "ffmpeg", "-hide_banner", "-i", str(path), "-vf", "blackdetect=d=0.4:pix_th=0.10", "-an", "-f", "null", "-"
    ], text=True, capture_output=True).stderr
    intervals = []
    for match in re.finditer(r"black_start:(?P<s>[\d.]+) black_end:(?P<e>[\d.]+)", out):
        intervals.append({"start": float(match.group("s")), "end": float(match.group("e"))})
    return intervals


def validate_scene_bounds(fmt: str, spec: dict, raw_width: int, raw_height: int) -> None:
    width, height = int(spec["width"]), int(spec["height"])
    allowed = set(spec["allowedLabels"])
    for scene in spec["scenes"]:
        label = scene.get("label")
        if label and label not in allowed:
            raise RuntimeError(f"{fmt}/{scene['name']}: label '{label}' is not one of the approved truthful labels {sorted(allowed)}")
        if not scene.get("panels"):
            raise RuntimeError(f"{fmt}/{scene['name']}: at least one real-UI panel is required")
        for panel in scene["panels"]:
            for key in ("x", "y", "w", "h", "targetX", "targetY", "targetW", "targetH"):
                if key not in panel:
                    raise RuntimeError(f"{fmt}/{scene['name']}: panel key missing: {key}")
            if panel["x"] < 0 or panel["y"] < 0 or panel["x"] + panel["w"] > raw_width or panel["y"] + panel["h"] > raw_height:
                raise RuntimeError(f"{fmt}/{scene['name']}: source crop out of raw bounds: {panel}")
            if panel["w"] <= 0 or panel["h"] <= 0 or panel["targetW"] <= 0 or panel["targetH"] <= 0:
                raise RuntimeError(f"{fmt}/{scene['name']}: non-positive crop dimension: {panel}")
            if panel["targetX"] < 0 or panel["targetY"] < 0 or panel["targetX"] + panel["targetW"] > width or panel["targetY"] + panel["targetH"] > height:
                raise RuntimeError(f"{fmt}/{scene['name']}: target panel out of frame: {panel}")
        for caption in scene.get("captions", []):
            if caption["x"] < 0 or caption["y"] < 0 or caption["x"] + caption["w"] > width or caption["y"] + caption["h"] > height:
                raise RuntimeError(f"{fmt}/{scene['name']}: caption out of frame: {caption}")


def build_scene(
    *,
    fmt: str,
    spec: dict,
    scene: dict,
    raw: Path,
    raw_width: int,
    raw_height: int,
    src_start: float,
    work: Path,
    index: int,
    font_bold: Path,
    font_regular: Path,
    end_card: Path | None,
) -> tuple[Path, dict]:
    width, height = int(spec["width"]), int(spec["height"])
    duration = float(scene["duration"])
    output = work / f"scene-{index:02d}-{scene['name']}.mp4"
    label_font = Path(spec.get("labelFont", str(font_bold)))
    regular = Path(spec.get("fontRegular", str(font_regular)))
    top_rule = int(spec.get("topRule", 0))

    if end_card is not None:
        if not end_card.exists():
            raise RuntimeError(f"end card image missing: {end_card}")
        filter_complex = f"[0:v]scale={width}:{height},format=yuv420p[out]"
        inputs = ["-loop", "1", "-t", f"{duration:.3f}", "-i", str(end_card)]
        encode_segment(output, inputs, filter_complex, duration)
        return output, {
            "name": scene["name"], "kind": "endcard", "targetStart": float(scene["targetStart"]),
            "duration": duration, "image": end_card.name, "overlays": [],
        }

    label_file = text_file(work, f"label-{index:02d}-{scene['name']}", scene["label"].upper()) if scene.get("label") else None
    caption_files: list[tuple[dict, Path]] = []
    for caption_index, caption in enumerate(scene.get("captions", [])):
        caption_files.append((caption, text_file(work, f"caption-{index:02d}-{scene['name']}-{caption_index}", caption["text"].upper())))

    panel_count = len(scene["panels"])
    chain: list[str] = []
    if panel_count == 1:
        chain.append(f"[0:v]fps=30[src0]")
        source_labels = ["[src0]"]
    else:
        chain.append(f"[0:v]fps=30,split={panel_count}" + "".join(f"[src{i}]" for i in range(panel_count)))
        source_labels = [f"[src{i}]" for i in range(panel_count)]
    for panel_index, panel in enumerate(scene["panels"]):
        chain.append(
            f"{source_labels[panel_index]}crop={panel['w']}:{panel['h']}:{panel['x']}:{panel['y']},"
            f"scale={panel['targetW']}:{panel['targetH']}:flags=lanczos,setsar=1[p{panel_index}]"
        )
    current = "[1:v]"
    for panel_index, panel in enumerate(scene["panels"]):
        target = f"[o{panel_index}]"
        chain.append(f"{current}[p{panel_index}]overlay=x={panel['targetX']}:y={panel['targetY']}:shortest=1{target}")
        current = target

    overlays: list[dict] = []
    if top_rule > 0:
        chain.append(f"{current}drawbox=x=0:y=0:w={width}:h={top_rule}:color=0xC9A74A:t=fill[rule]")
        current = "[rule]"
        overlays.append({"type": "topRule", "height": top_rule, "color": "0xC9A74A"})
    if label_file is not None:
        label_x = int(spec.get("labelX", 64))
        label_y = int(spec.get("labelY", 32))
        label_size = int(spec.get("labelFontSize", 44))
        chain.append(f"{current}{drawtext(label_file, label_font, label_size, label_x, label_y)}[label]")
        current = "[label]"
        overlays.append({"type": "label", "text": scene["label"], "x": label_x, "y": label_y, "fontSize": label_size, "reservedBand": True})
    for caption, caption_file in caption_files:
        caption_font = int(caption.get("fontSize", 24))
        caption_x = int(caption.get("x", 0))
        caption_y = int(caption["y"])
        caption_h = int(caption["h"])
        chain.append(
            f"{current}drawbox=x={caption_x}:y={caption_y}:w={caption['w']}:h={caption_h}:color=0x0E2438:t=fill[capbox{len(overlays)}]"
        )
        current = f"[capbox{len(overlays)}]"
        caption_text_y = caption_y + max(0, (caption_h - caption_font) // 2 - 2)
        chain.append(f"{current}{drawtext(caption_file, regular, caption_font, 26, caption_text_y)}[captext{len(overlays)}]")
        current = f"[captext{len(overlays)}]"
        overlays.append({"type": "bandCaption", "text": caption["text"], "x": 26, "y": caption_text_y, "fontSize": caption_font, "reservedBand": True})
    chain.append(f"{current}format=yuv420p[out]")

    inputs = [
        "-ss", f"{max(0.0, src_start):.3f}", "-t", f"{duration:.3f}", "-i", str(raw),
        "-f", "lavfi", "-t", f"{duration:.3f}", "-i", f"color=c=0x071723:s={width}x{height}:r=30",
    ]
    encode_segment(output, inputs, ";".join(chain), duration)
    return output, {
        "name": scene["name"], "kind": "real-ui", "sourceEvent": scene["sourceEvent"],
        "sourceStartSeconds": round(src_start, 3), "targetStart": float(scene["targetStart"]),
        "duration": duration, "label": scene.get("label"),
        "panels": [
            {"x": p["x"], "y": p["y"], "w": p["w"], "h": p["h"],
             "targetX": p["targetX"], "targetY": p["targetY"], "targetW": p["targetW"], "targetH": p["targetH"]}
            for p in scene["panels"]
        ],
        "captions": scene.get("captions", []),
        "overlays": overlays,
    }


def encode_segment(output: Path, inputs: list[str], filter_complex: str, duration: float) -> None:
    run([
        "ffmpeg", "-y", "-v", "error", *inputs, "-filter_complex", filter_complex, "-map", "[out]",
        "-r", "30", "-t", f"{duration:.3f}", "-c:v", "libx264", "-preset", "medium", "-crf", "16",
        "-pix_fmt", "yuv420p", "-g", "60", "-keyint_min", "30", "-sc_threshold", "0", "-an",
        "-fflags", "+bitexact", "-flags:v", "+bitexact", str(output),
    ])


def make_captioned(source: Path, srt: Path, output: Path) -> None:
    """Optional Reddit variant: burn the EN SRT into the landscape master's bottom margin.

    The primary masters stay caption-free; this derivative is explicitly disclosed and approved
    separately by its own SHA. Captions are placed low and shallow so plan/timeline/processes data
    and app content stay unobstructed; only the Shell status strip in full-workspace scenes is below.
    """
    style = (
        "FontName=DejaVu Sans,FontSize=22,PrimaryColour=&H00FFFFFF,OutlineColour=&H00000000,"
        "BorderStyle=1,Outline=2,Shadow=0,Alignment=2,MarginV=18"
    )
    run([
        "ffmpeg", "-y", "-v", "error", "-i", str(source),
        "-vf", f"subtitles={srt.as_posix()}:force_style='{style}'",
        "-c:v", "libx264", "-preset", "medium", "-crf", "16", "-pix_fmt", "yuv420p",
        "-c:a", "copy", "-movflags", "+faststart",
        "-fflags", "+bitexact", "-flags:v", "+bitexact", "-flags:a", "+bitexact", str(output),
    ])


def make_thumbnails(*, raw: Path, vertical_master: Path, events: dict, recording_start: datetime,
                    output_dir: Path, timeline: dict, font_bold: Path, font_regular: Path) -> tuple[Path, Path]:
    event_map = {item["name"]: parse_time(item["timestampUtc"]) for item in events["events"]}
    apps_offset = (event_map["apps-visible"] - recording_start).total_seconds()
    thumb16 = output_dir / THUMB16_NAME
    title = text_file(output_dir, "_thumb16-title", "ONE INSTRUCTION. THREE APPS.")
    subtitle = text_file(output_dir, "_thumb16-sub", "AetherWorkspace  ·  live LLM demo")
    run([
        "ffmpeg", "-y", "-v", "error", "-ss", f"{max(0.0, apps_offset + 1.5):.3f}", "-i", str(raw), "-frames:v", "1",
        "-vf", (
            "scale=1280:720:force_original_aspect_ratio=increase,crop=1280:720,"
            "drawbox=x=0:y=528:w=1280:h=192:color=0x071723@0.94:t=fill,"
            f"{drawtext(title, font_bold, 46, 48, 558)},"
            f"{drawtext(subtitle, font_regular, 28, 48, 634)}"
        ),
        str(thumb16),
    ])
    (output_dir / "_thumb16-title.txt").unlink(missing_ok=True)
    (output_dir / "_thumb16-sub.txt").unlink(missing_ok=True)

    thumb9 = output_dir / THUMB9_NAME
    # Sync beat is 13.0-18.0; 15.2 s is inside the synchronized VEGA->ORIN shot. Text sits in the
    # reserved bottom safe band, never over the three bands.
    title9a = text_file(output_dir, "_thumb9-title", "ONE INSTRUCTION.")
    title9b = text_file(output_dir, "_thumb9-title2", "THREE APPS.")
    sub9 = text_file(output_dir, "_thumb9-sub", "AetherWorkspace  ·  live LLM demo")
    run([
        "ffmpeg", "-y", "-v", "error", "-ss", "15.2", "-i", str(vertical_master), "-frames:v", "1",
        "-vf", (
            "drawbox=x=0:y=1690:w=1080:h=230:color=0x071723@0.96:t=fill,"
            f"{drawtext(title9a, font_bold, 50, 48, 1712)},"
            f"{drawtext(title9b, font_bold, 50, 48, 1772)},"
            f"{drawtext(sub9, font_regular, 28, 48, 1844)}"
        ),
        str(thumb9),
    ])
    for suffix in ("title", "title2", "sub"):
        (output_dir / f"_thumb9-{suffix}.txt").unlink(missing_ok=True)
    return thumb16, thumb9


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--capture", required=True, help="capture manifest JSON from Record-Demo")
    parser.add_argument("--timeline", default=str(DEFAULT_TIMELINE))
    parser.add_argument("--output-dir", default=str(ROOT / "docs/assets"))
    parser.add_argument("--raw", help="override raw recording path")
    parser.add_argument("--events", help="override events JSON path")
    parser.add_argument("--work-dir", help="keep intermediate files here")
    parser.add_argument(
        "--approval",
        default="pending",
        choices=["pending", "approved-both", "approved-landscape", "approved-vertical"],
        help="owner approval status recorded in the manifest (AC-08); previous-release approval never carries forward",
    )
    parser.add_argument("--approval-date", default="", help="optional owner approval date (UTC) recorded in the manifest")
    args = parser.parse_args()

    if not shutil.which("ffmpeg") or not shutil.which("ffprobe"):
        raise RuntimeError("ffmpeg and ffprobe must be on PATH")
    capture = json.loads(Path(args.capture).read_text(encoding="utf-8"))
    events = json.loads(Path(args.events or capture["eventsFile"]).read_text(encoding="utf-8"))
    raw = Path(args.raw or capture["rawRecording"])
    config = json.loads(Path(args.timeline).read_text(encoding="utf-8"))
    output_dir = Path(args.output_dir)
    output_dir.mkdir(parents=True, exist_ok=True)
    duration = float(config["durationSeconds"])
    if not raw.exists():
        raise RuntimeError(f"raw recording missing: {raw}")

    if str(capture.get("scenario", "")) != config["scenario"]:
        raise RuntimeError(f"capture scenario {capture.get('scenario')} != required {config['scenario']}")
    if capture.get("usedModel") is not True or capture.get("planner") != "cloud-plan":
        raise RuntimeError("live-LLM gate failed: capture is not cloud-plan with usedModel=true")
    selected = capture.get("selectedApps") or events.get("selectedApps") or []
    if "sample.chart.webview2" not in selected or "sample.chart" in selected:
        raise RuntimeError(f"live-LLM short must use Watchlist + Risk + sample.chart.webview2; got {selected}")
    plan_preview = str(events.get("planPreview") or "")
    for required in ("planner=cloud-plan", "usedModel=true", "validation=PASS", "authorization=PASS", "execution=success", "providerModel=openai/gpt-4o-mini", "app=sample.chart.webview2"):
        if required not in plan_preview:
            raise RuntimeError(f"plan preview missing '{required}' (live WebView2 plan gate failed)")
    if "usedModel=false" in plan_preview or "deterministic-grammar" in plan_preview:
        raise RuntimeError("plan preview reports a deterministic fallback; refusing short video")

    event_names = {item.get("name") for item in events.get("events", [])}
    if "run-click" not in event_names:
        raise RuntimeError("capture lacks an observed Run Instruction click event")
    runtime_states_raw = events.get("runtimeStates") or []
    # The authenticated health probe also reports the operator Shell session; it is not a
    # launchable workspace app (the Applications/Processes grid filters on launchable) and is
    # excluded from the public runtime-state record to avoid implying an operator UI fault.
    runtime_states = [item for item in runtime_states_raw if str(item.get("appId", "")).startswith("sample.")]
    by_app = {item.get("appId"): item for item in runtime_states}
    for app_id in ("sample.watchlist", "sample.risk", "sample.chart.webview2"):
        runtime = by_app.get(app_id)
        if not runtime or runtime.get("state") != "HEALTHY" or not runtime.get("currentPid") or runtime.get("registered") is not True:
            raise RuntimeError(f"fresh runtime state for {app_id} is not healthy/registered: {runtime}")
    legacy = by_app.get("sample.chart")
    if not legacy or legacy.get("state") != "STOPPED" or legacy.get("currentPid"):
        raise RuntimeError(f"legacy WPF chart must remain stopped in the live WebView2 take: {legacy}")
    runtime_pids = sorted(int(by_app[app_id]["currentPid"]) for app_id in ("sample.watchlist", "sample.risk", "sample.chart.webview2"))
    if runtime_pids != sorted(int(pid) for pid in (capture.get("pids") or [])):
        raise RuntimeError(f"capture PIDs {capture.get('pids')} do not match broker runtime PIDs {runtime_pids}")
    stage_timeline = str(events.get("stageTimeline") or "")
    rows = []
    for line in stage_timeline.splitlines():
        parts = [part.strip() for part in line.split("|")]
        if len(parts) >= 4 and parts[0].isdigit():
            rows.append({"seq": int(parts[0]), "stage": parts[2], "outcome": parts[3]})
    def stage_index(stage: str, outcome: str) -> int:
        for index, row in enumerate(rows):
            if row["stage"] == stage and row["outcome"] == outcome:
                return index
        return -1
    required_order = [
        ("VALIDATING", "STARTED"), ("VALIDATING", "SUCCEEDED"),
        ("AUTHORIZING", "STARTED"), ("AUTHORIZING", "SUCCEEDED"),
        ("EXECUTING", "STARTED"), ("COMPLETED", "SUCCEEDED"),
    ]
    positions = [stage_index(stage, outcome) for stage, outcome in required_order]
    if any(position < 0 for position in positions) or positions != sorted(positions):
        raise RuntimeError(f"stage timeline does not prove ordered validation/authorization before execution: {stage_timeline}")
    if not re.search(r"run=run-[0-9a-f]+", stage_timeline) or not events.get("stageRunId"):
        raise RuntimeError("capture is missing the stage run id")
    if capture.get("rawSha256") and sha256(raw).lower() != str(capture["rawSha256"]).lower():
        raise RuntimeError("raw recording SHA-256 does not match capture manifest")

    repeat = events.get("repeat") or capture.get("repeat")
    if not isinstance(repeat, dict) or repeat.get("samePids") is not True:
        raise RuntimeError("repeat-run reuse gate failed: no AC-03 evidence that the second live run kept the same PIDs")
    if repeat.get("usedModel") is not True or repeat.get("planner") != "cloud-plan":
        raise RuntimeError("repeat-run evidence is not a live cloud-plan run")
    if "app=sample.chart.webview2" not in str(repeat.get("planPreview", "")):
        raise RuntimeError("repeat-run plan did not target sample.chart.webview2")
    if sorted(int(pid) for pid in (repeat.get("runtimePids") or [])) != runtime_pids:
        raise RuntimeError(f"repeat-run runtime PIDs {repeat.get('runtimePids')} differ from first-run runtime PIDs {runtime_pids}")

    event_map = {item["name"]: parse_time(item["timestampUtc"]) for item in events.get("events", [])}
    recording_start = parse_time(capture["recordingStartedUtc"])
    for fmt in ("16x9", "9x16"):
        for scene in config["formats"][fmt]["scenes"]:
            if scene["sourceEvent"] not in event_map:
                raise RuntimeError(f"{fmt}/{scene['name']}: required event missing from capture: {scene['sourceEvent']}")
    if "endCard" not in config:
        raise RuntimeError("timeline has no end card")
    end_start = float(config["endCard"]["targetStart"])
    end_duration = float(config["endCard"]["duration"])
    if abs(end_start + end_duration - duration) > 0.001:
        raise RuntimeError("end card does not finish the 25.0 s master")
    for fmt in ("16x9", "9x16"):
        expected = 0.0
        for scene in config["formats"][fmt]["scenes"]:
            if abs(float(scene["targetStart"]) - expected) > 0.001:
                raise RuntimeError(f"{fmt}/{scene['name']}: timeline gap/overlap at {expected}")
            expected += float(scene["duration"])
        if abs(expected - end_start) > 0.001:
            raise RuntimeError(f"{fmt}: scenes end at {expected}, end card starts at {end_start}")

    raw_info = video_probe(raw)
    raw_width, raw_height = raw_info["width"], raw_info["height"]
    raw_duration = float(subprocess.check_output([
        "ffprobe", "-v", "error", "-show_entries", "format=duration", "-of", "default=nw=1:nk=1", str(raw)
    ], text=True).strip())
    for fmt, spec in config["formats"].items():
        spec["allowedLabels"] = config["allowedLabels"]
        validate_scene_bounds(fmt, spec, raw_width, raw_height)

    font_bold = Path(config["fontBold"])
    font_regular = Path(config["fontRegular"])
    for font in (font_bold, font_regular):
        if not font.exists():
            raise RuntimeError(f"font not found: {font}")
    end16 = ROOT / config["endCard"]["image16"]
    end9 = ROOT / config["endCard"]["image9"]
    for image in (end16, end9):
        if not image.exists():
            raise RuntimeError(f"end card image missing: {image}")
    if not shutil.which("fc-match"):
        pass

    work_root = Path(args.work_dir) if args.work_dir else Path(tempfile.mkdtemp(prefix="aether-short25-"))
    work_root.mkdir(parents=True, exist_ok=True)
    voice_root = work_root / "voice"
    voice_root.mkdir(exist_ok=True)
    voice, voice_entries = build_voiceover(config, voice_root, duration)

    landscape = output_dir / LANDSCAPE_NAME
    vertical = output_dir / VERTICAL_NAME
    built: dict[str, dict] = {}
    for fmt, output, end_image in (("16x9", landscape, end16), ("9x16", vertical, end9)):
        fmt_work = work_root / fmt
        fmt_work.mkdir(exist_ok=True)
        segments: list[Path] = []
        decisions: list[dict] = []
        spec = config["formats"][fmt]
        for index, scene in enumerate(spec["scenes"]):
            src_start = (event_map[scene["sourceEvent"]] - recording_start).total_seconds() + float(scene.get("sourceOffsetSeconds", 0.0))
            if src_start < 0 or src_start + float(scene["duration"]) > raw_duration + 0.08:
                raise RuntimeError(f"{fmt}/{scene['name']}: source window {src_start:.3f}+{scene['duration']} outside raw {raw_duration:.3f}")
            segment, decision = build_scene(
                fmt=fmt, spec=spec, scene=scene, raw=raw, raw_width=raw_width, raw_height=raw_height,
                src_start=src_start, work=fmt_work, index=index, font_bold=font_bold, font_regular=font_regular, end_card=None,
            )
            segments.append(segment)
            decisions.append(decision)
        end_scene = {"name": "endcard", "targetStart": end_start, "duration": end_duration}
        end_segment, end_decision = build_scene(
            fmt=fmt, spec=spec, scene=end_scene, raw=raw, raw_width=raw_width, raw_height=raw_height,
            src_start=0.0, work=fmt_work, index=len(segments), font_bold=font_bold, font_regular=font_regular,
            end_card=end_image,
        )
        segments.append(end_segment)
        decisions.append(end_decision)
        concat_list = fmt_work / "concat.txt"
        concat_list.write_text("".join(f"file '{segment.as_posix()}'\n" for segment in segments), encoding="utf-8")
        video_only = fmt_work / "video-only.mp4"
        run(["ffmpeg", "-y", "-v", "error", "-f", "concat", "-safe", "0", "-i", str(concat_list), "-c", "copy",
             "-fflags", "+bitexact", "-flags:v", "+bitexact", str(video_only)])
        mux(video_only, voice, output, duration)
        info = probe(output)
        info["sha256"] = sha256(output)
        info["blackIntervals"] = black_intervals(output)
        if abs(info["durationSeconds"] - duration) > 0.5:
            raise RuntimeError(f"{fmt} duration {info['durationSeconds']} outside 25.0±0.5")
        expected = (1920, 1080) if fmt == "16x9" else (1080, 1920)
        if (info["video"]["width"], info["video"]["height"]) != expected:
            raise RuntimeError(f"{fmt} resolution {info['video']['width']}x{info['video']['height']} != {expected}")
        if info["video"]["codec"] != "h264" or info["video"]["pixFmt"] != "yuv420p":
            raise RuntimeError(f"{fmt} codec/pixel format invalid")
        if info["audio"]["codec"] != "aac" or info["audio"]["channels"] != 2 or info["audio"]["sampleRate"] != 48000:
            raise RuntimeError(f"{fmt} audio stream invalid")
        if info["blackIntervals"]:
            raise RuntimeError(f"{fmt} has black intervals: {info['blackIntervals']}")
        built[fmt] = {"info": info, "decisions": decisions}

    thumb16, thumb9 = make_thumbnails(
        raw=raw, vertical_master=vertical, events=events, recording_start=recording_start,
        output_dir=output_dir, timeline=config, font_bold=font_bold, font_regular=font_regular,
    )

    srt_lines: list[str] = []
    for index, entry in enumerate(voice_entries, 1):
        srt_lines += [str(index), f"{srt_time(entry['startSeconds'])} --> {srt_time(entry['endSeconds'])}", entry["text"], ""]
    srt_path = output_dir / SRT_NAME
    srt_path.write_text("\n".join(srt_lines), encoding="utf-8")
    captioned = output_dir / f"AetherWorkspace_Demo_25s_16x9_{RELEASE}_captioned.mp4"
    make_captioned(landscape, srt_path, captioned)
    captioned_probe = probe(captioned)
    captioned_sha = sha256(captioned)

    manifest = {
        "schemaVersion": "1.1",
        "kind": "aetherworkspace-25s-live-demo-manifest",
        "release": RELEASE,
        "supersedes": "AetherWorkspace_Demo_25s_manifest.json (previous approved v1.0 release; its approval/hashes do not carry forward)",
        "generatedAtUtc": datetime.now(timezone.utc).isoformat().replace("+00:00", "Z"),
        "scenario": config["scenario"],
        "capture": {
            "approvedSha": capture.get("approvedSha"),
            "runId": capture.get("runId"),
            "capturedAtUtc": capture.get("capturedAtUtc"),
            "recordingStartedUtc": capture.get("recordingStartedUtc"),
            "traceId": capture.get("traceId") or events.get("traceId"),
            "planId": capture.get("planId") or events.get("planId"),
            "planner": "cloud-plan",
            "provider": capture.get("provider") or events.get("provider"),
            "model": capture.get("model") or events.get("model"),
            "usedModel": True,
            "classification": capture.get("classification") or events.get("classification") or "PUBLIC",
            "cloudConsent": bool(capture.get("cloudConsent") or events.get("cloudConsent")),
            "selectedApps": selected,
            "authorizationOutcome": capture.get("authorizationOutcome") or events.get("authorizationOutcome"),
            "egress": {
                "attempts": capture.get("egressAttempts", events.get("egressAttempts")),
                "succeeded": capture.get("egressSucceeded", events.get("egressSucceeded")),
                "denied": capture.get("egressDenied", events.get("egressDenied")),
            },
            "tickers": capture.get("tickers") or events.get("tickers"),
            "tickerTransitions": capture.get("tickerTransitions") or events.get("tickerTransitions"),
            "renderAcknowledgements": capture.get("renderAcknowledgements") or events.get("renderAcknowledgements"),
            "pids": capture.get("pids") or events.get("pids"),
            "runtimePids": runtime_pids,
            "rawSha256": capture.get("rawSha256"),
            "rawDurationSeconds": round(raw_duration, 3),
            "instruction": events.get("instruction"),
            "planPreview": plan_preview,
            "stageRunId": events.get("stageRunId"),
            "stageTimeline": stage_timeline,
            "stageEventCount": len(rows),
            "runtimeStates": runtime_states,
            "runtimeObservationNote": "Launchable sample apps only; the operator Shell session is reported by the broker health probe but is not a workspace app and is excluded from Applications/Processes and this public state list.",
            "appsObservation": events.get("appsObservation"),
            "processesSnapshot": events.get("processesText"),
            "runClickObserved": "run-click" in event_names,
            "repeatRun": {
                "traceId": repeat.get("traceId"),
                "planId": repeat.get("planId"),
                "planner": repeat.get("planner"),
                "usedModel": repeat.get("usedModel"),
                "pidsBefore": repeat.get("pidsBefore"),
                "pidsAfter": repeat.get("pidsAfter"),
                "runtimePids": repeat.get("runtimePids"),
                "samePids": repeat.get("samePids"),
            },
        },
        "edit": {
            "timeline": Path(args.timeline).name,
            "timelineSha256": sha256(Path(args.timeline)),
            "durationSeconds": duration,
            "landscape": built["16x9"]["decisions"],
            "vertical": built["9x16"]["decisions"],
            "voiceover": voice_entries,
            "editorial": config.get("editorial", {}),
        },
        "outputs": {
            "landscape": {"file": landscape.name, "sha256": built["16x9"]["info"]["sha256"], "bytes": landscape.stat().st_size, "probe": built["16x9"]["info"]},
            "vertical": {"file": vertical.name, "sha256": built["9x16"]["info"]["sha256"], "bytes": vertical.stat().st_size, "probe": built["9x16"]["info"]},
            "thumbnail16x9": {"file": thumb16.name, "sha256": sha256(thumb16), "bytes": thumb16.stat().st_size},
            "thumbnail9x16": {"file": thumb9.name, "sha256": sha256(thumb9), "bytes": thumb9.stat().st_size},
            "srt": {"file": srt_path.name, "sha256": sha256(srt_path), "bytes": srt_path.stat().st_size},
            "captionedLandscapeOptional": {
                "file": captioned.name, "sha256": captioned_sha, "bytes": captioned.stat().st_size,
                "probe": captioned_probe,
                "note": "Optional Reddit variant: EN captions burned into the bottom margin; primary masters are caption-free.",
            },
        },
        "checks": {
            "liveProviderUsed": True,
            "noDeterministicFallback": True,
            "planUsesWebView2": True,
            "repeatRunReusedPids": True,
            "stageOrderValidated": True,
            "authoritativeRuntimeHealthy": True,
            "runClickObserved": True,
            "captionsBurnedIn": False,
            "captionedVariantBurnedIn": True,
            "ownerApproval": args.approval,
        },
        "approval": {
            "status": args.approval,
            "recordedDateUtc": args.approval_date or None,
            "scope": {
                "landscape": args.approval in {"approved-both", "approved-landscape"},
                "vertical": args.approval in {"approved-both", "approved-vertical"},
                "captionedLandscapeOptional": args.approval in {"approved-both", "approved-landscape"},
            },
            "previousReleaseApprovalDoesNotCarryForward": True,
            "owner": "project owner (SergeyGer)",
            "channel": "explicit in-session approval for exactly these new asset SHA-256 values before GitHub publication",
        },
    }
    manifest_path = output_dir / MANIFEST_NAME
    manifest_path.write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({
        "landscape": str(landscape), "vertical": str(vertical),
        "thumbnail16x9": str(thumb16), "thumbnail9x16": str(thumb9),
        "srt": str(srt_path), "manifest": str(manifest_path),
        "captionedLandscape": str(captioned),
        "landscapeSha256": built["16x9"]["info"]["sha256"], "verticalSha256": built["9x16"]["info"]["sha256"],
        "captionedSha256": captioned_sha,
        "durationSeconds": duration,
    }, indent=2))
    return 0


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except Exception as exc:
        print(f"SHORT VIDEO BUILD FAILED: {exc}", file=sys.stderr)
        raise SystemExit(1)
