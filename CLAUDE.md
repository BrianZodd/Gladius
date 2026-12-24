# Gladius — Project Memory

## Index
- [Pitch & status](#pitch--status) — what Gladius is, where the project stands
- [Stack & layout](#stack--layout) — languages, deps, where things live
- [Documentation system](#documentation-system) — the six-doc instance for this repo
- [Invariants](#invariants) — the non-negotiables checked before any plan

---

## Pitch & status

**Gladius** is a keyboard-driven wallpaper picker overlay for Windows — a faithful PySide6
port of [hyprquickpaper](https://github.com/iamsurjog/hyprquickpaper) (Linux/Wayland). Hotkey
→ fullscreen translucent overlay → horizontal strip of wallpaper thumbnails → vim-key scroll
→ pick → wallpaper set via Win32 → app exits. Free and open source (MIT); the repo
is public. Short build, then maintenance-only.

**Status**: v1 shipped 2026-08-20 — built, live-tested under komorebi, maintenance mode.
First public installer release: v1.0.0 on 2026-10-11, with the Selected Frame icon.
51 tests and CI installer lifecycle checks passed; winget PR #492552 is pending.
`gladius.py` + `test_gladius.py` and `test_packaging.py`. The planning scaffolds (`SPEC.md`,
`BLUEPRINT.md`, `RESEARCH-notes.md`) have self-destructed per their headers; their essence is
in ARCHIVE.md and DECISIONS.md. Current distribution status lives in ROADMAP.md.

## Stack & layout

- Python 3.12 + PySide6 (only dependency); single-file app `gladius.py`. Tests are stdlib
  `unittest` in `test_gladius.py` — `python -m unittest test_gladius -v`.
- User config auto-creates at `%APPDATA%\Gladius\config.json`; thumbnail cache and transcode
  scratch under `%LOCALAPPDATA%\Gladius\`. Nothing user-specific is committed.
- **Distribution**: `packaging/build.py` makes an Inno Setup installer around a PyInstaller
  *onedir* bundle (never onefile —
  it would unpack on every launch and kill the hotkey premise); tag `v*` fires
  `.github/workflows/release.yml`, which builds and releases one setup executable.
  winget submission is separate; Scoop is deferred. Dependency licenses and
  source locations are bundled by `packaging/collect_licenses.py`. Runbook:
  `packaging/RELEASING.md`.
- **Hotkey**: built in (default Alt+W). `gladius --background` is a helper that registers it
  and starts the picker as a separate process; it runs above the Qt imports in `gladius.py`
  and must never load Qt. No outside hotkey program is needed. Tiling window managers are
  kept away by the `Qt.Tool` window flag.

## Documentation system

This repo runs a six-doc system: CLAUDE.md
(this file, lean, always loaded) · ROADMAP.md (current focus + phases + pre-release gate) ·
ARCHIVE.md + DECISIONS.md (section-scoped) · AGENTS.md · README.md (public landing page).
Links are kept minimal in lieu of a `check-links` npm gate — this is a Python repo staying
free of Node tooling.

**Clear finished work.** When a piece ships, clear it from "Current focus" in the same commit: status here, why in DECISIONS.md, detail in ARCHIVE.md.

**Where v1's history lives**: design reference and build/measurement record → ARCHIVE.md
(2026-08-20 sections); why each call was made → DECISIONS.md. Read the section, not the file.

## Invariants

1. **Nothing machine-specific is committed.** User config lives in `%APPDATA%\Gladius\`,
   generated files in `%LOCALAPPDATA%\Gladius\`; the repo must work verbatim for a stranger.
2. **Single-file app, single runtime dependency.** `gladius.py` + stdlib + PySide6 is the
   whole application. Distribution scaffolding (`packaging/`, `.github/`, `bucket/`,
   PyInstaller in `requirements-dev.txt`) is build-time only and never ships inside the
   app. Any new file or dependency needs a DECISIONS.md entry first.
3. **No code reuse from hyprquickpaper** — it has no license file. Lessons and behavior
   parity only; every line here is original.
4. **The wallpaper folder is read-only to Gladius.** Never write, move, or rename anything
   inside it.
5. **Registry writes are limited** to the fit-mode keys under `HKCU\Control Panel\Desktop`
   (`WallpaperStyle`, `TileWallpaper`) and the helper's `Gladius` value under
   `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, present only while the hotkey is on.
6. **"Done" means the live acceptance run passed** — the pre-release gate in ROADMAP.md,
   judged against the acceptance criteria and their results in DECISIONS.md, executed on
   the real machine, not just unit-level checks.
