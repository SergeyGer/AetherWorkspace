#!/usr/bin/env python3
"""Fail CI when public documentation is non-English, contains office documents or private infra.

This is a lightweight policy guard, not a secret/PII scanner. It deliberately checks tracked text
files and the most common private-infrastructure identifiers; reviewers still own the final call.
"""
from __future__ import annotations

import hashlib
import re
import subprocess
import sys
from pathlib import Path

OFFICE_SUFFIXES = {".docx", ".doc"}
# Private identifiers are compared by SHA-256 so the public guard does not itself repeat
# infrastructure names in the repository. Token n-grams (1-3 words) cover hyphenated and spaced
# forms such as the reference desktop's name and the planning-host phrase.
PRIVATE_TERM_HASHES = frozenset(
    {
        "294aa8d75483b8331e3ba6a7f24aea15202747f36de65197e7bc6194880b2558",
        "a7db0d66f380815c6525415e007983b1ea53535caa1928cb3016264d616fbf84",
        "37696761bb240ab242fe4547c904155429863983d2ce8aaf82c91ed64fb8db34",
        "cfe062be1bbee227d288296c3e8c07367716a6e3da5ffffbcdb9304457e3ef3f",
        "6f7ac1823da81d2e52d1a1549ee69c85bbf8bb56d06682849e7c09da2785ce3b",
    }
)
WORD = re.compile(r"[a-z0-9]+")


def contains_private_term(line: str) -> bool:
    tokens = WORD.findall(line.lower())
    for width in (1, 2, 3):
        for index in range(len(tokens) - width + 1):
            phrase = " ".join(tokens[index:index + width])
            if hashlib.sha256(phrase.encode("ascii")).hexdigest() in PRIVATE_TERM_HASHES:
                return True
    return False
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
            if contains_private_term(line):
                problems.append(f"{where}: private infrastructure identifier")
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
