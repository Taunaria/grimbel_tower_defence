"""Run the PowerShell command on the build Mac with a stand-in for the Windows player."""
import json
from pathlib import Path
import re
import subprocess
import tempfile
import unittest

import playtest_packages as packages


HEADER = "Direct3D:\n    Version: Direct3D 11.0 [level 11.1]\nWorkshop resolution 1280x720\n"
SUCCESS = "PlaytestCheck passed v0.1.0 " + "a" * 32 + "\n"


class WindowsPlaytestTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory(prefix="Grimbel Test ")
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        packages.add_windows_kit(packages.ROOT, self.root)
        (self.root / "manifest.json").write_text(json.dumps(dict(
            platform="Windows-x64", buildId="Grimbel-Test", gameVersion="0.1.0")))
        batch = (self.root / "Pruefen.cmd").read_bytes()
        self.assertIn(b'pushd "%~dp0" || exit /b 1\r\n', batch)
        self.assertIn(b'exit /b %result%', batch)
        # cmd.exe joins continued lines, Windows PowerShell joins the quoted arguments.
        command = batch.decode("ascii").replace(" ^\r\n", "").split("-Command ", 1)[1].splitlines()[0]
        self.assertRegex(command, r'^(?: *"[^"%]*")+$')
        self.command = " ".join(re.findall(r'"([^"]*)"', command))

    def check_run(self, log, code=0, success=False):
        player = self.root / "Grimbel.exe"
        player.write_text("""#!/bin/sh
test "$1" = -checkLastGap && test "$8" = -logFile && test "$#" = 9 || exit 23
""" + ("""cat > "$9" <<'LOG'
""" + log + "LOG\n" if log is not None else "") + f"exit {code}\n")
        player.chmod(0o755)
        result = subprocess.run(["pwsh", "-NoProfile", "-NonInteractive", "-Command", self.command],
                                cwd=self.root, capture_output=True, text=True, timeout=15)
        self.assertEqual(result.returncode, 0 if success else 1, result.stdout + result.stderr)
        self.assertEqual("BESTANDEN" in result.stdout, success, result.stdout)
        self.assertEqual("FEHLGESCHLAGEN" in result.stdout, not success, result.stdout)
        return result.stdout

    def test_summary_and_stale_log(self):
        self.check_run(HEADER + SUCCESS, success=True)
        feedback, = self.root.glob("Pruefung-*/Feedback.txt")
        for value in ["Grimbel-Test", "Direct3D 11.0", "1280x720", "Erwartet", "Tatsaechlich"]:
            self.assertIn(value, feedback.read_text(encoding="utf-8-sig"))
        self.assertIn("Kein Player.log", self.check_run(None))
        self.assertEqual(len(list(self.root.glob("Pruefung-*"))), 2)

    def test_failure_even_with_marker(self):
        self.assertIn("Exitcode 7", self.check_run(HEADER + SUCCESS, 7))
        self.assertIn("Exception: HUD", self.check_run(HEADER + "InvalidOperationException: HUD\n" + SUCCESS))

    def test_incomplete_or_wrong_player(self):
        for log in [HEADER, SUCCESS, HEADER + SUCCESS.replace("0.1.0", "0.2.0")]:
            with self.subTest(log=log):
                self.assertIn("fehlt", self.check_run(log))


if __name__ == "__main__":
    unittest.main()
