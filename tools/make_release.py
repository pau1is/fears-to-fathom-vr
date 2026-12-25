# Packs the Episode 4 release for players: dist/FearsToFathomVR-Ironbark-Lookout-v<version>.zip
# Build the plugin first (build.cmd "<Ironbark Lookout folder>").
# Usage: python -I tools/make_release.py BepInEx_win_x64_5.4.23.2.zip com.valvesoftware.unity.openvr-1.1.4.tgz
import os
import re
import sys
import tarfile
import zipfile

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DATA = "game/Fears to Fathom - Ironbark Lookout_Data/"
VALVE = {"package/Runtime/x64/XRSDKOpenVR.dll": "Plugins/x86_64/XRSDKOpenVR.dll",
         "package/Runtime/x64/openvr_api.dll": "Plugins/x86_64/openvr_api.dll",
         "package/Runtime/UnitySubsystemsManifest.json": "UnitySubsystems/XRSDKOpenVR/UnitySubsystemsManifest.json"}


def read(*path):
    with open(os.path.join(ROOT, *path), "rb") as f:
        return f.read()


def crlf(b):
    return b.replace(b"\r\n", b"\n").replace(b"\n", b"\r\n")


def main(bepinex, openvr):
    version = re.search(rb'BepInPlugin\([^)]*"([\d.]+)"\)', read("src", "FTFVR", "Plugin.cs")).group(1).decode()
    files = {}
    for n in ("Install.cmd", "Uninstall.cmd"):
        files[n] = crlf(read("release", n))
    # with a BOM: Windows PowerShell 5 and old Notepad need it for the Russian text
    files["README.txt"] = b"\xef\xbb\xbf" + crlf(read("release", "README.txt"))
    files["installer/install.ps1"] = b"\xef\xbb\xbf" + crlf(read("release", "install.ps1"))
    for n in sorted(os.listdir(os.path.join(ROOT, "release", "licenses"))):
        files["licenses/" + n] = read("release", "licenses", n)
    with zipfile.ZipFile(bepinex) as z:
        for i in z.infolist():
            if not i.is_dir():
                files["game/" + i.filename] = z.read(i)
    with tarfile.open(openvr) as t:
        for src, dst in VALVE.items():
            files[DATA + dst] = t.extractfile(src).read()
    files["game/BepInEx/plugins/FTFVR/FTFVR.dll"] = read("dist", "ep4", "BepInEx", "plugins", "FTFVR", "FTFVR.dll")

    out = os.path.join(ROOT, "dist", "FearsToFathomVR-Ironbark-Lookout-v" + version + ".zip")
    with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED) as z:
        for n, b in files.items():
            z.writestr(n, b)
    print(out, os.path.getsize(out), "bytes,", len(files), "files")


if __name__ == "__main__":
    main(*sys.argv[1:3])
