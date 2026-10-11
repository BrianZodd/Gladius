"""Collect redistribution notices from the exact dependency source releases."""
from __future__ import annotations

import importlib.metadata
import json
import shutil
import ssl
import sys
import tarfile
import urllib.request
from pathlib import Path, PurePosixPath

ROOT = Path(__file__).resolve().parent.parent
QT_VERSION = "6.12.0"
MODULES = ("qtbase", "qtdeclarative", "qtimageformats", "qtsvg")


def collect(bundle: Path) -> None:
    if importlib.metadata.version("PySide6") != QT_VERSION:
        raise SystemExit("Update the license source versions before changing PySide6")
    if sys.version_info[:3] != (3, 12, 10) or not ssl.OPENSSL_VERSION.startswith("OpenSSL 3.0.16 "):
        raise SystemExit("Use Python 3.12.10, or update its matching dependency notices")
    output = bundle / "licenses"
    output.mkdir(exist_ok=True)
    shutil.copy2(ROOT / "LICENSE", bundle / "LICENSE")
    shutil.copy2(Path(sys.base_prefix) / "LICENSE.txt", output / "Python-LICENSE.txt")
    distribution = importlib.metadata.distribution("pyinstaller")
    copying = next(f for f in distribution.files if str(f).endswith("licenses/COPYING.txt"))
    shutil.copy2(distribution.locate_file(copying), output / "PyInstaller-COPYING.txt")
    cache = ROOT / "build" / "license-sources"
    cache.mkdir(parents=True, exist_ok=True)
    sources = []
    external_notices = {
        "OpenSSL-LICENSE.txt": "https://raw.githubusercontent.com/python/cpython-source-deps/openssl-3.0.16/LICENSE.txt",
        "bzip2-LICENSE.txt": "https://raw.githubusercontent.com/python/cpython-source-deps/bzip2-1.0.8/LICENSE",
        "xz-COPYING.txt": "https://raw.githubusercontent.com/python/cpython-source-deps/xz-5.2.5/COPYING",
        "xz-COPYING.LGPLv2.1.txt": "https://raw.githubusercontent.com/python/cpython-source-deps/xz-5.2.5/COPYING.LGPLv2.1",
        "libffi-LICENSE.txt": "https://raw.githubusercontent.com/python/cpython-source-deps/libffi-3.4.4/LICENSE",
        "zlib-LICENSE.txt": "https://raw.githubusercontent.com/python/cpython-source-deps/zlib-1.3.1/LICENSE",
        "expat-COPYING.txt": "https://raw.githubusercontent.com/python/cpython/v3.12.10/Modules/expat/COPYING",
        "mpdecimal-COPYRIGHT.txt": "https://raw.githubusercontent.com/python/cpython/v3.12.10/Modules/_decimal/libmpdec/mpdecimal.c",
    }
    for filename, url in external_notices.items():
        with urllib.request.urlopen(url, timeout=60) as response:
            notice = response.read()
            if filename == "mpdecimal-COPYRIGHT.txt":
                notice = notice.split(b"*/", 1)[0] + b"*/\n"
            (output / filename).write_bytes(notice)
    for module in (*MODULES, "pyside-setup"):
        name = f"{module}-everywhere-src-{QT_VERSION}.tar.xz"
        if module == "pyside-setup":
            url = f"https://download.qt.io/official_releases/QtForPython/pyside6/PySide6-{QT_VERSION}-src/{name}"
        else:
            url = f"https://download.qt.io/official_releases/qt/6.12/{QT_VERSION}/submodules/{name}"
        sources.append(f"{module} {QT_VERSION}: {url}")
        archive = cache / name
        if not archive.is_file():
            print(f"Downloading license source: {module}", flush=True)
            urllib.request.urlretrieve(url, archive)
        with tarfile.open(archive) as tar:
            members = {m.name: m for m in tar.getmembers() if m.isfile()}
            wanted = set()
            for member in members.values():
                path = PurePosixPath(member.name)
                if path.name == "qt_attribution.json":
                    wanted.add(member.name)
                    # Qt's attribution files include literal newlines inside strings.
                    data = json.load(tar.extractfile(member), strict=False)
                    for notice in data if isinstance(data, list) else [data]:
                        files = notice.get("LicenseFile", [])
                        if isinstance(files, str):
                            files = [files]
                        for filename in files:
                            candidate = str(path.parent / filename)
                            if candidate in members:
                                wanted.add(candidate)
                if "LICENSES" in path.parts or path.name.upper().startswith(("LICENSE", "COPYING", "COPYRIGHT")):
                    wanted.add(member.name)
            for name in sorted(wanted):
                relative = PurePosixPath(name)
                if relative.is_absolute() or ".." in relative.parts:
                    raise SystemExit("Unsafe path in dependency source archive")
                destination = output / module / Path(*relative.parts[1:])
                destination.parent.mkdir(parents=True, exist_ok=True)
                destination.write_bytes(tar.extractfile(members[name]).read())
    (output / "SOURCES.txt").write_text("\n".join(sources) + "\n", encoding="utf-8")
    shutil.copy2(ROOT / "packaging" / "THIRD-PARTY-NOTICES.txt", bundle / "THIRD-PARTY-NOTICES.txt")


if __name__ == "__main__":
    collect(ROOT / "dist" / "gladius")
