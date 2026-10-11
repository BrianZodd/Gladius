"""Build the distributable Gladius bundle.

    python packaging/build.py

Produces, under `dist/`:
    gladius/                     the PyInstaller onedir bundle
    Gladius-<version>-Setup.exe  the release installer
    Gladius-<version>-Setup.exe.sha256  local verification metadata

Onedir, never onefile. Onefile unpacks the whole bundle to a temp folder on
*every* launch — seconds, with a payload as big as PySide6 — which would defeat
the point of an overlay you summon with a hotkey. Onedir starts about as fast as
running the .py directly, and the zip-of-a-folder shape is exactly what both
winget (zip + nested portable) and Scoop want.

Requires PyInstaller and Inno Setup 6.
"""
from __future__ import annotations

import hashlib
import os
import re
import shutil
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
DIST = ROOT / "dist"
BUILD = ROOT / "build"
NAME = "gladius"


def read_version() -> str:
    """Parse __version__ out of gladius.py without importing it — importing
    would drag in PySide6 and Windows-only modules for no reason."""
    src = (ROOT / "gladius.py").read_text(encoding="utf-8")
    m = re.search(r'^__version__\s*=\s*"([^"]+)"', src, re.M)
    if not m:
        raise SystemExit("could not find __version__ in gladius.py")
    return m.group(1)


def write_version_file(version: str) -> Path:
    """Windows version resource. Without one, Properties → Details is blank and
    an unsigned exe looks that much more like something to be suspicious of."""
    parts = [int(x) for x in version.split(".")]
    while len(parts) < 4:
        parts.append(0)
    quad = ", ".join(str(x) for x in parts[:4])

    BUILD.mkdir(parents=True, exist_ok=True)
    path = BUILD / "version_info.txt"
    path.write_text(f"""VSVersionInfo(
  ffi=FixedFileInfo(
    filevers=({quad}), prodvers=({quad}),
    mask=0x3f, flags=0x0, OS=0x40004, fileType=0x1, subtype=0x0, date=(0, 0)),
  kids=[
    StringFileInfo([StringTable('040904B0', [
      StringStruct('CompanyName', 'Brian Gomez'),
      StringStruct('FileDescription', 'Gladius - keyboard-driven wallpaper picker'),
      StringStruct('FileVersion', '{version}'),
      StringStruct('InternalName', 'gladius'),
      StringStruct('LegalCopyright', 'Copyright (c) 2026 Brian Gomez. MIT licensed.'),
      StringStruct('OriginalFilename', 'gladius.exe'),
      StringStruct('ProductName', 'Gladius'),
      StringStruct('ProductVersion', '{version}')])]),
    VarFileInfo([VarStruct('Translation', [1033, 1200])])])
""", encoding="utf-8")
    return path


def run_pyinstaller(version: str) -> Path:
    icon = ROOT / "packaging" / "gladius.ico"
    cmd = [
        sys.executable, "-m", "PyInstaller",
        "--noconfirm", "--clean",
        "--onedir",              # see the module docstring — never --onefile
        "--windowed",            # no console flash on a hotkey launch
        "--name", NAME,
        "--distpath", str(DIST),
        "--workpath", str(BUILD),
        "--specpath", str(BUILD),
        "--version-file", str(write_version_file(version)),
    ]
    if icon.exists():
        cmd += ["--icon", str(icon)]
    cmd.append(str(ROOT / "gladius.py"))

    print("$", " ".join(cmd))
    environment = os.environ.copy()
    windows = Path(os.environ["SystemRoot"])
    # DLL discovery must not pick up incompatible libraries from unrelated tools.
    environment["PATH"] = os.pathsep.join(str(p) for p in (
        Path(sys.base_prefix), Path(sys.base_prefix) / "Scripts",
        windows / "System32", windows, windows / "System32" / "Wbem"))
    subprocess.run(cmd, check=True, env=environment)

    out = DIST / NAME
    exe = out / f"{NAME}.exe"
    if not exe.exists():
        raise SystemExit(f"expected {exe} to exist after the build")
    # This unused input plugin is GPL-only; the wallpaper picker uses no keyboard UI.
    for relative in ("_internal/PySide6/plugins/platforminputcontexts/qtvirtualkeyboardplugin.dll",
                     "_internal/PySide6/Qt6VirtualKeyboard.dll"):
        (out / relative).unlink(missing_ok=True)
    subprocess.run([sys.executable, str(ROOT / "packaging" / "collect_licenses.py")],
                   check=True)
    return out


def find_iscc() -> str:
    compiler = shutil.which("ISCC")
    if compiler:
        return compiler
    for variable in ("ProgramFiles(x86)", "ProgramFiles", "LOCALAPPDATA"):
        base = os.environ.get(variable)
        if not base:
            continue
        for relative in ("Inno Setup 6/ISCC.exe", "Programs/Inno Setup 6/ISCC.exe"):
            path = Path(base) / relative
            if path.is_file():
                return str(path)
    raise SystemExit("Inno Setup 6 is required: winget install JRSoftware.InnoSetup")


def build_installer(version: str) -> Path:
    output = DIST / f"Gladius-{version}-Setup.exe"
    subprocess.run([find_iscc(), f"/DAppVersion={version}", f"/O{DIST}",
                    str(ROOT / "packaging" / "gladius.iss")], check=True)
    if not output.is_file():
        raise SystemExit(f"expected installer at {output}")
    return output


def sha256(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as fh:
        for chunk in iter(lambda: fh.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def main() -> int:
    if shutil.which("git") and not (ROOT / "gladius.py").exists():
        raise SystemExit("run this from the repo root")

    version = read_version()
    print(f"building gladius {version}")

    find_iscc()
    run_pyinstaller(version)
    installer = build_installer(version)
    digest = sha256(installer)
    (DIST / f"{installer.name}.sha256").write_text(
        f"{digest}  {installer.name}\n", encoding="utf-8")

    size_mb = installer.stat().st_size / (1024 * 1024)
    print()
    print(f"  version : {version}")
    print(f"  setup   : {installer}  ({size_mb:.1f} MB)")
    print(f"  sha256  : {digest}")
    print()
    print("Manifest values — paste these into the winget manifests:")
    print(f"  InstallerSha256 : {digest}")
    print(f"  url  : https://github.com/BrianZodd/Gladius/releases/download/"
          f"v{version}/{installer.name}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
