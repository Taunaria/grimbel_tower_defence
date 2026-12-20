"""Install the pinned private #813 / #815 handoffs in the regular Unity project."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil

PROJECT = Path(__file__).resolve().parents[1] / "Unity"
PACKAGE = "com.taunaria.voxelnexus.unity"
VERSION = "0.2.0-v5.813.gdec16da.2dad438c"
ARCHIVE = f"{PACKAGE}-{VERSION}.tgz"


def verify(path, expected):
    if hashlib.sha256(path.read_bytes()).hexdigest() != expected:
        raise ValueError(f"Unexpected SHA-256 for {path}")


def install(kit, delivery, check):
    level = delivery / "GTD"
    manifest = level / "manifest.json"
    verify(manifest, "11e58579e9eb130ee08d569c13f1c5c1fde4fa101e213f6c0722d4cdf20563b1")
    inputs = json.loads(manifest.read_text())
    packages = PROJECT / "Packages"
    dependency = json.loads((packages / "manifest.json").read_text())["dependencies"][PACKAGE]
    if inputs["unity"] != VERSION or dependency != "file:" + ARCHIVE:
        raise ValueError("Mismatched VoxelNexus and VoxelLab versions")
    managed = delivery / "TerrainReader.app/Contents/Resources/Data/Managed"
    files = [
        (kit / "unity" / ARCHIVE, packages / ARCHIVE,
         "b6ede15b7e082160dd9e9051403bef9b3c94d9c30b0a782335906905d220e60d"),
        (managed / "VoxelLab.Content.dll", PROJECT / "Assets/VoxelLab.Content.dll",
         "7fded494b8d30d6157f54c5e11fdbab149dabeb7240004f88b0c763bb27aae89"),
    ]
    for item in inputs["files"]:
        path = Path(item["path"])
        if path.parts[0] == "flat":
            files.append((level / path, PROJECT / "Assets/StreamingAssets/L5" / path.relative_to("flat"),
                          item["sha256"]))
    # Reject a wrong source or a modified local copy before writing any file.
    for source, target, digest in files:
        if not check:
            verify(source, digest)
        if check or target.exists():
            verify(target, digest)
    for source, target, digest in files:
        if not target.exists():
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(source, target)
            verify(target, digest)
    print(f"GTD L5 · {VERSION} · {len(files)} verified files")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--kit", type=Path, default=Path(
        "/Volumes/Development/source/taunaria.dev/VoxelNexus/artifacts/terrain-813-2dad438c"))
    parser.add_argument("--delivery", type=Path, default=Path(
        "/Volumes/Unity/source/VoxelLab/.artifacts/815/.artifacts/delivery"))
    parser.add_argument("--check", action="store_true", help="verify without installing")
    args = parser.parse_args()
    install(args.kit, args.delivery, args.check)
