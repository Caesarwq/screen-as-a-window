"""CSE 462 - choose the calibration that the program uses.

    python select_calibration.py        shows the list, choose by number

No calibration is ever deleted: if the one in use is not in the list, it is first backed up to saved/.
"""
import glob
import json
import os
import shutil
import sys
import time

HERE = os.path.dirname(os.path.abspath(__file__))
UNITY = os.path.join(HERE, "..", "ScreenAsWindow")
ACTIVE = os.path.join(HERE, "camera_calib.json")
SAVED = os.path.join(HERE, "saved")
RUNS = os.path.join(HERE, "runs")


def targets():
    """Places the program reads from: the Unity project and the built exe"""
    dirs = [os.path.join(UNITY, "Assets", "StreamingAssets"),
            os.path.join(UNITY, "Builds", "ScreenAsWindow_Data", "StreamingAssets")]
    return [os.path.join(d, "camera_calib.json") for d in dirs if os.path.isdir(d)]


def load(path):
    with open(path, encoding="utf-8") as f:
        return json.load(f)


def key(path):
    c = load(path)
    return json.dumps([c["K"], c["dist"], c["image_width"], c["image_height"]])


def everything():
    files = sorted(glob.glob(os.path.join(SAVED, "*.json"))) + sorted(glob.glob(os.path.join(RUNS, "*", "camera_calib.json")))
    out, seen = [], set()
    for f in files:
        k = key(f)
        if k not in seen:
            seen.add(k)
            out.append(f)
    return out


def name(path):
    return os.path.basename(os.path.dirname(path)) if path.startswith(RUNS) else os.path.splitext(os.path.basename(path))[0]


def keep_current():
    """Back up the calibration in use if it is not saved anywhere"""
    if os.path.exists(ACTIVE) and key(ACTIVE) not in {key(f) for f in everything()}:
        os.makedirs(SAVED, exist_ok=True)
        dst = os.path.join(SAVED, time.strftime("backup_%Y%m%d_%H%M%S.json"))
        shutil.copy(ACTIVE, dst)
        print("Previous calibration backed up:", os.path.basename(dst))


def activate(path):
    want = key(path)
    keep_current()
    for t in [ACTIVE] + targets():
        shutil.copy(path, t)
        if key(t) != want:
            sys.exit("COULD NOT COPY: " + t)
    print("The program now uses:", name(path))
    print("If ScreenAsWindow is running, close it and open it again.")


def main():
    keep_current()
    files = everything()
    now = key(ACTIVE) if os.path.exists(ACTIVE) else None
    print("\nSaved calibrations:\n")
    for n, f in enumerate(files, 1):
        c = load(f)
        print(f" {'>>' if key(f) == now else '  '} {n}) {name(f)}\n        {c['date'][:16]}   {c['num_views']} views   RMS {c['rms_px']:.3f} px   fx {c['fx']:.1f}")
    print("\n >> : in use now")
    a = input("\nWhich one should be used? (number, empty = no change): ").strip()
    if not a:
        print("No change.")
    elif a.isdigit() and 1 <= int(a) <= len(files):
        activate(files[int(a) - 1])
    else:
        print("There is no such number. No change.")


if __name__ == "__main__":
    main()
