"""Check the Mac player's PP3 PNG series without changing the captures."""
import sys
from pathlib import Path

from PIL import Image, ImageChops


def check(directory, width, height, motif):
    def read(key):
        path = directory / f"PP3-{width}x{height}-{motif}-{key}.png"
        with Image.open(path) as image:
            assert image.size == (width, height) and image.format == "PNG", path
            return image.convert("RGB")

    sharp = read("A")
    assert not ImageChops.difference(sharp, read("back")).getbbox(), (width, motif, "return")
    if motif == "UI":
        for key in ("B", "C"):
            assert not ImageChops.difference(sharp, read(key)).getbbox(), (width, motif, key)
        print(width, motif, "identical")
        return

    # Coloured overlays cover parts of the mask. Only solid black is
    # unambiguously protected here. UI isolation is checked separately.
    protected = read("Maske").convert("L").point(lambda value: 255 if value == 0 else 0)
    assert protected.getbbox(), (width, motif, "missing black background")
    counts = []
    for key in ("B", "C"):
        r, g, b = ImageChops.difference(sharp, read(key)).split()
        delta = ImageChops.lighter(r, ImageChops.lighter(g, b))
        assert not ImageChops.multiply(delta, protected).getbbox(), (width, motif, key)
        counts.append(sum(delta.histogram()[3:]))
    print(width, motif, "pixels changed by >2 in B and C", *counts)
    assert 0 < counts[0] < counts[1], (width, motif, counts)


if __name__ == "__main__":
    for w, h in ((1280, 720), (1920, 1080)):
        for name in ("Planung", "Angriff", "Rand", "Raster-Zoom", "UI"):
            check(Path(sys.argv[1]), w, h, name)
