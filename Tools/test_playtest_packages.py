"""Small archive fixtures exercise publication and failure handling without Unity."""
import json
from pathlib import Path
import plistlib
import tempfile
import unittest
from unittest.mock import patch
import zipfile

import playtest_packages as packages


class PackageTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.identity = dict(gameVersion="0.1.0", buildNumber=42, commit="a" * 40,
                             buildId="Grimbel-0.1.0-42-aaaaaaaaaaaa")
        self.windows = self.root / "Builds/Windows-x64"
        self.mac = self.root / "Builds/Grimbel.app/Contents"
        for root, files in [
            (self.windows, ["Grimbel.exe", "UnityPlayer.dll", "D3D12/D3D12Core.dll",
                            "MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll",
                            "UnityCrashHandler64.exe", "Debug_DoNotShip/debug.txt"]),
            (self.mac, ["Frameworks/UnityPlayer.dylib", "Frameworks/libmonobdwgc-2.0.dylib",
                        "MacOS/Grimbel Test"]),
        ]:
            for name in files:
                self.write(root / name)
        for data in [self.windows / "Grimbel_Data", self.mac / "Resources/Data"]:
            for name in ["Managed/Assembly-CSharp.dll", "Managed/Grimbel.Simulation.dll",
                         "level0", "resources.assets"]:
                self.write(data / name)
            self.write(data / "globalgamemanagers", b"\x05\0\0\x000.1.0")
        self.exe = self.mac / "MacOS/Grimbel Test"
        self.exe.chmod(0o755)
        self.write(self.mac / "Info.plist", plistlib.dumps(dict(
            CFBundleExecutable=self.exe.name, CFBundleShortVersionString="0.1.0",
            CFBundleVersion="42")))

    @staticmethod
    def write(path, content=b"test"):
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(content)

    def publish(self, name):
        run = self.root / name
        run.mkdir()
        packages.publish(run, self.root / "Builds", self.identity, 1)
        return run / "packages"

    def test_missing_or_skipped_tests(self):
        with self.assertRaisesRegex(ValueError, "Keine .NET-Tests"):
            packages.passed_tests(self.root)
        self.write(self.root / "skipped.trx", b'<TestRun><ResultSummary>'
                   b'<Counters total="2" passed="1"/></ResultSummary></TestRun>')
        with self.assertRaisesRegex(ValueError, "Unvollst"):
            packages.passed_tests(self.root)

    def test_repeat_and_failed_second_package(self):
        # Only the synthetic app lacks a signature. Still use the real unzip.
        real_run = packages.subprocess.run

        def run(command, **kwargs):
            if command[0] != "codesign":
                return real_run(command, **kwargs)

        with patch.object(packages.subprocess, "run", run):
            first = self.publish("first")
            self.write(first / "stale.zip")
            second = self.publish("second")
            self.assertEqual(len(list(second.glob("*.zip"))), 2)
            report = json.loads((second / "report.json").read_text())
            for item in report["packages"]:
                path = second / item["archive"]
                self.assertEqual(item["sha256"], packages.sha256(path))
                with zipfile.ZipFile(path) as archive:
                    self.assertFalse(any("DoNotShip" in n for n in archive.namelist()))
                    self.assertEqual(json.loads(archive.read("manifest.json")),
                                     dict(self.identity, platform=item["platform"]))
            self.exe.chmod(0o644)
            with self.assertRaisesRegex(ValueError, "Nicht ausführbar"):
                self.publish("failed")
            self.assertEqual(list((self.root / "failed").iterdir()), [])
            self.assertTrue((first / "stale.zip").exists())

    def test_incomplete_windows(self):
        (self.windows / "UnityPlayer.dll").write_bytes(b"")
        with self.assertRaisesRegex(ValueError, "UnityPlayer.dll"):
            self.publish("incomplete")
        self.assertFalse((self.root / "incomplete/packages").exists())

    def test_wrong_game_version(self):
        self.write(self.windows / "Grimbel_Data/globalgamemanagers", b"0.2.0")
        with self.assertRaisesRegex(ValueError, "Spielversion"):
            self.publish("mismatch")
        self.assertFalse((self.root / "mismatch/packages").exists())


if __name__ == "__main__":
    unittest.main()
