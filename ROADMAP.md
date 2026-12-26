# Gladius — Roadmap

## Index
- [Current focus](#current-focus) — session handoff: where we are, what's next
- [Mission & phases](#mission--phases) — the arc from plan to public release
- [Active to-dos](#active-to-dos) — loose items not yet in a phase
- [Pre-release gate](#pre-release-gate) — what must be true before the repo goes public
- [Release-day sequence](#release-day-sequence)

---

## Current focus

*(2026-12-26 — Gladius v2 live on Hammer; transition handoff polish parked for next session)*

- Gladius v2 (C# / .NET 10 + WinUI 3 + Win2D) is built, unit-tested (25/25 passing), installed
  via Inno Setup 6 (`Gladius-2.0.0-Setup.exe`), and running live on Hammer with the new
  Envoy-inspired icon, Fluent Settings (responsive + rewritten to `WritingStyle.md`), Welcome
  folder picker, system tray, in-app GitHub auto-updater, 5 GPU-blurred backdrops, 5 centered
  animated layouts, looping, `T` transition switcher, `M` / Settings per-monitor target selector,
  and global rotation hotkeys (`Ctrl+Alt+R` / `Ctrl+Alt+Shift+R`).
- **Exact next step**: Fix the Windows 11 24H2+ `WorkerW` desktop transition visual glitch in
  `src/Gladius/Services/DesktopTransitionService.cs` (currently shows a brief flash at start and
  a partial Windows fade after the transition finishes). Once transitions are seamless, retire
  legacy `gladius.py`, cut tag `v2.0.0`, and verify `.github/workflows/release.yml`.

### Testing queue

- [ ] Install `.NET 10 SDK` via `winget install Microsoft.DotNet.SDK.10`, restore packages, and
      confirm `dotnet build Gladius.sln -p:Platform=x64` and `dotnet test tests/Gladius.Tests` pass.
- [ ] First-run Welcome & Folder Picker: launch with empty/missing `wallpaper_path`, pick a folder
      via native `IFileOpenDialog`, verify `config.json` saves and gallery opens immediately.
- [ ] Centering & layouts: verify 1, 2, 3, and 20+ wallpapers are centered in Sheared Strip and
      Grid; cycle all 5 layouts (`ShearedStrip`, `Carousel`, `Depth`, `Fan`, `Grid`) with `Tab`
      / `Shift+Tab` and test `Random` mode.
- [ ] Input parity: verify `←/→`, `H/L`, `J/K`, `D/U`, `PgUp/PgDn`, `Home/End`, `Space/Enter`,
      `R`, `S`, `Esc`, mouse wheel, click-drag, and click-to-apply, plus subtle bottom hints.
- [ ] Desktop-layer transitions: verify all 13 GPU transitions + Native Fade on single &
      multi-monitor setups; confirm desktop icons stay above the transition with zero end flash.
- [ ] Tray, startup & fullscreen suppression: verify tray icon & menu, Run at startup, Start
      minimized, idle memory, and that `Alt+W` / `Alt+Shift+W` pass through in fullscreen apps.
- [ ] komorebi live acceptance: fullscreen overlay keeps exact geometry, never tiles, restores focus.
- [ ] Installer: `dotnet publish` + Inno Setup 6 (`packaging/gladius.iss`), test fresh install,
      upgrade over v1.0.0 (preserving `config.json`), and clean uninstall; then retire `gladius.py`.

*(2026-10-11 — first installer release)*

- Published [v1.0.0](https://github.com/BrianZodd/Gladius/releases/tag/v1.0.0)
  with one Inno Setup installer, built by GitHub Actions at `6543b71`.
- Approved red, black, and white Selected Frame icon is embedded in the app.
- MIT retained for the original implementation; dependency license texts and
  corresponding source locations included in the installer.
- 51 tests pass. CI build and installer lifecycle checks passed; the downloaded
  CI installer also passed local install, reinstall, Start menu targeting,
  uninstall, and existing-config preservation checks.
- winget: the first submission (#450448) passed every validation stage but was
  closed 2026-11-09 as "Stale CLA". Resubmitted 2026-11-29 with identical
  manifests as [#492552](https://github.com/microsoft/winget-pkgs/pull/492552)
  (fork branch `gladius-1.0.0`; deleted once merged or closed).
  CLA signed 2026-11-29 (`license/cla` passing). As of 2026-12-01 all ten validation
  stages pass (`Validation-Completed`, `Azure-Pipeline-Passed`); waiting on moderator
  approval. No package availability claim until acceptance.
  Local winget installation was not exercised (LocalManifestFiles disabled).
- The repository is public; the earlier private-repository status below is historical.

### Previous build checkpoint

*(2026-08-20 — v1 build session)*

- **Done this session**: all blueprint stages executed — `gladius.py` built bottom-up
  (config → scan/cache → Win32 setter → CLI → strip → overlay → settings pane), live
  acceptance passed under running komorebi, MIT `LICENSE` added and `README.md` completed
  for a stranger, planning scaffolds distilled into ARCHIVE.md / DECISIONS.md and deleted.
  Then the **whole distribution path**: `__version__` + a non-blocking update check (47
  tests green), a PyInstaller onedir build measured at 0.26 s startup, winget + Scoop
  manifests (winget-validated), and a tag-driven release workflow.
- **Next step**: **shakedown testing** — live with the app under the real `alt + w` binding
  and shake out what a scripted acceptance run cannot reach (feel of the scrolling, odd
  wallpapers, day-to-day annoyances). Public release is explicitly gated behind this; the
  pre-release gate below comes after, not before.
- **Open / needs user**: nothing blocking. Deferred until the public push is actually on
  the table: `SPEC.md` and `BLUEPRINT.md` are gone from the tree but survive in git
  history carrying machine paths (12 hits, confined to those two files), so history wants
  a squash or rewrite before the repo is flipped public.
- **Gotchas**: whkd reads its config at startup only (restart after editing whkdrc);
  wallpapers live in **subfolders** (the scan is recursive by design); MSIX-packaged
  Python hosts redirect `%LOCALAPPDATA%` writes, so the wallpaper path is resolved to a
  real location before it reaches `SystemParametersInfoW`.
- **Git**: `main`, pushed to `origin` = **github.com/BrianZodd/Gladius (private)**. Release
  workflow proven green via `workflow_dispatch`; no tag cut yet.
- **Blueprint**: complete — stages 0–9 all shipped. (Stage R verdicts: acrylic = WCA
  attempt B; komorebi = `Qt.Tool` alone passes — method and measurements in ARCHIVE.md.)

## Mission & phases

Ship a polished, faithful Windows port of hyprquickpaper, then keep it healthy.

1. **Plan** — forge spec, scaffold docs, write blueprint. ✅ 2026-08-20
2. **Build v1** — `gladius.py` per spec: config, cache, settings pane, `--random`,
   whkd + komorebi integration. ✅ 2026-08-20
3. **Live acceptance** — acceptance checklist on the real machine; komorebi outcome logged
   in DECISIONS.md. ✅ 2026-08-20
4. **Shakedown** — real-world use on the daily driver; fix what only living with it reveals.
   *(current phase — gates release, added 2026-08-20)*
5. **Public release** — pre-release gate below (incl. history rewrite), repo → public.
6. **Maintenance** — bug fixes only; feature ideas park in Active to-dos.

## Active to-dos

- *(v2 candidates, not commitments)*: live wallpaper preview while scrolling (debounced,
  Esc-restore) · per-monitor wallpapers via `IDesktopWallpaper` COM · grid layout mode ·
  fade transition on set.

- **Live-wallpaper engine compatibility** *(post-v1, wanted — raised 2026-08-20)*. Let
  Gladius browse and set wallpapers belonging to the animated-wallpaper apps people already
  run, instead of only static image files:
  - **Lively Wallpaper** (open source) — has a CLI (`Lively.exe`/`livelycu`) for setting a
    wallpaper and a per-wallpaper library folder with metadata; the most tractable first
    target.
  - **Wallpaper Engine** (Steam, paid, by far the largest install base) — controllable via
    its command-line interface (`wallpaper32.exe -control openWallpaper -file …`), with a
    Steam Workshop content folder to enumerate.
  - **Sucrose Wallpaper Engine** (open source) — same shape: local library + control surface.
  - Shape of the work: detect which engines are installed, enumerate each library, show
    their entries in the same strip (preview image per entry), and delegate the *set* to
    that engine rather than to `SystemParametersInfoW`. Note the existing
    `on_select_command` config key already covers the crude version of this for a single
    engine — the feature is really auto-detection plus mixed-source browsing.
  - Design question to settle first: one merged strip of everything, or a source filter/
    toggle? Affects the footer, the counter, and the config schema.

## Pre-release gate

Before flipping the repo public:

Boxes stay unticked for a deliberate human pass; the note under each records what was
already verified, so the pass is a confirmation rather than a re-investigation.

- [ ] All acceptance criteria passed live (komorebi running, real hotkey).
      → *Done 2026-08-20 — outcome logged in DECISIONS.md, evidence kept in ARCHIVE.md
      (0.30 s warm launch, format matrix confirmed against `TranscodedImageCache`).*
- [ ] `LICENSE` (MIT) present; README complete for a stranger (install, keys, config
      reference, whkd/komorebi guide, hyprquickpaper credit).
      → *Done — README's config table checked key-by-key against `Config` in `gladius.py`.*
- [ ] Grep-audit: no **machine-specific** data in tracked files **or git history**.
      → *Two different things, worth not confusing:*
      *(a) **Publisher identity is intended to be public** — `BrianZodd` and `Brian Gomez`
      now appear on purpose in `LICENSE`, the winget manifests, the version resource and
      every install URL. A published package has an author; these are not leaks.*
      *(b) **Machine paths must be zero** — in the tracked tree AND every commit.*
      → *Done 2026-10-02 — history rewritten with `git filter-repo --replace-text` (machine
      paths replaced by placeholders in every commit), repo recreated so no pre-rewrite SHA
      is reachable; gitleaks + the known-secret pass clean over full history.*
- [ ] Temporary scaffolds distilled and deleted.
      → *Done — removed in `stage 9`; their essence lives in ARCHIVE.md / DECISIONS.md.*
- [ ] A fresh-machine smoke test: unzip the built bundle on a second machine and run it —
      works with zero edits.
      → *Dry-run review passed: no absolute paths in `gladius.py`, every directory resolves
      through `%APPDATA%`/`%LOCALAPPDATA%` + `SHGetKnownFolderPath`. The packaged exe was
      smoke-tested here (`--version`, `--config`, `--check-updates` all correct), but an
      actual run on a machine without Python is still untested — that is the one real gap.*
- [ ] Distribution wired end to end.
      → *Done — build script, release workflow, winget manifests (`winget validate` →
      succeeded), Scoop bucket, and the in-app update check. Nothing here can be finished
      remotely until the repo is public; see the release sequence below.*

## Release-day sequence

Already done: the repo exists at **github.com/BrianZodd/Gladius (private)**, `main` is
pushed, and the release workflow has been proven green twice via `workflow_dispatch` —
tests, build, exe smoke-test and a 46 MB artifact, matching the local build. No code work
remains; everything below is blocked purely on the shakedown finishing.

1. **Rewrite history** if that is the chosen route (see the grep-audit box) — far cheaper
   now than after anyone has cloned it.
2. **Flip public.**
3. **Tag `v1.0.0` and push it.** CI then runs the tag-gated half it has not yet exercised:
   the version/tag match check, `gh release create` with the zip + `.sha256`, and the
   commit of `bucket/gladius.json`. Watch this run — it is the only part never tested,
   because a tag build cannot be rehearsed without cutting a release.
4. **Verify the two install routes for real**: `scoop bucket add gladius
   https://github.com/BrianZodd/Gladius && scoop install gladius/gladius`, and confirm the
   zip downloads and runs from the releases page.
5. **Submit the winget PR** — `wingetcreate submit dist/manifests/winget` (details in
   `packaging/RELEASING.md`). The only step gated on someone else's review.
