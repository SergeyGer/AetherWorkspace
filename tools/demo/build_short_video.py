#!/usr/bin/env python3
"""Build the 25-second live-LLM AetherWorkspace demo (16:9 + 9:16) from a physical capture.

Requires ffmpeg/ffprobe on PATH. The capture must be a genuine LiveShort25 run (usedModel=true,
planner=cloud-plan, WebView2 chart selected); deterministic fallbacks are rejected.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import math
import re
import shutil
import subprocess
import sys
import tempfile
from datetime import datetime, timezone
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
DEFAULT_TIMELINE = Path(__file__).with_name("short25-timeline.json")


def run(cmd: list[str]) -> None:
    proc = subprocess.run(cmd, text=True, capture_output=True)
    if proc.returncode != 0:
        raise RuntimeError("command failed: " + " ".join(cmd) + "\n" + proc.stderr[-4000:])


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


def parse_time(value: str) -> datetime:
    return datetime.fromisoformat(value.replace("Z", "+00:00"))


def srt_time(seconds: float) -> str:
    milliseconds = int(round(max(0.0, seconds) * 1000))
    hours, milliseconds = divmod(milliseconds, 3_600_000)
    minutes, milliseconds = divmod(milliseconds, 60_000)
    secs, milliseconds = divmod(milliseconds, 1000)
    return f"{hours:02d}:{minutes:02d}:{secs:02d},{milliseconds:03d}"


def label_text_path(work: Path, text: str, index: int) -> Path:
    path = work / f"label-{index}.txt"
    path.write_text(text.upper(), encoding="utf-8")
    return path


def drawtext_chain(label_file: Path, font: Path, font_size: int, x: int, y: int) -> str:
    return (
        f"drawtext=fontfile={font}:textfile={label_file}:fontcolor=white:fontsize={font_size}:"
        f"box=1:boxcolor=0x000000@0.72:boxborderw=18:x={x}:y={y}"
    )


def build_video_format(
    *,
    fmt: str,
    clips: list[dict],
    end_card: dict,
    raw: Path,
    recording_start: datetime,
    event_map: dict[str, datetime],
    out_duration: float,
    timeline: dict,
    work: Path,
    output: Path,
) -> dict:
    if fmt == "16x9":
        width, height = 1920, 1080
        font_size, label_x, label_y = 42, 64, 64
    else:
        width, height = 1080, 1920
        font_size, label_x, label_y = 56, 72, 190
    font = Path(timeline["fontBold"])
    if not font.exists():
        raise RuntimeError(f"font not found: {font}")

    segments: list[Path] = []
    decisions: list[dict] = []
    expected_start = 0.0
    for index, clip in enumerate(clips):
        if abs(clip["targetStart"] - expected_start) > 0.001:
            raise RuntimeError(f"{fmt} clip '{clip['name']}' targetStart {clip['targetStart']} != {expected_start}")
        event = event_map.get(clip["sourceEvent"])
        if event is None:
            raise RuntimeError(f"capture event missing: {clip['sourceEvent']}")
        source_start = (event - recording_start).total_seconds() + float(clip.get("sourceOffsetSeconds", 0.0))
        duration = float(clip["duration"])
        if source_start < 0:
            raise RuntimeError(f"negative source offset for {clip['name']}")
        base = "scale=1920:1080:force_original_aspect_ratio=decrease,pad=1920:1080:(ow-iw)/2:(oh-ih)/2"
        if fmt == "9x16":
            crop_width = int(timeline.get("verticalCropWidth", 608))
            crop_x = int(clip.get("cropX", 0))
            crop_x = max(0, min(1920 - crop_width, crop_x))
            base += f",crop={crop_width}:1080:{crop_x}:0,scale=1080:1920:flags=lanczos"
        label_file = label_text_path(work, clip["label"], index)
        overlays = drawtext_chain(label_file, font, font_size, label_x, label_y)
        lower_third = clip.get("lowerThird")
        if fmt == "16x9" and lower_third:
            lower_file = work / f"lower-{index}.txt"
            lower_file.write_text(lower_third, encoding="utf-8")
            overlays += (
                ",drawbox=x=0:y=930:w=1920:h=150:color=0x071723:t=fill"
                f",drawtext=fontfile={font}:textfile={lower_file}:fontcolor=white:fontsize=58:x=64:y=984"
            )
        elif fmt == "9x16" and clip.get("verticalLowerThirdBar"):
            # Textless bottom bar hides the stale preset status line; editorial text stays in the
            # top safe area, away from mobile Shorts controls.
            overlays += ",drawbox=x=0:y=1640:w=1080:h=280:color=0x071723:t=fill"
        filter_chain = (
            base
            + f",fps=30,tpad=stop_mode=clone:stop_duration={duration + 0.5:.3f}"
            + "," + overlays
            + ",format=yuv420p"
        )
        segment = work / f"{fmt}-{index:02d}-{clip['name']}.mp4"
        run([
            "ffmpeg", "-y", "-v", "error",
            "-ss", f"{source_start:.3f}", "-i", str(raw),
            "-t", f"{duration:.3f}", "-vf", filter_chain, "-an",
            "-c:v", "libx264", "-preset", "medium", "-crf", "18", "-r", "30", "-pix_fmt", "yuv420p",
            "-movflags", "+faststart", str(segment),
        ])
        segments.append(segment)
        decisions.append({
            "name": clip["name"], "sourceEvent": clip["sourceEvent"],
            "sourceStartSeconds": round(source_start, 3), "durationSeconds": duration,
            "targetStartSeconds": clip["targetStart"], "label": clip["label"],
            "verticalCropX": clip.get("cropX") if fmt == "9x16" else None,
        })
        expected_start += duration

    if abs(expected_start - float(end_card["targetStart"])) > 0.001:
        raise RuntimeError(f"{fmt} clips end at {expected_start}, end card starts at {end_card['targetStart']}")
    image = Path(end_card["image16" if fmt == "16x9" else "image9"])
    if not image.exists():
        raise RuntimeError(f"end card image not found: {image}")
    end_duration = float(end_card["duration"])
    end_segment = work / f"{fmt}-endcard.mp4"
    run([
        "ffmpeg", "-y", "-v", "error", "-loop", "1", "-t", f"{end_duration:.3f}", "-i", str(image),
        "-vf", f"scale={width}:{height}:flags=lanczos,fps=30,format=yuv420p", "-an",
        "-c:v", "libx264", "-preset", "medium", "-crf", "18", "-r", "30", "-pix_fmt", "yuv420p",
        "-movflags", "+faststart", str(end_segment),
    ])
    segments.append(end_segment)
    decisions.append({
        "name": "endcard", "sourceEvent": None, "targetStartSeconds": end_card["targetStart"],
        "durationSeconds": end_duration, "image": image.name,
    })
    expected_start += end_duration
    if abs(expected_start - out_duration) > 0.001:
        raise RuntimeError(f"{fmt} timeline total {expected_start} != {out_duration}")

    concat_list = work / f"{fmt}-concat.txt"
    concat_list.write_text("".join(f"file '{s.as_posix()}'\n" for s in segments), encoding="utf-8")
    video_only = work / f"{fmt}-video-only.mp4"
    run(["ffmpeg", "-y", "-v", "error", "-f", "concat", "-safe", "0", "-i", str(concat_list), "-c", "copy", str(video_only)])
    return {"videoOnly": video_only, "decisions": decisions}


def build_voiceover(timeline: dict, work: Path, duration: float) -> tuple[Path, list[dict]]:
    voiceover = timeline["voiceover"]
    inputs: list[str] = []
    filters: list[str] = []
    labels: list[str] = []
    entries: list[dict] = []
    for index, item in enumerate(voiceover):
        path = Path(item["file"])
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
            "file": path.as_posix(), "sha256": sha256(path), "startSeconds": start,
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
        "-ar", "48000", "-ac", "2", "-t", f"{duration:.3f}", "-movflags", "+faststart", str(output),
    ])


def black_intervals(path: Path) -> list[dict]:
    out = subprocess.run([
        "ffmpeg", "-hide_banner", "-i", str(path), "-vf", "blackdetect=d=0.4:pix_th=0.10", "-an", "-f", "null", "-"
    ], text=True, capture_output=True).stderr
    intervals = []
    for match in re.finditer(r"black_start:(?P<s>[\d.]+) black_end:(?P<e>[\d.]+)", out):
        intervals.append({"start": float(match.group("s")), "end": float(match.group("e"))})
    return intervals


def make_thumbnail(raw: Path, reference_offset: float, output: Path, font: Path) -> None:
    title = output.with_suffix(".title.txt")
    title.write_text("ONE AI INSTRUCTION. THREE WINDOWS APPS.", encoding="utf-8")
    run([
        "ffmpeg", "-y", "-v", "error", "-ss", f"{max(0.0, reference_offset):.3f}", "-i", str(raw), "-frames:v", "1",
        "-vf", (
            "scale=1280:720:force_original_aspect_ratio=decrease,pad=1280:720:(ow-iw)/2:(oh-ih)/2,"
            "drawbox=x=0:y=540:w=1280:h=180:color=0x071723@0.88:t=fill,"
            f"drawtext=fontfile={font}:textfile={title}:fontcolor=white:fontsize=44:x=48:y=590"
        ),
        str(output),
    ])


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
        help="owner approval status recorded in the manifest (AC-08)",
    )
    parser.add_argument("--approval-date", default="", help="optional approval date recorded in the manifest")
    args = parser.parse_args()

    if not shutil.which("ffmpeg") or not shutil.which("ffprobe"):
        raise RuntimeError("ffmpeg and ffprobe must be on PATH")
    capture = json.loads(Path(args.capture).read_text(encoding="utf-8"))
    events = json.loads(Path(args.events or capture["eventsFile"]).read_text(encoding="utf-8"))
    raw = Path(args.raw or capture["rawRecording"])
    timeline = json.loads(Path(args.timeline).read_text(encoding="utf-8"))
    output_dir = Path(args.output_dir)
    output_dir.mkdir(parents=True, exist_ok=True)
    duration = float(timeline["durationSeconds"])

    if str(capture.get("scenario", "")) != timeline["scenario"]:
        raise RuntimeError(f"capture scenario {capture.get('scenario')} != required {timeline['scenario']}")
    if capture.get("usedModel") is not True or capture.get("planner") != "cloud-plan":
        raise RuntimeError("live-LLM gate failed: capture is not cloud-plan with usedModel=true")
    selected = capture.get("selectedApps") or events.get("selectedApps") or []
    if "sample.chart.webview2" not in selected or "sample.chart" in selected:
        raise RuntimeError(f"live-LLM short must use Watchlist + Risk + sample.chart.webview2; got {selected}")
    plan_preview = events.get("planPreview") or ""
    for required in ("planner=cloud-plan", "usedModel=True", "validation=PASS", "app=sample.chart.webview2"):
        if required not in plan_preview:
            raise RuntimeError(f"plan preview missing '{required}' (live WebView2 plan gate failed)")
    if "usedModel=False" in plan_preview or "deterministic-grammar" in plan_preview:
        raise RuntimeError("plan preview reports a deterministic fallback; refusing short video")
    if "authorization=PASS" not in plan_preview or "execution=success" not in plan_preview:
        raise RuntimeError("plan preview lacks successful authorization/execution evidence")
    event_names = {item.get("name") for item in events.get("events", [])}
    if "run-click" not in event_names:
        raise RuntimeError("capture lacks an observed Run Instruction click event")
    runtime_states = events.get("runtimeStates") or []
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
    timeline = str(events.get("stageTimeline") or "")
    rows = []
    for line in timeline.splitlines():
        parts = [part.strip() for part in line.split("|")]
        if len(parts) >= 4 and parts[0].isdigit():
            rows.append({"seq": int(parts[0]), "stage": parts[2], "outcome": parts[3], "raw": line})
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
        raise RuntimeError(f"stage timeline does not prove ordered validation/authorization before execution: {timeline}")
    if not re.search(r"run=run-[0-9a-f]+", timeline):
        raise RuntimeError("stage timeline is missing a run id")
    if not events.get("stageRunId"):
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

    event_map = {item["name"]: parse_time(item["timestampUtc"]) for item in events.get("events", [])}
    recording_start = parse_time(capture["recordingStartedUtc"])
    for required_event in {c["sourceEvent"] for key in ("clips", "verticalClips") for c in timeline[key]}:
        if required_event not in event_map:
            raise RuntimeError(f"required event missing from capture: {required_event}")

    raw_duration = float(subprocess.check_output([
        "ffprobe", "-v", "error", "-show_entries", "format=duration", "-of", "default=nw=1:nk=1", str(raw)
    ], text=True).strip())

    work_root = Path(args.work_dir) if args.work_dir else Path(tempfile.mkdtemp(prefix="aether-short25-"))
    work_root.mkdir(parents=True, exist_ok=True)
    landscape = output_dir / "AetherWorkspace_Demo_25s_16x9.mp4"
    vertical = output_dir / "AetherWorkspace_Demo_25s_9x16.mp4"

    # Build both independently cropped media. The audio is shared because it is the same master VO.
    voice_root = work_root / "voice"
    voice_root.mkdir(exist_ok=True)
    voice, voice_entries = build_voiceover(timeline, voice_root, duration)

    built = {}
    for fmt, clips_key, output in (
        ("16x9", "clips", landscape),
        ("9x16", "verticalClips", vertical),
    ):
        fmt_work = work_root / fmt
        fmt_work.mkdir(exist_ok=True)
        part = build_video_format(
            fmt=fmt, clips=timeline[clips_key], end_card=timeline["endCard"], raw=raw,
            recording_start=recording_start, event_map=event_map, out_duration=duration,
            timeline=timeline, work=fmt_work, output=output,
        )
        mux(part["videoOnly"], voice, output, duration)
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
        built[fmt] = {"info": info, "decisions": part["decisions"]}

    # Thumbnails: landscape from the apps-visible beat, vertical from the approved vertical master.
    apps_offset = (event_map["apps-visible"] - recording_start).total_seconds()
    thumbnail16 = output_dir / "thumbnail-16x9.png"
    make_thumbnail(raw, apps_offset + 1.7, thumbnail16, Path(timeline["fontBold"]))
    thumbnail9 = output_dir / "thumbnail-9x16.png"
    run(["ffmpeg", "-y", "-v", "error", "-ss", "14.5", "-i", str(vertical), "-frames:v", "1", str(thumbnail9)])

    # EN.srt from the same voiceover timings (not burned into video).
    srt_lines: list[str] = []
    for index, entry in enumerate(voice_entries, 1):
        srt_lines += [str(index), f"{srt_time(entry['startSeconds'])} --> {srt_time(entry['endSeconds'])}", entry["text"], ""]
    srt_path = output_dir / "EN.srt"
    srt_path.write_text("\n".join(srt_lines), encoding="utf-8")

    manifest = {
        "schemaVersion": "1.0",
        "kind": "aetherworkspace-25s-live-demo-manifest",
        "generatedAtUtc": datetime.now(timezone.utc).isoformat().replace("+00:00", "Z"),
        "scenario": timeline["scenario"],
        "capture": {
            "approvedSha": capture.get("approvedSha"),
            "runId": capture.get("runId"),
            "capturedAtUtc": capture.get("capturedAtUtc"),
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
            "rawSha256": capture.get("rawSha256"),
            "rawDurationSeconds": round(raw_duration, 3),
            "instruction": events.get("instruction"),
            "planPreview": plan_preview,
            "stageRunId": events.get("stageRunId"),
            "stageTimeline": timeline,
            "runtimeStates": runtime_states,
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
        },
        "outputs": {
            "landscape": {"file": landscape.name, "sha256": built["16x9"]["info"]["sha256"], "bytes": landscape.stat().st_size, "probe": built["16x9"]["info"]},
            "vertical": {"file": vertical.name, "sha256": built["9x16"]["info"]["sha256"], "bytes": vertical.stat().st_size, "probe": built["9x16"]["info"]},
            "thumbnail16x9": {"file": thumbnail16.name, "sha256": sha256(thumbnail16), "bytes": thumbnail16.stat().st_size},
            "thumbnail9x16": {"file": thumbnail9.name, "sha256": sha256(thumbnail9), "bytes": thumbnail9.stat().st_size},
            "srt": {"file": srt_path.name, "sha256": sha256(srt_path), "bytes": srt_path.stat().st_size},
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
            "ownerApproval": args.approval,
        },
        "approval": {
            "status": args.approval,
            "recordedDateUtc": args.approval_date or None,
            "scope": {
                "landscape": args.approval in {"approved-both", "approved-landscape"},
                "vertical": args.approval in {"approved-both", "approved-vertical"},
            },
            "owner": "project owner (SergeyGer)",
            "channel": "explicit in-session approval for GitHub Quick Demo and publication metadata",
        },
    }
    manifest_path = output_dir / "AetherWorkspace_Demo_25s_manifest.json"
    manifest_path.write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({
        "landscape": str(landscape), "vertical": str(vertical),
        "thumbnail16x9": str(thumbnail16), "thumbnail9x16": str(thumbnail9),
        "srt": str(srt_path), "manifest": str(manifest_path),
        "landscapeSha256": built["16x9"]["info"]["sha256"], "verticalSha256": built["9x16"]["info"]["sha256"],
        "durationSeconds": duration,
    }, indent=2))
    return 0


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except Exception as exc:
        print(f"SHORT VIDEO BUILD FAILED: {exc}", file=sys.stderr)
        raise SystemExit(1)
