# Gladius — Decisions Log

The append-only ledger of *what changed and why* — project substance (product / schema / architecture / behavior) whose rationale isn't visible in the code. Methodology / how-we-work changes don't go here; they self-document in place, and the commit is their timeline.

> **Section-scoped.** To pull one entry, grep its dated header and read that slice — don't load the whole file. Entries are chronological.

## Index
- 2026-08-20 — Founding design calls (forge session)
- 2026-08-20 — v1 build session (spike verdicts, production hardening, live acceptance)
- 2026-08-20 — Scaffold retirement + release gated behind shakedown testing
- 2026-08-20 — Distribution: packaged exe, winget + Scoop, non-blocking update check
- 2026-10-11 — Red, black, and white Selected Frame icon
- 2026-10-11 — Windows setup installer and winget submission
- 2026-12-22 — Built-in global hotkey, no whkd needed
- 2026-12-26 — Gladius v2: Native C# (.NET 10) + WinUI 3 + Win2D rewrite & Envoy-inspired icon
- [2026-08-20 — Founding design calls (forge session)](#2026-08-20--founding-design-calls-forge-session)
- [2026-08-20 — v1 build session (spike verdicts, production hardening, live acceptance)](#2026-08-20--v1-build-session-spike-verdicts-production-hardening-live-acceptance)
- [2026-08-20 — Scaffold retirement + release gated behind shakedown testing](#2026-08-20--scaffold-retirement--release-gated-behind-shakedown-testing)
- [2026-08-20 — Distribution: packaged exe, winget + Scoop, non-blocking update check](#2026-08-20--distribution-packaged-exe-winget--scoop-non-blocking-update-check)
- [2026-10-11 — Red, black, and white Selected Frame icon](#2026-10-11--red-black-and-white-selected-frame-icon)
- [2026-10-11 — Windows setup installer and winget submission](#2026-10-11--windows-setup-installer-and-winget-submission)
- [2026-12-22 — Built-in global hotkey, no whkd needed](#2026-12-22--built-in-global-hotkey-no-whkd-needed)
- [2026-12-26 — Gladius v2: Native C# (.NET 10) + WinUI 3 + Win2D rewrite & Envoy-inspired icon](#2026-12-26--gladius-v2-native-c-net-10--winui-3--win2d-rewrite--envoy-inspired-icon)

---

## 2026-08-20 — Founding design calls (forge session)

Decisions from the nova-forge pass that shaped `SPEC.md`, with the trade-offs:

- **Horizontal strip, not a grid.** The original brief assumed hyprquickpaper was a grid;
  the source sweep showed it's a single sheared horizontal strip. Brian chose the faithful
  port over the (arguably more practical for 72 images) grid — fidelity to the original's
  identity is the product. Grid parks as a v2 candidate.
- **Select-only, no live preview.** Highlighting never touches the desktop; only
  Space/Enter sets. Avoids registry churn and restore-state logic; live preview parked v2.
- **In-overlay settings pane** (key `S`) rather than config-file-only or a separate window —
  one surface, keyboard-driven like everything else; writes through to config.json live.
- **No code reuse from the reference** — hyprquickpaper has no license file, so it's
  behavior-parity lessons only. Moot in practice (QML→Python rewrite) but binding (CLAUDE.md
  invariant 3).
- **Config in `%APPDATA%`, not the repo** — diverges from the original (config beside the
  QML). Required by the public-FOSS goal: the repo carries no user paths; first run
  self-creates defaults, resolving Pictures via `SHGetKnownFolderPath` because Brian's
  machines redirect user folders away from `%USERPROFILE%`.
- **Thumb cache keyed by `sha1(path|mtime|size)`**, recursive scan — deliberately breaks
  parity to fix three documented upstream bugs (stale thumbs, blank first run, basename
  collisions across subfolders).
- **komorebi strategy: `Qt.Tool` window flag primary**, `applications.json` float rule only
  as tested fallback — self-contained beats config-editing another tool; the live test
  decides, outcome to be logged here.
- **No DESIGN.md** — the design identity is "faithful reproduction of the original strip,"
  and the parity detail it would hold now lives in ARCHIVE.md's v1 design reference; a
  seventh doc would be scaffolding for its own sake.

## 2026-08-20 — v1 build session (spike verdicts, production hardening, live acceptance)

### Runtime spike verdicts (Stage R — full method and measurements in ARCHIVE.md)

- **Acrylic = `SetWindowCompositionAttribute` (`ACCENT_ENABLE_ACRYLICBLURBEHIND`).** The
  documented Win11 `DWMWA_SYSTEMBACKDROP_TYPE` returns `S_OK` but paints a flat opaque grey
  panel on a frameless layered window — worse than the dim fallback — so the undocumented
  API wins on merit. Judged by measuring high-frequency image energy, not by return codes,
  precisely because the losing call *reports success*. Qt's `WA_TranslucentBackground`
  stays on. Tint lightened from the planned `0x99000000` to `0x30000000`, which was
  otherwise dark enough to hide the very blur it enables.
- **komorebi = `Qt.Tool` alone.** It yields `WS_EX_TOOLWINDOW`, which komorebi's window
  filter skips: geometry untouched, no retiling of other windows, focus taken and returned.
  The planned `applications.json` float-rule fallback is therefore *not* shipped — Gladius
  stays self-contained and edits no other tool's config.

### Production-compatibility hardening (added on request, mid-build)

Gladius is meant to be downloaded by strangers on hardware and Windows setups nothing like
the machine it was written on (heavily customised shells, Windhawk/StartAllBack, any DPI,
any locale). The build therefore added a hardening pass beyond the blueprint's feature
scope. Each item is a failure that would have been invisible here and fatal elsewhere:

- **Thumbnail height tracks the display** (60% of the tallest screen's device pixels,
  floor 500, ceiling 1600) and is **folded into the cache key**. A fixed 500px thumbnail
  upscales visibly on a 4K or high-DPI panel; keying by height means a different display
  gets its own entries rather than silently reusing thumbnails that are too small.
- **The config is treated as hostile input.** It is a hand-editable file driving an app
  launched by a hotkey with no console, so a bad value must degrade to a default rather
  than look like a broken hotkey. Every field is coerced (`"9"` → 9, `"off"` → False),
  ranges clamped, `fit_mode`/`backdrop` validated against their vocabularies, and
  `border_color` validated with Qt — which accepts any colour Qt can parse, so a custom
  value the settings pane never produces survives untouched.
- **Failures are visible.** Under `pythonw` there is no stderr anyone reads, so "no images
  found" now shows a dialog naming the folder *and* the config path to fix it. `--random`
  deliberately does **not** dialog: it may run unattended from a logon scheduled task,
  where a modal box would block forever.
- **`%APPDATA%`/`%LOCALAPPDATA%` are not assumed to exist** (fallback under `~/AppData`),
  known-folder resolution falls back instead of raising, and an unwritable cache directory
  degrades to placeholder tiles.
- **A restricted registry costs the fit mode, not the wallpaper**: `_apply_fit_mode`
  reports failure and the image is still set.
- **Paint-path geometry is guarded** so absurd window sizes cannot divide by zero — checked
  from 1×1 up to 3840×2160, plus ultrawide and netbook layouts.

### The wallpaper path handed to Windows is always resolved (found during acceptance)

`SystemParametersInfoW` does not read the image — Explorer does, from outside the calling
process. So the path must be real *outside* whatever sandbox Gladius happens to run in.
Under MSIX filesystem redirection (**Microsoft Store Python**, or any packaged host), a file
written to `%LOCALAPPDATA%` physically lands in a package-private store; the literal path
then resolves to nothing for Explorer. The call still returns success and the desktop
silently keeps the old wallpaper — a failure with no error anywhere.

This was caught because the build ran inside exactly such a container. Proof: identical PNG
bytes at two locations — the one under `%LOCALAPPDATA%` was ignored by Windows, the one
under a plain path was consumed; passing the *resolved* path made the redirected one work
too. `_spi_set` therefore resolves every path it hands to Windows. This only ever affects
the transcode output (webp/avif/gif and retry cases); direct-format sets were already
resolved. Cost: one `Path.resolve()`. Benefit: animated/exotic formats work for Store-Python
users instead of failing silently.

### Live acceptance outcome (2026-08-20)

The eight acceptance criteria ran as a mix of machine-driven checks and one live human
check. Each criterion is restated below with what its result actually rests on:

| Criterion | Result | Verified by |
|---|---|---|
| 1. Hotkey summons the overlay; komorebi does not fight it | PASS | **Live**, under running komorebi with the real `alt + w` binding |
| 1. Warm launch ≲1.5 s | PASS (0.30 s) | Timed from process start to window visible |
| 2. Cold run streams thumbnails behind placeholders; warm run instant | PASS | Cold run generated all 72 thumbnails with placeholders painting first |
| 3. Every key + wheel/drag/click per the key table (now in README.md) | PASS | Synthetic Qt events against the real `Overlay` (22 assertions) |
| 4. `.jpg` / `.png` / `.jfif` direct, `.webp` via transcode, fit mode respected | PASS | Registry values asserted per mode; Windows' own `TranscodedImageCache` confirms it consumed each source |
| 5. `--random` sets a wallpaper with no window | PASS | Exit 0, wallpaper changed, picked from a subfolder |
| 6. Settings rows apply live and survive restart | PASS | All six rows cycled, applied, and re-read from `config.json` (22 assertions) |
| 7. Double launch → one overlay | PASS | Second process exits 0; exactly one window remains |
| 8. Esc leaves the desktop untouched | PASS | Real process closed by a posted `WM_KEYDOWN`; wallpaper byte-identical after |

**On the split:** the keyboard/mouse and settings criteria were driven by posting events to
the real widgets rather than by a person pressing keys. That is stronger than a manual pass
for coverage and repeatability (every key, every row, every clamp — re-runnable), and weaker
in exactly one respect: it does not prove the *host* delivers those keystrokes to the
window. That gap is closed by the live check — the overlay took and returned focus under
komorebi, and `Esc` delivered as a real window message ended the process. Brian's
by-feel pass over navigation and picking is still worth doing and is not blocking.

**komorebi verdict, confirmed with the real app**: `Qt.Tool` alone is sufficient. No
`applications.json` rule, no manual ex-style set. Gladius edits no other tool's config.

---

## 2026-08-20 — Scaffold retirement + release gated behind shakedown testing

**The three planning scaffolds are gone from the tree.** `SPEC.md`, `BLUEPRINT.md` and
`RESEARCH-notes.md` each carried a `DELETE WHEN` header; all three conditions were met once
v1 shipped and live acceptance passed, so they were distilled and deleted rather than left
to rot into a second, drifting source of truth beside the six permanent docs.

Where each part landed, verified by grep before the deletion was allowed to stand:

| From the scaffolds | Now lives in |
|---|---|
| Parity table, layout maths, non-goals | ARCHIVE.md — v1 design reference |
| Build staging, R1/R2 spike method + measurements | ARCHIVE.md — v1 build record |
| Spike *verdicts* and why each API won | this file — Runtime spike verdicts |
| The eight acceptance criteria + what each result rests on | this file — Live acceptance outcome |
| Win32 constants (`ACCENT_*`, `WCA_*`, the acrylic tint) | `gladius.py` — named constants |
| Keys, config reference, integration guide | README.md |
| Everything, verbatim | git history |

The one judgement call worth recording: the acrylic tint deviation (`0x99000000` → the
measured `0x30000000`) was deliberately kept in *this* file rather than only as a code
comment, because the value looks arbitrary and a future reader would otherwise be tempted
to "correct" it back to the planned constant — which renders the blur invisible.

**Public release is gated behind real-world testing** (Brian's call). v1 is functionally
complete and the pre-release gate is largely satisfied, but a scripted acceptance run
cannot judge how the thing *feels* in daily use, and a wallpaper picker is almost entirely
feel. A new Shakedown phase sits between acceptance and release; the repo stays private
until it clears. The trade-off accepted: a finished v1 sits unpublished for a while, in
exchange for not shipping annoyances that only surface after the hundredth `alt + w`.

**Deferred to the release push, not done now**: git history still contains `SPEC.md` and
`BLUEPRINT.md` with 12 machine-path references. The working tree is clean, so this blocks
nothing until the repo actually goes public — at which point history needs a targeted
rewrite (strip those two files from all commits, keeping the stage-by-stage story) or a
squash. Recorded here so it cannot be forgotten at the moment it starts to matter.

---

## 2026-08-20 — Distribution: packaged exe, winget + Scoop, non-blocking update check

Gladius had no answer to "how do I install this?" beyond cloning a repo and having
Python. This adds the whole path from hearing about it to having it updated.

### The artifact is decided by the product's own premise

Ship a **zipped PyInstaller onedir bundle**, never onefile. Onefile unpacks the entire
bundle to a temp folder on *every* launch — seconds, at PySide6's size — which would
destroy the one thing Gladius is for. Measured here: onedir starts in **0.26 s**, actually
*faster* than running `gladius.py` directly (0.33 s), against the 1.5 s budget. The 46 MB
zip is the price of bundling Qt, and it buys an install that needs neither Python nor
admin rights.

That single artifact happens to fit every channel, which is why there is one build and not
three: winget takes it as `zip` + `NestedInstallerType: portable`, Scoop unpacks it with a
`bin` shim, and a manual download is just unzip-and-run.

### winget + Scoop, and UniGetUI comes free

UniGetUI is a front-end over winget, Scoop, Chocolatey and others — supporting the first
two means it appears there with no extra packaging, which was the actual request.
Chocolatey is deliberately skipped for now: it needs an account and a moderation queue per
version, which is a poor fit for a v1 still in shakedown. The Scoop bucket lives in this
repo under `bucket/` rather than a second repo, so there is one thing to make public.

winget is the only step gated on someone else — it is a PR against Microsoft's
`winget-pkgs`. The manifests validate clean locally (`winget validate` → *Manifest
validation succeeded*), so that PR is prepared, not pending discovery.

### The update check never touches the launch path

The overlay reads a small cached JSON file and nothing else; the network request runs on
the thread pool *after* the window is visible, at most once a day, so it can only ever
affect the following launch. A modal "update available" dialog in front of a 3-second
overlay would be exactly the papercut worth filing a bug about, so the signal is one quiet
line in the footer naming the right command for how that copy was installed (detected from
the executable path: Scoop, winget, or the releases page).

**Gladius never updates itself.** Replacing a running executable on Windows fights file
locks, and whichever package manager installed it already solves this correctly. Everything
fails closed — an unparseable tag loses every comparison rather than inventing an upgrade,
an unreachable GitHub leaves the cache untouched.

### New files and the single-file invariant

Invariant 2 governs the *application*, and it still holds: `gladius.py` is one file whose
only runtime dependency is PySide6. Everything added here is distribution scaffolding that
never ships inside the app — `packaging/` (build script, manifest renderer, runbook,
manifest templates), `.github/workflows/release.yml`, `bucket/`, and
`requirements-dev.txt` carrying PyInstaller as a build-time-only dependency. The invariant
text has been sharpened to say *runtime* dependency so this distinction is explicit rather
than assumed.

The manifests are templates with a placeholder hash, rendered by
`packaging/render_manifests.py`, because a version and hash only exist once an artifact is
published — and hand-editing four files is how a hash ends up matching three of them. CI
renders and commits the Scoop manifest itself using the hash of the artifact it just
uploaded, so the bucket cannot drift from what users actually download.

## 2026-10-11 — Red, black, and white Selected Frame icon

The approved icon uses a red selected wallpaper frame, white mountain and sun,
dark side tiles, and a black rounded backdrop. It preserves the overlay's slanted
carousel identity while adopting the requested red, black, and white palette.
`packaging/icon-source.png` retains the approved artwork as build-time source;
`packaging/make_icon.py` converts it into the committed multi-resolution Windows
icon. No runtime dependency is added.

## 2026-10-11 — Windows setup installer and winget submission

The first public release ships one Inno Setup installer rather than a portable
ZIP. It installs the existing fast-launch onedir bundle per user, adds a Start
menu shortcut and optional desktop shortcut, and registers an uninstaller.
Uninstall preserves wallpaper files and user configuration. The installer is
also the artifact submitted to winget; the portable Scoop channel is deferred.
`packaging/gladius.iss` and `test_packaging.py` are distribution-only additions.
Inno Setup is a build tool, not a runtime dependency. The installer is unsigned.

Keep MIT for Gladius's original implementation. Upstream has no license;
attribution does not grant permission to copy its code. Dependency notices and
matching source locations are included by `packaging/collect_licenses.py`.
Remove the unused GPL-only Qt virtual-keyboard plugin from the binary bundle.
Build-time DLL discovery uses a restricted Python/Windows search path to avoid
bundling incompatible native libraries from unrelated developer tools.

## 2026-12-22 — Built-in global hotkey, no whkd needed

Gladius relied on an outside hotkey program (whkd), which most people who install a public
app do not have. It now registers its own hotkey, default Alt+W, changeable in the settings
panel or with `--hotkey`. This reverses the v1 "no tray/daemon mode" non-goal in part.

- **A separate helper instead of a resident picker.** The picker still exits after each use.
  The helper is the same exe with `--background`, stopped before the Qt imports, so what stays
  resident is a bare Python process instead of all of Qt. The cost is that each press pays a
  normal cold start, the same as under whkd.
- **`RegisterHotKey`, not a keyboard hook.** It only ever sees its own combination and reports
  when another program already owns it.
- **No tray icon.** The settings panel already turns the hotkey on and off, and an icon would
  need Qt or hand-written shell code in the helper.
- **Ticked by default in the installer, and visible there.** Upgrades use `--hotkey default`,
  which keeps an earlier choice, including "off".
- **One new registry value**, the per-user startup entry, so invariant 5 was widened.

## 2026-12-26 — Gladius v2: Native C# (.NET 10) + WinUI 3 + Win2D rewrite & Envoy-inspired icon

Shakedown on Hammer surfaced core v1 UX gaps: left-aligned tiles when few wallpapers exist,
a dead-end config-file error on first run instead of a folder picker, no system tray presence,
no on-screen hints, and a desire for full Windows 11 Fluent UI settings plus WallFlip Gallery
parity (5 gallery layouts, 13 desktop-layer transitions, timed rotation, fullscreen hotkey
suppression, and multi-monitor awareness).

- **Stack pivot from Python + PySide6 to C# (.NET 10) + WinUI 3 + Win2D.** `PySide6-Fluent-Widgets`
  is GPLv3 (incompatible with Gladius's MIT license), and CPU-bound QPainter cannot drive 60fps
  4K `WorkerW` desktop-layer transitions smoothly. WinUI 3 delivers official Microsoft Fluent UI
  (Mica, Acrylic, `NavigationView`, `SettingsCard`), native `IDesktopWallpaper` COM + `WorkerW`
  desktop-layer attachment, `< 30 ms` warm overlay wake from the system tray, and a 100% MIT-clean
  dependency set (`Microsoft.WindowsAppSDK`, `Microsoft.Graphics.Win2D`,
  `CommunityToolkit.WinUI.Controls.SettingsControls`, `H.NotifyIcon.WinUI`).
- **Supersedes v1 Invariant 2 (single-file Python app).** Core logic lives in `src/Gladius.Core`
  (unit-testable via xUnit in `tests/Gladius.Tests`), UI and Win32/Win2D services live in
  `src/Gladius`. Legacy `gladius.py` remains untouched in the repo until v2 passes live testing.
- **No code reuse.** Features inspired by `hyprquickpaper` and `wallflip-gallery` are original C#.
- **Envoy-inspired v2 icon.** Generated via Nano Banana from Envoy's `gladius-showcase.webp` hero
  card (dark obsidian squircle, 3 sheared parallelogram wallpaper cards, glowing `#CD0000` crimson
  selected center frame) and compiled into multi-size `packaging/gladius.ico`.
