"""Publish checksums separately from binaries. No file uploads or execution."""
import hashlib
import json
import os
from pathlib import Path
import subprocess
import xml.etree.ElementTree as ET

root = Path(__file__).resolve().parents[1]
def command(*args):
    return subprocess.check_output(args, cwd=root, text=True).strip()

def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()

if command("git", "status", "--porcelain", "--untracked-files=no"):
    raise SystemExit("Tracked changes do not match HEAD")
out = root / "artifacts" / "verification"
out.mkdir(exist_ok=True)
files = ["artifacts/PawnIO_setup.exe", "artifacts/Pulse-Setup.exe", "artifacts/publish/Pulse.exe",
         "installer/bin/Release/net472/Pulse.SetupSupport.exe",
         "installer/bin/Release/net472/Pulse.SetupSupport.exe.config"]
hashes = {Path(p).name: digest(root / p) for p in files}
locks = ["packages.lock.json", "installer/packages.lock.json"]
report = {
    "version": ET.parse(root / "Pulse.csproj").findtext(".//Version"),
    "commit": command("git", "rev-parse", "HEAD"),
    "run": os.getenv("GITHUB_RUN_ID", "local"),
    "dotnet_sdk": command("dotnet", "--version"),
    "authenticode": "unsigned",
    "sha256": hashes,
    "nuget": {p: json.loads((root / p).read_text(encoding="utf-8-sig"))["dependencies"] for p in locks}
}
(out / "build.json").write_text(json.dumps(report, indent=2)+"\n", encoding="utf-8")
checks = "".join(f"{h}  {name}\n" for name,h in hashes.items())
(out / "SHA256SUMS.txt").write_text(checks, encoding="utf-8")
print(report["commit"], checks, sep="\n")
