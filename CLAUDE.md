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

**Status**: v1.0.0 shipped 2026-10-11 (public release; winget PR #492552 pending).
**v2.0.0** (native C# / .NET 10 + WinUI 3 + Win2D rewrite) is **implemented** on `main` as of
2026-12-26 and awaiting build/test once Brian opens testing. Legacy `gladius.py` remains in place
until v2 passes live acceptance. Current distribution and test status live in ROADMAP.md.

## Stack & layout

- **v2 (active)**: C# (.NET 10, `net10.0-windows10.0.22621.0`) + **WinUI 3** (Windows App SDK,
  unpackaged `WindowsPackageType=None`) + **Win2D** + **CommunityToolkit.WinUI** + **H.NotifyIcon.WinUI**
  (all MIT). Solution: `Gladius.sln` → `src/Gladius.Core` (pure logic), `src/Gladius` (WinUI 3 app,
  Win2D gallery & `WorkerW` desktop transitions, Fluent Settings, Tray), `tests/Gladius.Tests` (xUnit).
- User config lives at `%APPDATA%\Gladius\config.json` (auto-migrates v1 configs); 960 px thumbnail
  cache, transcode scratch, and rotating JSONL diagnostics live under `%LOCALAPPDATA%\Gladius\`.
- **Distribution**: `dotnet publish` + Inno Setup 6 (`packaging/gladius.iss`) around the unpackaged
  x64 build. Tag `v*` fires `.github/workflows/release.yml`. Runbook: `packaging/RELEASING.md`.
- **Tray & Hotkeys**: Resident single-instance tray app (`--minimized` on Windows startup) wakes
  the fullscreen gallery overlay in `< 30 ms` on `Alt+W` (and applies next wallpaper on `Alt+Shift+W`),
  with optional fullscreen/maximized app passthrough. Overlay uses `WS_EX_TOOLWINDOW` so komorebi
  never tiles it.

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
2. **MIT-clean native Windows stack.** All runtime dependencies (`WindowsAppSDK`, `Win2D`,
   `CommunityToolkit.WinUI`, `H.NotifyIcon.WinUI`) must stay MIT/permissive-compatible — no GPL
   UI toolkits. Any new dependency needs a DECISIONS.md entry first.
3. **No code reuse from hyprquickpaper or wallflip-gallery** — behavior parity and design lessons
   only; every line here is original.
4. **The wallpaper folder is read-only to Gladius.** Never write, move, or rename anything
   inside it.
5. **Registry writes are limited** to the fit-mode keys under `HKCU\Control Panel\Desktop`
   (`WallpaperStyle`, `TileWallpaper`) and the helper's `Gladius` value under
   `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, present only while the hotkey is on.
6. **"Done" means the live acceptance run passed** — the pre-release gate in ROADMAP.md,
   judged against the acceptance criteria and their results in DECISIONS.md, executed on
   the real machine, not just unit-level checks.
