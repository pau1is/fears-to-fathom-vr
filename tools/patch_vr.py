# Turns on Unity's built-in (legacy) VR in Fears to Fathom Episode 1 (Unity 2018.4):
#  * globalgamemanagers: BuildSettings.enabledVRDevices = ["Oculus", "OpenVR", "None"] (backup: globalgamemanagers.novr.bak)
#  * boot.config: vr-enabled=1                                           (backup: boot.config.novr.bak)
#  * Plugins/openvr_api.dll
#
# Episodes 2 - 4 (Unity 2019.3+, no built-in VR): installs Valve's OpenVR XR plugin (com.valvesoftware.unity.openvr, Runtime folder)
#  * <Data>/Plugins/x86_64/XRSDKOpenVR.dll + openvr_api.dll
#  * <Data>/UnitySubsystems/XRSDKOpenVR/UnitySubsystemsManifest.json   (Unity registers the subsystems; the mod starts them)
# Usage:
#   python -I tools/patch_vr.py "D:\...\Fears to Fathom - Episode 1" path\to\openvr_api.dll
#   python -I tools/patch_vr.py "D:\...\Fears to Fathom - Episode 2" --xr path\to\openvr-xr-package\Runtime
#   python -I tools/patch_vr.py "D:\...\Fears to Fathom - Ironbark Lookout" --meta path\to\com.unity.xr.oculus\Runtime path\to\newer\OVRPlugin.dll   (Meta Horizon Link without SteamVR)
#   python -I tools/patch_vr.py "D:\...\Fears to Fathom - Episode N" --restore
import os
import shutil
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from serialized_file import SerializedFile, read_string_array, write_string_array  # noqa: E402

# The first one that works: Meta Horizon Link directly (needs OVRPlugin.dll), else SteamVR. Without "None" in the list Unity ignores "-vrmode None".
DEVICES = ["Oculus", "OpenVR", "None"]


def data_dir(game):
    for n in os.listdir(game):
        if n.endswith("_Data") and os.path.isfile(os.path.join(game, n, "globalgamemanagers")):
            return os.path.join(game, n)
    raise SystemExit("no *_Data/globalgamemanagers in " + game)


def backup(path):
    bak = path + ".novr.bak"
    if not os.path.exists(bak):
        shutil.copy2(path, bak)
    return bak


def patch(game, openvr_dll):
    d = data_dir(game)
    ggm = os.path.join(d, "globalgamemanagers")
    bak = backup(ggm)
    f = SerializedFile(open(bak, "rb").read())  # always patch from the original
    bs = f.find(141)[0]  # BuildSettings
    b = bs.data
    p = 0
    for _ in range(2):  # scenes, preloadedPlugins
        _, p = read_string_array(b, p)
    old, q = read_string_array(b, p)
    bs.data = b[:p] + write_string_array(DEVICES) + b[q:]
    open(ggm, "wb").write(f.save())
    check = SerializedFile(open(ggm, "rb").read()).find(141)[0].data
    print("enabledVRDevices:", old, "->", read_string_array(check, p)[0])

    bc = os.path.join(d, "boot.config")
    backup(bc)
    lines = open(bc, encoding="utf-8").read().splitlines()
    lines = [l for l in lines if not l.startswith("vr-enabled=")] + ["vr-enabled=1"]
    open(bc, "w", encoding="utf-8", newline="\n").write("\n".join(lines) + "\n")
    print("boot.config: vr-enabled=1")

    plugins = os.path.join(d, "Plugins")
    os.makedirs(plugins, exist_ok=True)
    shutil.copy2(openvr_dll, os.path.join(plugins, "openvr_api.dll"))
    print("copied openvr_api.dll ->", plugins)


XR_FILES = [("x64/XRSDKOpenVR.dll", "Plugins/x86_64/XRSDKOpenVR.dll"),
            ("x64/openvr_api.dll", "Plugins/x86_64/openvr_api.dll"),
            ("UnitySubsystemsManifest.json", "UnitySubsystems/XRSDKOpenVR/UnitySubsystemsManifest.json")]

# Meta Horizon Link without SteamVR (Episodes 2-4): Unity's Oculus XR plugin (com.unity.xr.oculus, Runtime folder), 1.12.1 for Episodes 2 and 3, 3.4.1 for Episode 4
META_FILES = [("x64/OculusXRPlugin.dll", "Plugins/x86_64/OculusXRPlugin.dll"),
              ("x64/OVRPlugin.dll", "Plugins/x86_64/OVRPlugin.dll"),
              ("UnitySubsystemsManifest.json", "UnitySubsystems/OculusXRPlugin/UnitySubsystemsManifest.json")]


def patch_xr(game, runtime, files=XR_FILES):
    d = data_dir(game)
    for src, dst in files:
        dst = os.path.join(d, dst)
        os.makedirs(os.path.dirname(dst), exist_ok=True)
        shutil.copy2(os.path.join(runtime, src), dst)
        print("copied", src, "->", dst)


def restore(game):
    d = data_dir(game)
    for _, dst in XR_FILES + META_FILES:
        dst = os.path.join(d, dst)
        if os.path.exists(dst):
            os.remove(dst)
            print("removed", dst)
    for n in ("globalgamemanagers", "boot.config"):
        bak = os.path.join(d, n + ".novr.bak")
        if os.path.exists(bak):
            shutil.copy2(bak, os.path.join(d, n))
            print("restored", n)
    dll = os.path.join(d, "Plugins", "openvr_api.dll")
    if os.path.exists(dll):
        os.remove(dll)
        print("removed", dll)


if __name__ == "__main__":
    if len(sys.argv) < 3:
        raise SystemExit(__doc__ or "usage: patch_vr.py GAME_DIR (OPENVR_DLL | --restore)")
    if sys.argv[2] == "--restore":
        restore(sys.argv[1])
    elif sys.argv[2] == "--xr":
        patch_xr(sys.argv[1], sys.argv[3])
    elif sys.argv[2] == "--meta":
        patch_xr(sys.argv[1], sys.argv[3], META_FILES)
        if len(sys.argv) > 4:   # newer OVRPlugin.dll: the ones in 1.12.1 and 3.4.1 do not know the Quest 3 controllers
            shutil.copy2(sys.argv[4], os.path.join(data_dir(sys.argv[1]), META_FILES[1][1]))
            print("copied", sys.argv[4], "->", META_FILES[1][1])
    else:
        patch(sys.argv[1], sys.argv[2])
