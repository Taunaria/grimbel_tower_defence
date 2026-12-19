"""Prüft die W2-Testpakete und legt sie auf Wunsch lokal unter Downloads ab."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import shutil
import tempfile
import zipfile

from playtest_packages import MAC, WINDOWS, sha256


def regular(folder, name):
    path = folder / name
    if path.is_symlink() or not path.is_file():
        raise ValueError(f"Fehlende oder verlinkte Datei: {name}")
    return path


def inventory(folder):
    raw = regular(folder, "report.json").read_bytes()
    report = json.loads(raw)
    version, number, commit = report["gameVersion"], report["buildNumber"], report["commit"]
    if (not re.fullmatch(r"[\w.-]+", version, re.ASCII) or not re.fullmatch("[0-9a-f]{40}", commit)
            or type(number) is not int or not 1 <= number <= 2147483647):
        raise ValueError("Ungültige Builddaten")
    build = f"Grimbel-{version}-{number}-{commit[:12]}"
    tests = report.get("dotnetTestsPassed")
    if report["buildId"] != build or type(tests) is not int or tests <= 0:
        raise ValueError("Buildkennung oder Testzahl fehlt oder ist ungültig")
    identity = dict(gameVersion=version, buildNumber=number, commit=commit, buildId=build)
    if sorted(p["platform"] for p in report["packages"]) != sorted([MAC, WINDOWS]):
        raise ValueError("Je ein Paket für Windows x64 und macOS erforderlich")

    files = {}
    sums = []
    for item in report["packages"]:
        platform = item["platform"]
        name = f"{build}-{platform}.zip"
        if item["archive"] != name:
            raise ValueError(f"Erwartet: {name}")
        path = regular(folder, name)
        digest = sha256(path)
        if digest != item["sha256"]:
            raise ValueError(f"SHA-256 weicht vom Bericht ab: {name}")
        with zipfile.ZipFile(path) as archive:
            names = archive.namelist()
            if names.count("manifest.json") != 1 or len(names) != item["files"] + 1:
                raise ValueError(f"Dateiliste weicht ab: {name}")
            if json.loads(archive.read("manifest.json")) != dict(identity, platform=platform):
                raise ValueError(f"Manifest weicht ab: {name}")
        sums.append(f"{digest}  {name}\n")
        files[name] = digest

    checksums = regular(folder, "SHA256SUMS").read_bytes()
    if checksums != "".join(sums).encode():
        raise ValueError("SHA256SUMS passt nicht zum Bericht")
    files["report.json"] = hashlib.sha256(raw).hexdigest()
    files["SHA256SUMS"] = hashlib.sha256(checksums).hexdigest()
    return build, files


def compare(files, folder):
    for name, digest in files.items():
        if sha256(regular(folder, name)) != digest:
            raise ValueError(f"Abweichende Kopie: {name}")


def save(source, downloads):
    build, files = inventory(source)
    root = downloads / "Grimbel"
    if downloads.is_symlink() or root.is_symlink():
        raise ValueError("Verlinkter Zielordner")
    root.mkdir(mode=0o700, exist_ok=True)
    # Rebuilding one commit with the same number can still change ZIP bytes.
    target = root / f"{build}-{files['report.json'][:12]}"
    if target.is_symlink():
        raise ValueError("Verlinkter Zielordner")
    if target.exists():
        compare(files, target)
        return target

    # Expose only complete, verified copies in Finder.
    with tempfile.TemporaryDirectory(dir=root, prefix=".tmp-") as temp:
        stage = Path(temp) / "packages"
        stage.mkdir(mode=0o700)
        for name in files:
            shutil.copyfile(regular(source, name), stage / name)
            (stage / name).chmod(0o600)
        compare(files, stage)
        stage.rename(target)
    return target


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("packages", type=Path, help="Geprüfter Originalordner aus W2")
    parser.add_argument("--downloads", action="store_true", help="Geprüfte Kopie in ~/Downloads/Grimbel anlegen")
    args = parser.parse_args()
    try:
        if args.downloads:
            print(save(args.packages, Path.home() / "Downloads"))
        else:
            build, files = inventory(args.packages)
            print(build)
            for name, digest in files.items():
                print(f"{digest}  {name}")
    except (OSError, ValueError, TypeError, KeyError, zipfile.BadZipFile) as error:
        parser.error(str(error))


if __name__ == "__main__":
    main()
