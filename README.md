<p align="center">
  <img src=".github/readme-banner.webp" alt="Gladius, a keyboard-driven wallpaper picker overlay for Windows" width="100%">
</p>

<p align="center">
  <!-- stack badges, one per line, in the order: languages → frameworks/runtimes → data/infra → tooling -->
  <img alt="Python" src="https://img.shields.io/badge/-Python-3776AB?style=flat-square&logo=python&logoColor=white">
  <img alt="PySide6" src="https://img.shields.io/badge/-PySide6-41CD52?style=flat-square&logo=qt&logoColor=white">
  <img alt="Windows" src="https://img.shields.io/badge/-Windows-0078D4?style=flat-square&logo=data%3Aimage%2Fsvg%2Bxml%3Bbase64%2CPHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAyNCAyNCIgZmlsbD0iI2ZmZiI%2BPHBhdGggZD0iTTEgMWgxMC41djEwLjVIMXpNMTIuNSAxSDIzdjEwLjVIMTIuNXpNMSAxMi41aDEwLjVWMjNIMXpNMTIuNSAxMi41SDIzVjIzSDEyLjV6Ii8%2BPC9zdmc%2B&logoColor=white">
  <img alt="GitHub Actions" src="https://img.shields.io/badge/-GitHub_Actions-2088FF?style=flat-square&logo=githubactions&logoColor=white">
  <img alt="License: MIT" src="https://img.shields.io/badge/-MIT-yellow?style=flat-square">
</p>

# Gladius

Gladius is a keyboard-driven wallpaper picker for Windows that I built.

You press a hotkey and a translucent overlay drops over everything, which is a horizontal strip
of your wallpapers sheared into leaning parallelograms. You scroll it with vim keys, hit `Space`,
and the wallpaper changes and the app is gone. There is no tray icon and no window to manage, since
the picker only lives for a few seconds at a time. The hotkey is built in, so you do not need a
separate hotkey program, and all that stays running is a small helper that waits for the keypress.

