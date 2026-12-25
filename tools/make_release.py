# Packs the release for players, all four episodes in one archive: dist/FearsToFathomVR-v<version>.zip
# Build the plugin for every episode first (build.cmd "<game folder>").
# Usage: python -I tools/make_release.py BepInEx_win_x64_5.4.23.2.zip com.valvesoftware.unity.openvr-1.1.4.tgz openvr_api.dll [translation archives of Episodes 1 - 3]
#   openvr_api.dll: x64, from github.com/ValveSoftware/openvr (bin/win64), for Episode 1
#   The translation archives go in unchanged; they must be the ones that release/install.ps1 knows by their SHA-256.
import hashlib
import os
import re
import sys
import tarfile
import zipfile

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
# the folder names are the titles in release/install.ps1
EPISODES = {1: ("Episode 1 - Home Alone", "Fears To Fathom_Data"),
            2: ("Episode 2 - Norwood Hitchhike", "Fears To Fathom - Norwood Hitchhike_Data"),
            3: ("Episode 3 - Carson House", "Fears To Fathom - Carson House_Data"),
            4: ("Episode 4 - Ironbark Lookout", "Fears to Fathom - Ironbark Lookout_Data")}
VALVE = {"package/Runtime/x64/XRSDKOpenVR.dll": "Plugins/x86_64/XRSDKOpenVR.dll",
         "package/Runtime/x64/openvr_api.dll": "Plugins/x86_64/openvr_api.dll",
         "package/Runtime/UnitySubsystemsManifest.json": "UnitySubsystems/XRSDKOpenVR/UnitySubsystemsManifest.json"}
BOM = b"\xef\xbb\xbf"    # Windows PowerShell 5 and old Notepad need it for the Russian text


def read(*path):
    with open(os.path.join(ROOT, *path), "rb") as f:
        return f.read()


def crlf(b):
    return b.replace(b"\r\n", b"\n").replace(b"\n", b"\r\n")


def text(b):
    return BOM + crlf(b[len(BOM):] if b.startswith(BOM) else b)


def main(bepinex, openvr, openvr_api, *translations):
    version = re.search(rb'BepInPlugin\([^)]*"([\d.]+)"\)', read("src", "FTFVR", "Plugin.cs")).group(1).decode()
    files = {}
    for n in ("Install.cmd", "Uninstall.cmd"):
        files[n] = crlf(read("release", n))
    files["README.txt"] = text(read("release", "README.txt"))
    files["installer/install.ps1"] = text(read("release", "install.ps1"))
    files["installer/ep1-vr.txt"] = crlf(read("release", "ep1-vr.txt"))
    for n in sorted(os.listdir(os.path.join(ROOT, "release", "licenses"))):
        files["licenses/" + n] = read("release", "licenses", n)
    with zipfile.ZipFile(bepinex) as z:
        loader = {i.filename: z.read(i) for i in z.infolist() if not i.is_dir()}
    with tarfile.open(openvr) as t:
        valve = {dst: t.extractfile(src).read() for src, dst in VALVE.items()}
    with open(openvr_api, "rb") as f:
        valve1 = {"Plugins/openvr_api.dll": f.read()}
    for id, (title, data) in EPISODES.items():
        game = "game/" + title + "/"
        for n, b in loader.items():
            files[game + n] = b
        for n, b in (valve1 if id == 1 else valve).items():
            files[game + data + "/" + n] = b
        dll = read("dist", "ep%d" % id, "BepInEx", "plugins", "FTFVR", "FTFVR.dll")
        if version.encode("utf-16-le") not in dll and version.encode() not in dll:
            raise SystemExit("dist/ep%d is not version %s: build it again" % (id, version))
        files[game + "BepInEx/plugins/FTFVR/FTFVR.dll"] = dll

    script = files["installer/install.ps1"].decode("utf-8")
    for t in translations:
        with open(t, "rb") as f:
            if hashlib.file_digest(f, "sha256").hexdigest() not in script:
                raise SystemExit("install.ps1 does not know this archive: " + t)

    out = os.path.join(ROOT, "dist", "FearsToFathomVR-v" + version + ".zip")
    with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED) as z:
        for n, b in files.items():
            z.writestr(n, b)
        for t in translations:
            z.write(t, "translation/" + os.path.basename(t), zipfile.ZIP_STORED)
    print(out, os.path.getsize(out), "bytes,", len(files) + len(translations), "files")


if __name__ == "__main__":
    main(*sys.argv[1:])
