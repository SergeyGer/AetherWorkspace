#!/usr/bin/env python3
"""Fail CI when public documentation is non-English, contains office documents or private infra.

This is a lightweight policy guard, not a secret/PII scanner. It deliberately checks tracked text
files and the most common private-infrastructure identifiers; reviewers still own the final call.
"""
from __future__ import annotations

import re
import subprocess
import sys
from pathlib import Path

OFFICE_SUFFIXES = {".docx", ".doc"}
PRIVATE_TERMS = (
    re.compile(r"\bhetzner\b", re.IGNORECASE),
    re.compile(r"\bdeepseek\s+harness\b", re.IGNORECASE),
    re.compile(r"\bnuc-mini\b", re.IGNORECASE),
    re.compile(r"\bvps\b", re.IGNORECASE),
)
ALLOWED_IPS = {
    "127.0.0.1",
    "0.0.0.0",
    "255.255.255.255",
}
ALLOWED_IP_PREFIXES = ("192.0.2.", "198.51.100.", "203.0.113.")
IPV4 = re.compile(
    r"(?<![\d.])(?:(?:25[0-5]|2[0-4]\d|1?\d?\d)\.){3}(?:25[0-5]|2[0-4]\d|1?\d?\d)(?![\d.])"
)
CYRILLIC = re.compile(r"[\u0400-\u04FF]")
PRIVATE_PATHS = (re.compile(r"/root/"), re.compile(r"[Cc]:\\Users\\"))
TEXT_SUFFIXES = {
    ".md", ".json", ".jsonl", ".yml", ".yaml", ".txt", ".ps1", ".sh", ".cs", ".xaml", ".xml",
    ".html", ".csv", ".ini", ".props", ".targets", ".gitignore",
}


def tracked_files() -> list[Path]:
    out = subprocess.check_output(["git", "ls-files", "-z"]).decode("utf-8")
    return [Path(f) for f in out.split("\0") if f]


def main() -> int:
    problems: list[str] = []
    for path in tracked_files():
        if path.suffix.lower() in OFFICE_SUFFIXES:
            problems.append(f"{path}: Office document must not be tracked in the public repository")
            continue

        if path.name == "_source":
            continue
        if path.suffix.lower() not in TEXT_SUFFIXES and path.name not in {"_Sidebar"}:
            continue
        try:
            raw = path.read_bytes()
        except OSError:
            continue
        if b"\x00" in raw:
            continue
        try:
            text = raw.decode("utf-8")
        except UnicodeDecodeError:
            problems.append(f"{path}: tracked documentation is not valid UTF-8")
            continue

        for line_no, line in enumerate(text.splitlines(), 1):
            where = f"{path}:{line_no}"
            if CYRILLIC.search(line):
                problems.append(f"{where}: non-English (Cyrillic) public documentation")
            for term in PRIVATE_TERMS:
                if term.search(line):
                    problems.append(f"{where}: private infrastructure identifier '{term.pattern}'")
            for path_pattern in PRIVATE_PATHS:
                if path_pattern.search(line):
                    problems.append(f"{where}: private filesystem path")
            for match in IPV4.finditer(line):
                ip = match.group(0)
                if ip in ALLOWED_IPS or ip.startswith(ALLOWED_IP_PREFIXES):
                    continue
                problems.append(f"{where}: non-reserved IPv4 address '{ip}'")

    if problems:
        print("PUBLIC DOCUMENTATION POLICY FAILED:", file=sys.stderr)
        for problem in problems:
            print(f" - {problem}", file=sys.stderr)
        return 1

    print("PUBLIC DOCUMENTATION POLICY PASS")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
