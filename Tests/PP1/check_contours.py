"""Measure the inner contour and check the untouched PP2 control images."""
import sys
from pathlib import Path

from PIL import Image, ImageChops


def compare(folder, width, height, motif):
    def read(key):
        path = folder / f"PP2-{width}x{height}-{motif}-{key}.png"
        with Image.open(path) as image:
            assert image.size == (width, height) and image.format == "PNG", path
            return image.convert("RGB")

    base = read("A")
    if not motif.startswith("Orbit"):
        assert not ImageChops.difference(base, read("back")).getbbox(), (width, motif, "return")
    if motif == "UI":
        for key in ("B", "C"):
            assert not ImageChops.difference(base, read(key)).getbbox(), (width, motif, key)
        print(width, motif, "identical")
        return

    counts = []
    for key in ("B", "C"):
        frame = read(key)
        # No outer light fringe. Allow one level of final quantization.
        assert max(hi for _, hi in ImageChops.subtract(frame, base).getextrema()) <= 1, (width, motif, key)
        r, g, b = ImageChops.subtract(base, frame).split()
        delta = ImageChops.lighter(r, ImageChops.lighter(g, b))
        counts.append(sum(delta.histogram()[3:]))
        if motif == "Angriff":
            # Fixed camera, tick 470. Rectangles refer to the 720p source.
            def region(box):
                return delta.crop(tuple(v*width//1280 for v in box))

            for box in ((0, 0, 1280, 115), (0, 451, 280, 720), (0, 589, 1280, 720)):
                assert not region(box).getbbox(), (width, key, "HUD or warning", box)
            forest = region((393, 138, 495, 234))
            assert bool(forest.getbbox()) == (key == "B"), (width, key, "forest")
            for box in ((668, 336, 689, 377), (451, 326, 484, 364), (637, 279, 678, 362)):
                assert sum(region(box).histogram()[3:]) > 0, (width, key, "missing contour", box)
    assert 0 < counts[1] < counts[0], (width, motif, counts)
    return counts


if __name__ == "__main__":
    directory = Path(sys.argv[1])
    for w, h in ((1280, 720), (1920, 1080)):
        compare(directory, w, h, "UI")
        for name in ("Planung", "Angriff", "Raster-Zoom"):
            print(w, name, "darkened >2 levels B, C", *compare(directory, w, h, name))
        sweep = [compare(directory, w, h, f"Orbit-{n:02d}") for n in range(33)]
        for key, counts in zip("BC", zip(*sweep)):
            jump = max(abs(y/x-1) for x, y in zip(counts, counts[1:]))
            print(w, key, "orbit range", min(counts), max(counts), f"largest change {jump:.2%}")
