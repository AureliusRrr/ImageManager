"""Rebuild FrameShelf.ico from the editable SVG with Inkscape and Pillow.

Run only when editing the icon; neither dependency is needed to build FrameShelf.
"""
from io import BytesIO
from pathlib import Path
import struct
import subprocess

from PIL import Image

ROOT = Path(__file__).resolve().parent
SIZES = (16, 20, 24, 32, 40, 48, 64, 256)


def render(size):
    data = subprocess.check_output([
        "inkscape", str(ROOT / "FrameShelf.svg"), "--export-type=png",
        "--export-filename=-", f"--export-width={size}", f"--export-height={size}",
    ])
    with Image.open(BytesIO(data)) as image:
        return image.convert("RGBA")


def encode(image):
    size = image.width
    if size == 256:
        stream = BytesIO()
        image.save(stream, format="PNG")
        return stream.getvalue()

    # Classic DIB entries for small sizes; the 1-bit AND mask preserves the
    # transparent corners even in consumers that ignore 32-bit alpha.
    pixels = image.transpose(Image.Transpose.FLIP_TOP_BOTTOM).tobytes("raw", "BGRA")
    stride = ((size + 31) // 32) * 4
    mask = bytearray(stride * size)
    for y in range(size):
        for x in range(size):
            if pixels[(y * size + x) * 4 + 3] == 0:
                mask[y * stride + x // 8] |= 0x80 >> (x % 8)
    return struct.pack("<IiiHHIIiiII", 40, size, size * 2, 1, 32, 0, len(pixels), 0, 0, 0, 0) + pixels + mask


if __name__ == "__main__":
    directory, frames = [], []
    offset = 6 + len(SIZES) * 16
    for size in SIZES:
        frame = encode(render(size))
        side = size % 256
        directory.append(struct.pack("<BBBBHHII", side, side, 0, 0, 1, 32, len(frame), offset))
        frames.append(frame)
        offset += len(frame)
    (ROOT / "FrameShelf.ico").write_bytes(
        struct.pack("<HHH", 0, 1, len(SIZES)) + b"".join(directory + frames)
    )
