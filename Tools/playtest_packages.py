"""Build and verify a matched pair of local Grimbel playtests on macOS."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import plistlib
import re
import shutil
import subprocess
import tarfile
import tempfile
import xml.etree.ElementTree as ET
import zipfile

ROOT = Path(__file__).resolve().parents[1]
WINDOWS = "Windows-x64"
MAC = "macOS"


def sha256(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def snapshot(work, commit, number):
    # Read committed inputs only. Hydrate pointers from verified local LFS files.
    archive = work / "source.tar"
    subprocess.run(["git", "archive", "-o", archive, commit, "DotNet", "Unity/Assets",
                    "Unity/Packages", "Unity/ProjectSettings", "Tools/windows-playtest.sh",
                    "Tools/prepare_ground.py", "Tools/WindowsPlaytest"],
                   cwd=ROOT, env=dict(os.environ, GIT_LFS_SKIP_SMUDGE="1"), check=True)
    with tarfile.open(archive) as source:
        source.extractall(work, filter="data")
    archive.unlink()
    for path in work.rglob("*"):
        if not path.is_file() or path.stat().st_size > 1024:
            continue
        pointer = path.read_bytes()
        if pointer.startswith(b"version https://git-lfs.github.com/spec/v1"):
            oid = re.search(rb"^oid sha256:([a-f0-9]{64})$", pointer, re.M)
            shutil.copyfile(ROOT / path.relative_to(work), path)
            if not oid or sha256(path) != oid[1].decode():
                raise ValueError(f"Git LFS fehlt oder weicht vom Commit ab: {path.relative_to(work)}")

    settings = work / "Unity/ProjectSettings/ProjectSettings.asset"
    content = settings.read_text()
    version = re.search(r"^  bundleVersion: ([\w.-]+)$", content, re.M)
    content, count = re.subn(r"^  buildNumber:\n    Standalone: .*?$",
                             f"  buildNumber:\n    Standalone: {number}", content, flags=re.M)
    if not version or count != 1:
        raise ValueError("Spielversion oder Standalone-Buildnummer unklar")
    settings.write_text(content)
    return dict(gameVersion=version[1], buildNumber=number, commit=commit,
                buildId=f"Grimbel-{version[1]}-{number}-{commit[:12]}")


def passed_tests(results):
    # dotnet test can exit successfully even if no tests were discovered.
    total = 0
    for path in results.glob("*.trx"):
        counts = ET.parse(path).find(".//{*}ResultSummary/{*}Counters")
        if counts is None or counts.get("passed") != counts.get("total"):
            raise ValueError(f"Unvollständige Tests: {path}")
        total += int(counts.attrib["passed"])
    if not total:
        raise ValueError("Keine .NET-Tests ausgeführt")
    return total


def build(work):
    solution = "DotNet/Grimbel.slnx"
    for command in [
        ["dotnet", "restore", solution, "--locked-mode"],
        ["dotnet", "build", solution, "-c", "Release", "--no-restore"],
        ["dotnet", "test", solution, "-c", "Release", "--no-build",
         "--logger", "trx", "--results-directory", work / "tests"],
    ]:
        subprocess.run(command, cwd=work, check=True)
    passed = passed_tests(work / "tests")
    subprocess.run(["bash", "Tools/windows-playtest.sh"], cwd=work, check=True)
    project, = (work / "artifacts").glob("Windows-x64-*")
    for log in ["windows.log", "mac.log"]:
        if "Project check passed:" not in (project / log).read_text():
            raise ValueError(f"ProjectCheck fehlt in {log}")
    return project / "Builds", passed


def require_files(folder, *names):
    for name in names:
        path = folder / name
        if not path.is_file() or not path.stat().st_size:
            raise ValueError(f"Fehlende oder leere Datei: {path}")


def check_player(folder, manifest):
    if manifest["platform"] == MAC:
        app = folder / "Grimbel.app"
        contents = app / "Contents"
        require_files(contents, "Frameworks/UnityPlayer.dylib", "Frameworks/libmonobdwgc-2.0.dylib")
        info = plistlib.loads((contents / "Info.plist").read_bytes())
        if (info["CFBundleShortVersionString"] != manifest["gameVersion"] or
                info["CFBundleVersion"] != str(manifest["buildNumber"])):
            raise ValueError("Abweichende Version in Info.plist")
        exe = contents / "MacOS" / info["CFBundleExecutable"]
        if not exe.is_file() or not os.access(exe, os.X_OK):
            raise ValueError(f"Nicht ausführbar: {exe}")
        subprocess.run(["codesign", "--verify", "--deep", "--strict", app], check=True)
        data = contents / "Resources/Data"
    else:
        require_files(folder, "Grimbel.exe", "UnityPlayer.dll", "D3D12/D3D12Core.dll",
                      "UnityCrashHandler64.exe", "MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll")
        data = folder / "Grimbel_Data"
    require_files(data, "globalgamemanagers", "level0", "resources.assets",
                  "Managed/Assembly-CSharp.dll", "Managed/Grimbel.Simulation.dll")
    # Unity 6000.3 serializes the game version as a length-prefixed UTF-8 string.
    version = manifest["gameVersion"].encode()
    if len(version).to_bytes(4, "little") + version not in (data / "globalgamemanagers").read_bytes():
        raise ValueError(f"Spielversion fehlt in {data}")


def package(builds, stage, manifest):
    platform = manifest["platform"]
    base = builds / WINDOWS if platform == WINDOWS else builds
    player = base if platform == WINDOWS else base / "Grimbel.app"
    archive = stage / f"{manifest['buildId']}-{platform}.zip"
    files = {}
    with zipfile.ZipFile(archive, "x", zipfile.ZIP_DEFLATED) as output:
        for path in sorted(player.rglob("*")):
            name = path.relative_to(base)
            if name.parts[0].endswith("_DoNotShip"):
                continue
            if path.is_symlink():
                raise ValueError(f"Unerwarteter symbolischer Link: {path}")
            if path.is_file():
                files[str(name)] = sha256(path)
                output.write(path, name)
        output.writestr("manifest.json", json.dumps(manifest, indent=2) + "\n")

    with tempfile.TemporaryDirectory(dir=stage) as empty:
        unpacked = Path(empty)
        subprocess.run(["/usr/bin/unzip", "-q", archive, "-d", unpacked], check=True)
        if json.loads((unpacked / "manifest.json").read_text()) != manifest:
            raise ValueError(f"Abweichendes Manifest: {archive}")
        actual = {str(p.relative_to(unpacked)): sha256(p) for p in unpacked.rglob("*")
                  if p.is_file() and p != unpacked / "manifest.json"}
        if not files or actual != files:
            raise ValueError(f"Unvollständiges Archiv: {archive}")
        check_player(unpacked, manifest)
    return dict(platform=platform, archive=archive.name, files=len(files), sha256=sha256(archive))


def add_windows_kit(work, player):
    source = work / "Tools/WindowsPlaytest"
    for name in ("Alex.txt", "Pruefen.cmd"):
        require_files(source, name)
        # Ship Windows line endings regardless of the build machine's checkout.
        encoding = "ascii" if name.endswith(".cmd") else "utf-8-sig"
        (player / name).write_text((source / name).read_text(encoding=encoding),
                                   encoding=encoding, newline="\r\n")


def publish(run, builds, identity, passed):
    # Only the final directory name denotes success. Never reuse a previous run.
    with tempfile.TemporaryDirectory(dir=run) as temp:
        stage = Path(temp) / "packages"
        stage.mkdir()
        results = [package(builds, stage, dict(identity, platform=p)) for p in (WINDOWS, MAC)]
        (stage / "SHA256SUMS").write_text("".join(
            f"{r['sha256']}  {r['archive']}\n" for r in results))
        report = dict(identity, packages=results, dotnetTestsPassed=passed, passed=[
            "dotnet test", "ProjectCheck + BuildPlayer (Windows, macOS)",
            "unzip + SHA-256 file comparison", "manifest + game version",
            "macOS bundle version + executable bit + codesign"])
        (stage / "report.json").write_text(json.dumps(report, indent=2) + "\n")
        stage.rename(run / "packages")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("build_number", type=int)
    args = parser.parse_args()
    if not 1 <= args.build_number <= 2147483647:
        parser.error("Buildnummer muss eine positive 32-Bit-Zahl sein")
    commit = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
    artifacts = ROOT / "artifacts"
    artifacts.mkdir(exist_ok=True)
    run = Path(tempfile.mkdtemp(prefix="playtest-", dir=artifacts))
    print(f"Arbeitsverzeichnis: {run}", flush=True)
    (run / ".gitignore").write_text("*\n")
    work = run / "source"
    work.mkdir()
    identity = snapshot(work, commit, args.build_number)
    builds, passed = build(work)
    add_windows_kit(work, builds / WINDOWS)
    publish(run, builds, identity, passed)
    print(f"Geprüfte Testpakete: {run / 'packages'}")


if __name__ == "__main__":
    main()
