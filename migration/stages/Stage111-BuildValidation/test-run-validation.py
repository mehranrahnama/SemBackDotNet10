#!/usr/bin/env python3
"""Test the validation runner without NuGet, .NET, or any network service."""
import importlib.util
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

RUNNER = Path(__file__).with_name("run-validation.py")
spec = importlib.util.spec_from_file_location("stage111_runner", RUNNER)
runner = importlib.util.module_from_spec(spec)
spec.loader.exec_module(runner)


class VerificationTests(unittest.TestCase):
    def test_valid_results(self):
        record = dict(testHost="isolated_kestrel", passed=len(runner.EXPECTED), results=sorted(runner.EXPECTED))
        self.assertEqual(runner.verify_probe(json.dumps(record)), record)

    def test_duplicate_or_non_object_rejected(self):
        checks = sorted(runner.EXPECTED)
        for payload in ([], dict(testHost="isolated_kestrel", passed=len(checks), results=checks[:-1] + [checks[0]])):
            with self.subTest(payload=payload), self.assertRaises(ValueError):
                runner.verify_probe(json.dumps(payload))

    @unittest.skipIf(os.name == "nt", "The fake executable uses a POSIX shebang")
    def test_restore_failure_stops_before_build_and_probe(self):
        with tempfile.TemporaryDirectory(dir=RUNNER.resolve().parents[4]) as tmp:
            root = Path(tmp)
            fake = root / "dotnet"
            fake.write_text('#!/bin/sh\ncase "$1" in\n  --version) echo 10.0.403 ;;\n'
                            '  restore) exit 23 ;;\n  *) exit 99 ;;\nesac\n', encoding="utf-8")
            fake.chmod(0o700)
            out = root / "evidence"
            result = subprocess.run([sys.executable, str(RUNNER), "--out", str(out)],
                                    env=dict(os.environ, PATH=f"{root}{os.pathsep}{os.environ['PATH']}"),
                                    capture_output=True, text=True, timeout=15)
            self.assertEqual(result.returncode, 1)
            report = json.loads((out / "result.json").read_text(encoding="utf-8"))
            self.assertEqual(report["sdk"], "10.0.403")
            self.assertEqual(set(report["stages"]), {"sdk", "restore"})
            self.assertEqual(report["stages"]["restore"]["exitCode"], 23)
            self.assertIsNone(report["probe"])


if __name__ == "__main__":
    unittest.main()
