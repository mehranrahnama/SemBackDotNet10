#!/usr/bin/env python3
"""Restore/build the real project and run the isolated Stage111 Kestrel probe.

Use a disposable checkout. This does not launch the SemBack entry point, run
migrations, or contact external services other than the chosen NuGet source.
"""
import argparse
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import time

EXPECTED = {
    "challenge_preserved", "forbid_preserved", "ticket_missing_registration",
    "report_partial_registration", "unknown_route_preserved", "unrelated_controller_preserved",
    "no_factory_resolution_for_unavailable_report", "model_binding_preserved",
    "configured_report_executes", "only_valid_report_executes",
}


def verify_probe(text):
    record = json.loads(text)
    if not isinstance(record, dict):
        raise ValueError("Probe output must be a JSON object")
    checks = record.get("results")
    if (record.get("testHost") != "isolated_kestrel" or record.get("passed") != len(EXPECTED)
            or not isinstance(checks, list) or not all(isinstance(x, str) for x in checks)
            or len(checks) != len(EXPECTED) or set(checks) != EXPECTED):
        raise ValueError("Probe output does not match the declared check set")
    return record


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", type=Path, required=True, help="new evidence directory outside the project")
    parser.add_argument("--source", type=Path, help="local directory of NuGet packages; omit for configured NuGet sources")
    parser.add_argument("--timeout", type=int, default=300, help="per-step timeout in seconds")
    args = parser.parse_args()
    stage = Path(__file__).resolve().parent
    project = stage.parents[2]
    out = args.out.resolve()
    if out.is_relative_to(project) or out.exists():
        parser.error("--out must be a new path outside the project")
    if args.timeout < 1:
        parser.error("--timeout must be positive")
    if args.source and not args.source.is_dir():
        parser.error("--source must be an existing directory")
    out.mkdir(parents=True)
    probe = stage / "AvailabilityChecks.csproj"
    env = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1",
               DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE="true", MSBUILDDISABLENODEREUSE="1",
               NUGET_PACKAGES=str(out / "packages"), NUGET_SCRATCH=str(out / "scratch"))
    for key in ("DOTNET_STARTUP_HOOKS", "DOTNET_ADDITIONAL_DEPS", "DOTNET_SHARED_STORE",
                "CORECLR_ENABLE_PROFILING", "CORECLR_PROFILER", "CORECLR_PROFILER_PATH"):
        env.pop(key, None)
    summary = {"scope": "project_build_and_isolated_kestrel", "sdk": None,
               "productionEntryPointStarted": False, "stages": {}, "probe": None}

    def run(name, command):
        start = time.monotonic()
        path = out / (name + ".log")
        status = "failed"
        code = None
        with path.open("wb") as log:
            try:
                result = subprocess.run(command, cwd=project, env=env, stdout=log,
                                        stderr=subprocess.STDOUT, timeout=args.timeout, check=False)
                code = result.returncode
                status = "passed" if code == 0 else "failed"
            except subprocess.TimeoutExpired:
                status = "timed_out"
            except OSError:
                status = "could_not_start"
        summary["stages"][name] = {"status": status, "exitCode": code,
                                    "elapsedSeconds": round(time.monotonic() - start, 2)}
        return path if status == "passed" else None

    try:
        sdk_log = run("sdk", ["dotnet", "--version"])
        if sdk_log is None:
            return 1
        summary["sdk"] = sdk_log.read_text(encoding="utf-8", errors="replace").strip()
        if not re.fullmatch(r"10\.\d+\.\d+(?:[-+][\w.+-]+)?", summary["sdk"]):
            summary["stages"]["sdk"]["status"] = "unexpected_sdk"
            return 1
        restore = ["dotnet", "restore", str(probe), "--disable-parallel"]
        if args.source:
            restore += ["--source", str(args.source.resolve()), "-p:NuGetAudit=false"]
        if run("restore", restore) is None:
            return 1
        if run("build", ["dotnet", "build", str(probe), "-c", "Release", "--no-restore",
                         "-m:1", "-p:UseSharedCompilation=false"]) is None:
            return 1
        result = run("kestrel", ["dotnet", str(stage / "bin/Release/net10.0/AvailabilityChecks.dll")])
        if result is None:
            return 1
        try:
            summary["probe"] = verify_probe(result.read_text(encoding="utf-8"))
        except (ValueError, UnicodeError):
            summary["stages"]["kestrel"]["status"] = "invalid_result"
            return 1
        return 0
    finally:
        (out / "result.json").write_text(json.dumps(summary, indent=2) + "\n", encoding="utf-8")
        print(out / "result.json")


if __name__ == "__main__":
    sys.exit(main())
