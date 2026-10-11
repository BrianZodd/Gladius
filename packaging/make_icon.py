"""Generate packaging/gladius.ico.

    python packaging/make_icon.py

The approved Selected Frame artwork lives in icon-source.png: a red selected
wallpaper frame, white landscape, and dark slanted side tiles.

Writes a real multi-resolution .ico (16-256 px) by assembling PNG-compressed
entries, which Windows has accepted since Vista. Each entry is scaled directly
from the full-resolution artwork so Windows can load its requested size.

Re-run after changing the design; the result is committed, so a build never
depends on this script.
"""
from __future__ import annotations

import os
import struct
import sys
from pathlib import Path

# No window system is needed to convert the artwork, including in CI.
os.environ.setdefault("QT_QPA_PLATFORM", "offscreen")

from PySide6.QtCore import QBuffer, QByteArray, Qt
from PySide6.QtGui import QGuiApplication, QImage

OUT = Path(__file__).resolve().parent / "gladius.ico"
SOURCE = OUT.with_name("icon-source.png")
SIZES = [16, 24, 32, 48, 64, 128, 256]


def png_bytes(img: QImage) -> bytes:
    # `ba` must stay referenced: QBuffer does not own it, and handing in a
    # temporary QByteArray segfaults once Python collects it mid-write.
    ba = QByteArray()
    buf = QBuffer(ba)
    buf.open(QBuffer.WriteOnly)
    img.save(buf, "PNG")
    buf.close()
    return bytes(ba)


def write_ico(path: Path, images: list[QImage]) -> None:
    """ICONDIR + ICONDIRENTRY per image, each payload a PNG."""
    payloads = [png_bytes(i) for i in images]
    header = struct.pack("<HHH", 0, 1, len(images))     # reserved, type=icon, count
    offset = len(header) + 16 * len(images)

    entries, blob = b"", b""
    for img, data in zip(images, payloads):
        w = 0 if img.width() >= 256 else img.width()    # 0 means 256 in the ICO format
        h = 0 if img.height() >= 256 else img.height()
        entries += struct.pack("<BBBBHHII", w, h, 0, 0, 1, 32, len(data), offset)
        blob += data
        offset += len(data)

    path.write_bytes(header + entries + blob)


def main() -> int:
    _app = QGuiApplication([])

    source = QImage(str(SOURCE))
    if source.isNull() or source.width() != source.height():
        raise SystemExit(f"expected square icon artwork at {SOURCE}")
    images = [source.scaled(s, s, Qt.IgnoreAspectRatio, Qt.SmoothTransformation)
              for s in SIZES]
    write_ico(OUT, images)
    print(f"wrote {OUT}  ({OUT.stat().st_size:,} bytes, sizes: "
          f"{', '.join(str(s) for s in SIZES)})")

    preview = OUT.with_name("icon-preview-256.png")
    images[-1].save(str(preview), "PNG")
    print(f"preview: {preview}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
