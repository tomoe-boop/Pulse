"""Package the same portable Pulse binary that the Windows workflow tests."""
from pathlib import Path
import os
import hashlib
import urllib.request
import shutil
import struct
import subprocess
import xml.etree.ElementTree as ET

root = Path(__file__).resolve().parent.parent
# Only the build machine fetches PawnIO. Pulse Setup runs entirely offline.
driver = root / "artifacts/PawnIO_setup.exe"
expected = "1f519a22e47187f70a1379a48ca604981c4fcf694f4e65b734aaa74a9fba3032"
if not driver.exists():
    url = "https://github.com/namazso/PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe"
    with urllib.request.urlopen(url, timeout=60) as response:
        payload = response.read(3410961)
    if hashlib.sha256(payload).hexdigest() != expected:
        raise ValueError("Unexpected PawnIO package")
    driver.write_bytes(payload)
if hashlib.sha256(driver.read_bytes()).hexdigest() != expected:
    raise ValueError("Cached PawnIO package does not match the pinned release")

subprocess.run(["dotnet", "build", "installer/Pulse.SetupSupport.csproj", "-c", "Release", "-p:RestoreLockedMode=true"],
               cwd=root, check=True)
version = ET.parse(root / "Pulse.csproj").findtext(".//Version")
exe = (root / "artifacts/publish/Pulse.exe").read_bytes()
# .NET single-file apphost marker. The offset just before it locates the bundle
# header. Use the actual ID so cleanup never needs a wildcard for .net/Pulse.
marker = bytes.fromhex("8b1202b96a612038727b930214d7a03213f5b9e6efae3318ee3b2dce24b36aae")
offset, = struct.unpack_from("<Q", exe, exe.index(marker) - 8)
major, minor, count, size = struct.unpack_from("<IIIB", exe, offset)
if major != 6 or size != 12 or not count:
    raise ValueError("Check the installed SDK's .NET bundle format before packaging.")
bundle = exe[offset + 13:offset + 13 + size].decode("ascii")
compiler = os.environ.get("MAKENSIS") or shutil.which("makensis")
if not compiler and os.name == "nt":
    compiler = str(Path(os.environ["ProgramFiles(x86)"]) / "NSIS/makensis.exe")
if not compiler:
    raise SystemExit("Install NSIS 3 and add makensis to PATH.")
prefix = "/" if os.name == "nt" else "-"
subprocess.run([compiler, prefix + "INPUTCHARSET", "UTF8", prefix + "DVERSION=" + version,
                prefix + "DBUNDLE=" + bundle, "Pulse.nsi"], cwd=root / "installer", check=True)
