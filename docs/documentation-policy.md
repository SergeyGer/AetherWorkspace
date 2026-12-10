# Public documentation policy

This repository and its GitHub Wiki are public. Their documentation is **English-only** and must not
disclose private engineering infrastructure.

## Language

- README, `docs/**/*.md`, evidence/JSON, `.github/**`, `CONTRIBUTING.md`, `SECURITY.md`, `CHANGELOG.md`
  and Wiki pages are written in English.
- Do not add Russian (or other non-English) prose to public documentation. If a tool produces
  localized OS strings, normalize them before committing evidence (for example, `Microsoft Windows 11
  Pro` and `x64`).

## Internal source documents

- Word assignment/specification files (`.docx`) and their source packages are kept **only** in the
  private engineering repository on the internal server. They must never be committed to this public repository.
- Public markdown documents may describe requirements and decisions, but must not copy private input
  documents, hashes, filenames or attachments.
- `tools/docs/Check-PublicDocumentation.py` fails CI if an Office document is tracked or if public
  documentation contains non-English text.

## Private infrastructure

Do not publish private infrastructure identifiers, including:

- server hostnames, IP addresses and provider names;
- operator machine names, usernames, private paths or private endpoints;
- internal harness/system names used only by the engineering environment.

Use generic terms such as "Linux engineering host", "Windows 11 reference desktop", "operator
session" and sanitized evidence fields. Loopback endpoints (`127.0.0.1`), reserved documentation IP
ranges and the public GitHub repository URL are allowed.

## Evidence sanitation

Physical-test evidence must be sanitized before commit:

- OS captions/architecture in English (`Windows 11 Pro`, `x64`);
- machine name/user name replaced with generic labels;
- no screenshots, logs or bundles containing credentials, personal data or private infrastructure;
- raw media and private logs remain local.

`tools/docs/Check-PublicDocumentation.py` performs a lightweight scan of tracked text for Cyrillic,
Office files, known private identifiers and non-reserved IP addresses. It is not a substitute for
manual review or the secret/PII rules in `CONTRIBUTING.md` and `SECURITY.md`.
