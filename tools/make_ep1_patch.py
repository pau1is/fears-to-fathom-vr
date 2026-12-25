# Writes release/ep1-vr.txt: what the installer changes in Episode 1's globalgamemanagers to turn on Unity's built-in VR
# (enabledVRDevices = Oculus, OpenVR, None), as offsets and bytes, so that it needs neither Python nor the game's file in the archive.
# Usage: python -I tools/make_ep1_patch.py "<Episode 1 folder>\Fears To Fathom_Data\globalgamemanagers"   (the game's own file)
import hashlib
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from patch_vr import DEVICES  # noqa: E402
from serialized_file import SerializedFile, read_string_array, write_string_array  # noqa: E402


def main(path):
    old = open(path, "rb").read()
    f = SerializedFile(old)
    if f.save() != old:
        raise SystemExit("this file can't be rewritten byte by byte")
    bs = f.find(141)[0]  # BuildSettings
    start = f.data_offset + bs.start
    b, p = bs.data, 0
    for _ in range(2):  # scenes, preloadedPlugins
        _, p = read_string_array(b, p)
    devices, q = read_string_array(b, p)
    if devices:
        raise SystemExit("VR is already on in this file: " + str(devices))
    bs.data = b[:p] + write_string_array(DEVICES) + b[q:]
    new = f.save()
    at, n = start + p + 4, len(new) - len(old)     # behind the (changed) number of devices
    rest = new[:at] + new[at + n:]
    if len(rest) != len(old) or n % 8:
        raise SystemExit("the change is more than an insertion")
    lines = ["old " + hashlib.sha256(old).hexdigest(), "new " + hashlib.sha256(new).hexdigest(), "insert %d %s" % (at, new[at:at + n].hex())]
    i = 0
    while i < len(old):
        if old[i] == rest[i]:
            i += 1
            continue
        j = i
        while j < len(old) and old[j] != rest[j]:
            j += 1
        lines.append("set %d %s" % (i, rest[i:j].hex()))
        i = j
    out = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "release", "ep1-vr.txt")
    with open(out, "w", newline="\n") as t:
        t.write("\n".join(lines) + "\n")
    print(out, len(lines), "lines")


if __name__ == "__main__":
    main(sys.argv[1])
