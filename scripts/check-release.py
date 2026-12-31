#!/usr/bin/env python3
"""Check an explicit P11 backend checkout and run both Unity suites before release."""
import argparse
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import xml.etree.ElementTree as ET


APP = Path(__file__).resolve().parents[1]
GENERATED = Path("Assets/P11/Protocol/Generated")


def verify_clients(parent):
    # The upstream generator expects clients/desktop. Keep it away from both working trees.
    with tempfile.TemporaryDirectory(prefix="p11-api-") as directory:
        root = Path(directory)
        out = root / "clients/desktop" / GENERATED
        out.mkdir(parents=True)
        generator = Path("scripts/app/gen-api.mjs")
        (root / generator).parent.mkdir(parents=True)
        shutil.copyfile(parent / generator, root / generator)
        shutil.copytree(parent / "openapi", root / "openapi")
        subprocess.run(["node", str(root / generator)], check=True)
        subprocess.run(["protoc", "-I", "proto", f"--csharp_out={out}",
                        "proto/p11/live/v1/live.proto"], cwd=parent, check=True)
        stale = [file for file in ("Live.cs", "P11Rest.g.cs")
                 if (out / file).read_bytes() != (APP / GENERATED / file).read_bytes()]
        if stale:
            raise SystemExit("Backend and app differ in " + ", ".join(stale) +
                             ". Verify the paired revisions before regenerating.")
        print("Both generated clients match.", flush=True)


def check_result(xml):
    result = ET.parse(xml).getroot()
    count = int(result.get("total", 0))
    if (result.tag != "test-run" or result.get("result") != "Passed" or count < 1
            or int(result.get("passed", 0)) != count
            or any(int(result.get(field, 0)) for field in ("failed", "inconclusive", "skipped"))):
        raise SystemExit(f"Incomplete or failing suite. Inspect {xml}")
    print(f"{xml.stem} passed all {count} tests.", flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("backend", type=Path)
    parser.add_argument("--results", type=Path, default=APP / "Builds/Checks")
    args = parser.parse_args()
    version = (APP / "ProjectSettings/ProjectVersion.txt").read_text().splitlines()[0].split()[1]
    unity = Path(os.environ.get("UNITY", f"/Applications/Unity/Hub/Editor/{version}/Unity.app/Contents/MacOS/Unity"))
    if not unity.is_file() or not os.access(unity, os.X_OK):
        raise SystemExit(f"Unity {version} required. Set UNITY to its executable.")
    verify_clients(args.backend.resolve())
    args.results.mkdir(parents=True, exist_ok=True)
    results = Path(tempfile.mkdtemp(prefix="run-", dir=args.results.resolve()))
    print(f"Test logs and results in {results}", flush=True)
    for suite in ("EditMode", "PlayMode"):
        xml = results / f"{suite}.xml"
        log = results / f"{suite}.log"
        run = subprocess.run([str(unity), "-batchmode", "-nographics", "-projectPath", str(APP),
                              "-runTests", "-testPlatform", suite, "-testResults", str(xml),
                              "-logFile", str(log)], timeout=1800)
        if run.returncode or not xml.is_file():
            raise SystemExit(f"{suite} did not complete successfully. Inspect {log}")
        check_result(xml)


if __name__ == "__main__":
    main()