Gladius is a faithful Windows port of
[hyprquickpaper](https://github.com/iamsurjog/hyprquickpaper) (Hyprland/Wayland). It has the same
look, the same keys and the same idea, but I rewrote it from scratch in Python + PySide6 and fixed
the original's three best-known papercuts along the way. It is one file with one dependency, and
it is MIT licensed.

```
pip install PySide6
python gladius.py
```

## Requirements

Windows 10 or 11, and that is all, since the packaged build bundles its own Python and PySide6.
(Running from source instead needs Python 3.10+, covered below.)

## Install

There are a few ways to get it, so pick whichever suits you.

**Windows installer (recommended)**

Download `Gladius-<version>-Setup.exe` from the
[latest release](https://github.com/BrianZodd/Gladius/releases/latest) and run it.
The setup wizard installs Gladius for your Windows account, adds it to the Start
menu and offers a desktop shortcut. Python is bundled, and no admin account is needed.
You uninstall it through Windows Settings → Apps → Installed apps, and your wallpapers and
configuration are kept.

**winget (not available yet)**

A winget package (`BrianZodd.Gladius`) is planned but not published, so `winget install` will
not find it today. Once it lands, Gladius will also show up in
**[UniGetUI](https://www.marticliment.com/unigetui/)**.

The setup wizard also offers to turn on the `Alt+W` hotkey, and you can launch Gladius from Start too.
The installer does not add `gladius` to your `PATH`, so the commands in the CLI section
below assume you run `gladius.exe` from its install folder or have added it yourself.
By default it reads images from your Pictures\Wallpapers folder, and to use another
folder you edit `wallpaper_path` in `%APPDATA%\Gladius\config.json` after the first launch.

**From source**, which needs Python 3.10 or newer:

```bash
git clone https://github.com/BrianZodd/Gladius.git
cd Gladius
pip install -r requirements.txt
python gladius.py
```

From source, launch it with **`pythonw.exe`** rather than `python.exe` so no console window
flashes on screen. The packaged `gladius.exe` already behaves that way.

On first run Gladius creates `%APPDATA%\Gladius\config.json` with defaults and points
`wallpaper_path` at `<your Pictures folder>\Wallpapers`. If your wallpapers live somewhere
else, edit that one value, and `gladius --config` prints the path to the file.

## Updating

To update an existing installation, download and run the newer setup installer.
winget and UniGetUI updates will follow once the winget package is published.

Gladius checks GitHub for a newer release at most once a day, and when there is one the
footer quietly tells you, naming the upgrade command for how your copy was installed (or the
releases page). The check never happens on the launch path, because the overlay reads a small
cached file and the network request runs in the background *after* the window is already up,
so it can only affect the next launch. `gladius --check-updates` forces a check.

Gladius never updates itself, because swapping out a running executable on Windows is a good
way to corrupt an install. The setup installer (or winget, once it is available) is how you update.

## Keys

| Key | Action |
|---|---|
| `J` / `→` | next wallpaper |
| `K` / `←` | previous wallpaper |
| `D` | forward one screenful |
| `U` | back one screenful |
| `Space` / `Enter` | set the wallpaper and exit |
| `Esc` | exit, changing nothing |
| `S` | open/close the settings panel |

The mouse works too, so the wheel and click-drag scroll the strip, and clicking a tile selects
and sets it.

In the **settings panel** (`S`), `J`/`K` (or `↑`/`↓`) move between rows, `H`/`L` (or `←`/`→`)
change the value, and `Esc` or `S` closes it. Every change applies to the overlay immediately
*and* gets written straight to `config.json`, so it survives the next launch.

## Command line

| Command | What it does |
|---|---|
| `gladius` | open the picker overlay |
| `gladius --random` | set a random wallpaper and exit — no window at all |
| `gladius --hotkey Alt+W` | open Gladius with this hotkey from now on (`off` turns it off) |
| `gladius --config` | print the path to your config file |
| `gladius --version` | print the version |
| `gladius --check-updates` | check for a newer release right now |

*(From source, that is `python gladius.py --random` and so on. The commands assume
`gladius.exe` is on your `PATH`, and otherwise you run it from its install folder.)*

Launching it a second time while the overlay is open does nothing, so a mashed hotkey cannot
stack overlays.

## Configuration

The config lives at `%APPDATA%\Gladius\config.json`. Every key is optional, and anything
missing, unknown or unusable falls back to its default instead of stopping it from launching.

| Key | Default | Meaning |
|---|---|---|
| `wallpaper_path` | `<Pictures>\Wallpapers` | folder to read wallpapers from |
| `recursive` | `true` | include subfolders |
| `number_of_pictures` | `7` | tiles visible at once (3–15); also the `D`/`U` jump size |
| `border_color` | `"#C27B63"` | selection border — any colour Qt understands (`"#RRGGBB"`, `"#RGB"`, or a name like `"steelblue"`) |
| `backdrop` | `"dim"` | `"dim"` or `"acrylic"` (Windows blur-behind) |
| `dim_opacity` | `0.7` | how dark the dim backdrop is, `0.0`–`1.0` |
| `shear` | `true` | lean the tiles into parallelograms, like the original |
| `fit_mode` | `"fill"` | `fill`, `fit`, `span`, `stretch`, `center`, `tile` |
| `cache_batch_size` | `8` | thumbnail worker threads |
| `hotkey` | `null` | the global hotkey, like `"Alt+W"`, or `"off"`. Change it from the settings panel or with `--hotkey`, since editing it here only takes effect the next time you sign in |
| `on_select_command` | `null` | run this instead of setting the wallpaper; `{path}` is replaced with the image path |

`on_select_command` is the escape hatch for anyone who wants something else to handle the
wallpaper, like a theming tool, a script or another wallpaper engine:

```json
"on_select_command": "wal -i \"{path}\""
```

The supported image formats are `.jpg` `.jpeg` `.jfif` `.png` `.bmp` `.webp` `.gif` `.avif`.
Windows itself cannot set the last few, so Gladius quietly converts those to PNG in
`%LOCALAPPDATA%\Gladius\set\` and sets that instead, and from your side it just works.

## Hotkey setup

The hotkey is built in, and the setup wizard turns on `Alt+W` unless you untick it. To change it,
open the settings panel (`S`) and pick another one on the **Hotkey** row, or set any combination
you like from the command line:

```
gladius --hotkey Ctrl+Alt+P
gladius --hotkey off
```

A hotkey is a letter, a number, `Space` or `F1` to `F24`, together with `Ctrl`, `Alt`, `Shift` or
`Win`. Letters, numbers and `Space` need at least `Ctrl`, `Alt` or `Win`, since otherwise the hotkey
would get in the way of normal typing. While Gladius holds a hotkey other programs do not receive
it, and `Alt+W` is a menu shortcut in some of them, so pick another one if you miss it there.

This works through a small helper, `gladius --background`, which starts when you sign in to Windows
and does nothing but wait for that keypress. It does not load the picker or touch the network, and
turning the hotkey off stops it and removes it from startup. If the settings panel says
**in use**, another program already has that combination, so pick a different one.

If you already run a hotkey program such as [whkd](https://github.com/LGUG2Z/whkd) or AutoHotkey,
you can turn the built-in one off and have that program run `gladius.exe` instead.

**Wallpaper rotation at logon**, use Task Scheduler with the trigger *At log on* and the action
`"C:\path\to\gladius.exe" --random`. `--random` never opens a window or a dialog, so it is
safe to run unattended.

*(If you run from source, substitute `'C:\path\to\pythonw.exe' 'C:\path\to\gladius.py'` for
`gladius.exe` in any of the above, since `pythonw` is what keeps a console from flashing.)*

The setup installer puts `gladius.exe` in `%LOCALAPPDATA%\Programs\Gladius\` by default.

## Tiling window managers

Gladius creates its overlay as a tool window (`WS_EX_TOOLWINDOW`), which tiling window
managers skip by design, so it floats above your layout instead of being tiled into it.

I verified this against [komorebi](https://github.com/LGUG2Z/komorebi), where the overlay keeps
its exact fullscreen geometry, nothing else on screen gets retiled, and focus goes back to the
window you were using when it closes. **No float rule or config change is needed**, and if your
window manager does try to manage it, that is a bug worth reporting.

## What is different from hyprquickpaper

The behaviour is a faithful port. I changed three things on purpose, and all of them are fixes
for issues the original documents in its own README.

The first is that thumbnails cannot go stale. The cache is keyed by path, modification time and
size, so renaming or editing an image regenerates its thumbnail instead of showing the old one.

The second is that there is no blank first run. Thumbnails are generated in-process and each tile
repaints the moment its own thumbnail lands, so a cold start shows placeholders filling in live
rather than an empty strip until you restart.

The third is that subfolders cannot collide. Cache keys are hashes of the full path, so two images
with the same filename in different folders cannot overwrite each other's thumbnails.

I also made one small addition, which is that the selection starts on your *current* wallpaper
when it is in the folder, rather than always on the first tile.

## Notes on odd setups

I tried hard to make Gladius work on machines that are not the one I wrote it on.

It handles any resolution and DPI, since tile size and thumbnail resolution scale to the display,
so it stays sharp on a 4K or high-DPI panel and still lays out sensibly on a small laptop screen.
It also handles redirected user folders, because the Pictures folder is resolved through the
Windows known-folder API, so it finds the real location even if you have moved your user folders
off `C:\Users`.

Microsoft Store Python (and other MSIX-packaged hosts) redirect writes under `%LOCALAPPDATA%` into
a private per-package store that Explorer cannot read. Gladius resolves the wallpaper path before
handing it to Windows, so converted images still apply, but if you run into anything else odd
under Store Python, a regular python.org install is the smoother road.

On locked-down machines, if policy blocks the registry write you lose the fit-mode setting, not
the wallpaper, and if the thumbnail cache folder is not writable you get placeholder tiles instead
of a crash. And if the wallpaper folder is empty or missing, Gladius says so in a dialog that names
the folder and your config file, rather than silently failing to appear.

## Repo layout

Everything runs from `gladius.py`, a single file, plus stdlib `unittest` suites:

```
gladius.py           the entire application
test_gladius.py      unit tests:  python -m unittest test_gladius -v
requirements.txt     PySide6
requirements-dev.txt PyInstaller — build time only
test_packaging.py    packaging tests (run with test_gladius in CI)
packaging/           installer build script, release runbook, winget manifests, Scoop template
bucket/              Scoop bucket placeholder (no manifest published yet)
.github/workflows/   tag-driven release build
```

If you want to build the distributable yourself, [packaging/RELEASING.md](packaging/RELEASING.md)
walks through it.

The project's own documentation lives in the repo:

| Doc | What it holds |
|---|---|
| `CLAUDE.md` | project memory + working doctrine (loaded by AI tools every session) |
| `ROADMAP.md` | current focus, phases, and what's parked for later |
| `DECISIONS.md` | what changed and why — the reasoning behind the design |
| `ARCHIVE.md` | retired detail kept for reference |
| `AGENTS.md` | routing for AI tools → read `CLAUDE.md` first |
| `README.md` | this file |

## Credits & license

The look, the keys and the behaviour follow
[hyprquickpaper](https://github.com/iamsurjog/hyprquickpaper) by
[iamsurjog](https://github.com/iamsurjog), who gets full credit for the idea and the design. This
is my own reimplementation for Windows, and no code is shared between the two projects.

MIT, see [LICENSE](LICENSE).

MIT applies to Gladius's original code. The bundled Python and Qt/PySide components keep their
own licenses. The installer includes third-party notices, license texts and links to the exact
corresponding library sources, and the LGPL libraries stay dynamically loaded and replaceable.
