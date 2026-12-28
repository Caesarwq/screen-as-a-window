"""Sets the Iriun camera sliders (ISO, exposure, focus) to the same values every time.

    python iriun_settings.py apply    every time: moves the sliders to the saved positions and checks them
    python iriun_settings.py save     set the sliders on the phone by hand, then run this: reads their positions

The phone must be connected by USB with "USB debugging" on, unlocked and sideways.
"""
import glob
import json
import os
import re
import shutil
import subprocess
import sys
import time
import zlib

import numpy as np

PKG = "com.jacksoftw.webcam"
HERE = os.path.dirname(os.path.abspath(__file__))
STEPS = os.path.join(HERE, "iriun_settings.json")

# Positions in the Iriun interface on a 2400x1080 screen (with the right menu scrolled to the bottom)
SCREEN = (2400, 1080)
ICON_X = 2213
SLIDERS = [("ISO", 475), ("Exposure", 607), ("Focus", 1013)]     # name, y of the icon
BAR_Y, BAR_X0, BAR_X1 = 955, 445, 2183                          # position of the slider
TOL = 3                                                        # accepted deviation (pixels)


def running_adb():
    """The adb running now (usually Iriun's). We use it so that Iriun does not lose its connection."""
    if os.name != "nt":
        return None
    r = subprocess.run(["powershell", "-NoProfile", "-Command",
                        "(Get-Process adb -ErrorAction SilentlyContinue | Select-Object -First 1).Path"],
                       capture_output=True, text=True)
    p = r.stdout.strip()
    return p if p and os.path.exists(p) else None


def all_adbs():
    x = os.path.expandvars
    cands = [running_adb(), shutil.which("adb"),
             x(r"%LOCALAPPDATA%\Android\Sdk\platform-tools\adb.exe"),
             x(r"%LOCALAPPDATA%\Microsoft\WinGet\Links\adb.exe"),
             *glob.glob(x(r"%LOCALAPPDATA%\Microsoft\WinGet\Packages\Google.PlatformTools*\platform-tools\adb.exe")),
             *glob.glob(r"C:\Program Files\WinGet\Packages\Google.PlatformTools*\platform-tools\adb.exe"),
             r"C:\Program Files (x86)\Iriun Webcam\adb.exe"]
    out = []
    for p in cands:
        if p and os.path.exists(p) and p not in out:
            out.append(p)
    return out


class Retry(Exception):
    """Temporary problem (slow phone, missed touch...): worth trying again from the start."""


class Phone:
    WAIT = 30                       # time to wait for the cable or the permission (s)

    def __init__(self):
        adbs = all_adbs()
        if not adbs:
            sys.exit("adb was not found. Is Iriun installed on the computer?")
        self.cmd = [adbs[0]]
        end, said = time.time() + self.WAIT, None
        while True:
            usb = self.devices()
            ready = [x for x, state in usb if state == "device"]
            if len(ready) == 1:
                self.serial = ready[0]
                print("Phone connected (USB).")
                return
            if len(ready) > 1:
                sys.exit(f"More than one phone is connected: {ready}. Leave only one plugged in.")
            msg = ("Accept the 'Allow USB debugging' prompt on the phone..." if usb
                   else "Phone not found: plug in the USB cable and turn on 'USB debugging'...")
            if msg != said:
                print(msg)
                said = msg
            if time.time() > end:
                sys.exit("No phone was found. Unplug the cable, plug it in and run this again.")
            time.sleep(1)

    def devices(self):
        rows = [l.split() for l in self.run("devices").splitlines() if "\t" in l]
        return [(x[0], x[1]) for x in rows if ":" not in x[0] and "_adb-tls" not in x[0]]

    def run(self, *args):
        try:
            r = subprocess.run([*self.cmd, *args], capture_output=True, text=True, timeout=20)
        except subprocess.TimeoutExpired:
            return "timeout"
        return r.stdout + r.stderr

    def shell(self, *args):
        try:
            r = subprocess.run([*self.cmd, "-s", self.serial, "shell", *map(str, args)],
                               capture_output=True, text=True, timeout=20)
        except subprocess.TimeoutExpired:
            raise Retry("the phone did not answer")
        out = r.stdout + r.stderr
        if "INJECT_EVENTS" in out:
            sys.exit("The phone does not allow touches from the computer.\nCommand: " + " ".join(map(str, args)) + "\n" + out.strip())
        if r.returncode != 0 or "SecurityException" in out:
            raise Retry("the phone rejected the command: " + out.strip()[:150])
        return out

    def look(self):
        """Reads only the needed rows of the screen (much faster than a full image).
        Returns: (x of the slider knob or None, names of the yellow, i.e. selected, icons)"""
        w, h = SCREEN
        bands = [(BAR_Y - 20, 41)] + [(y - 10, 21) for _, y in SLIDERS]
        f = "/data/local/tmp/iriun_settings.raw"
        cut = "; ".join(f"tail -c +{17 + y * w * 4} {f} | head -c {n * w * 4}" for y, n in bands)
        r = subprocess.run([*self.cmd, "-s", self.serial, "exec-out",
                            f"screencap {f}; (head -c 16 {f}; {cut}) | gzip -1"], capture_output=True)
        try:
            raw = zlib.decompress(r.stdout, 31)
        except zlib.error:
            raise Retry("could not read the screen: " + r.stdout[:100].decode(errors="replace"))
        if len(raw) != 16 + sum(n for _, n in bands) * w * 4:
            raise Retry("the screen image arrived incomplete")
        size = tuple(int(v) for v in np.frombuffer(raw[:8], "<u4"))
        if size != SCREEN:
            raise Retry(f"screen is {size[0]}x{size[1]}, expected {w}x{h}: turn the phone sideways and keep Iriun in front")
        img = np.frombuffer(raw[16:], np.uint8).reshape(-1, w, 4)[:, :, :3].astype(int)
        knob, k = find_knob(img[:41]), 41
        active = []
        for name, _ in SLIDERS:
            c = img[k:k + 21, ICON_X - 40:ICON_X + 40]
            k += 21
            if ((c[..., 0] > 110) & (c[..., 1] > 90) & (c[..., 0] - c[..., 2] > 60)).sum() > 15:
                active.append(name)
        return knob, active

    def swipe(self, x1, y1, x2, y2, ms):
        self.shell("input", "swipe", round(x1), round(y1), round(x2), round(y2), ms)

    def open_iriun(self):
        if PKG in self.shell("dumpsys window | grep mCurrentFocus || true"):
            return
        # --user 0: leave the Samsung Secure Folder / Dual Messenger profiles alone, or a SecurityException is raised.
        if PKG not in self.shell("pm", "list", "packages", "--user", "0", PKG):
            sys.exit(f"Iriun ({PKG}) was not found on the phone.")
        self.shell("input", "keyevent", "KEYCODE_WAKEUP")
        self.shell("monkey", "-p", PKG, "-c", "android.intent.category.LAUNCHER", "1")
        for _ in range(20):
            time.sleep(0.5)
            if PKG in self.shell("dumpsys window | grep mCurrentFocus || true"):
                time.sleep(2)
                return
        raise Retry("Iriun did not open: unlock the phone")

    def wait_slider(self, name, seconds):
        """Waits until the right slider is open. Returns: (resting position of the knob or None, selected icons)"""
        end = time.time() + seconds
        knob, active = self.look()
        while True:
            if knob is not None and active == [name]:
                last = knob
                knob, active = self.look()          # two equal readings mean that the knob has stopped
                if knob is not None and abs(knob - last) <= 1:
                    return knob, active
            elif time.time() >= end:
                return None, active
            else:
                time.sleep(0.1)
                knob, active = self.look()

    def open_slider(self, name):
        """Taps the icon to open the slider; the yellow icon shows that the right slider is open."""
        y = dict(SLIDERS)[name]
        knob, active = self.wait_slider(name, 0)
        for _ in range(4):
            if knob is not None:
                return knob
            others = [n for n in active if n != name]
            if name == "Focus" and others:
                # An open slider covers the focus icon: close it first by tapping its own icon.
                self.shell("input", "tap", ICON_X, dict(SLIDERS)[others[0]])
                end = time.time() + 2
                while self.look()[1] and time.time() < end:
                    time.sleep(0.1)
            self.shell("input", "tap", ICON_X, y)
            # On a slow phone the slider opens late. Tapping again too early closes it: wait first.
            knob, active = self.wait_slider(name, 2.0)
        raise Retry(f"the {name} slider did not open (selected: {active})")

    def set_slider(self, name, target):
        """Moves the knob to the target. It reads the screen and corrects in every round, so the start position does not matter."""
        x = self.open_slider(name)
        away = -200 if target > (BAR_X0 + BAR_X1) / 2 else 200
        bias = 0
        for _ in range(8):
            # Pull it away first: this leaves auto mode and makes every attempt the same length.
            self.swipe(x, BAR_Y, np.clip(target + away, BAR_X0, BAR_X1), BAR_Y, 250)
            a = self.wait_slider(name, 1.0)[0]
            if a is None:
                x = self.open_slider(name)
                continue
            self.swipe(a, BAR_Y, target + bias, BAR_Y, 350)
            x = self.wait_slider(name, 1.0)[0]
            if x is None:
                x = self.open_slider(name)
            err = target - x
            if abs(err) <= TOL:
                return x
            # If the touch was missed, the knob does not move: do not shift the target as if it were a measurement error.
            bias = float(np.clip(bias + err, -40, 40)) if abs(err) < 60 else 0
        raise Retry(f"{name} did not reach the target (target {target}, now {x})")

    def restart_iriun(self):
        self.shell("am", "force-stop", PKG)
        time.sleep(1)


def find_knob(band):
    """White round knob: the columns that are white over almost the whole height."""
    col = (band.min(axis=2) > 235).sum(axis=0)
    xs = np.flatnonzero(col[BAR_X0 - 25:BAR_X1 + 5] >= 28) + BAR_X0 - 25
    if not 15 <= len(xs) <= 45 or xs[-1] - xs[0] > 45:
        return None
    return int(round((xs[0] + xs[-1]) / 2))


def prepare(ph):
    ph.open_iriun()
    ph.swipe(ICON_X, 753, ICON_X, 218, 200)     # scroll the right menu to the bottom
    time.sleep(0.6)


def record(ph):
    prepare(ph)
    d = {name: ph.open_slider(name) for name, _ in SLIDERS}
    with open(STEPS, "w") as f:
        json.dump({"screen": SCREEN, "sliders": d}, f, indent=2)
    print("Saved:", ", ".join(f"{k} {v}" for k, v in d.items()))


ATTEMPTS = 6


def apply(ph):
    d = json.load(open(STEPS)) if os.path.exists(STEPS) else {}
    if "sliders" not in d:
        sys.exit("Set the values on the phone by hand first, then run:  python iriun_settings.py save")
    todo = dict(d["sliders"])                      # a slider that is in place leaves the list and is not touched again
    for k in range(1, ATTEMPTS + 1):
        try:
            if k in (4, 6):                         # still failing: restart Iriun; this resets the settings
                print("  Restarting Iriun...")
                ph.restart_iriun()
                todo = dict(d["sliders"])
            prepare(ph)
            for name in list(todo):
                x = ph.set_slider(name, todo[name])
                print(f"  {name}: target {todo.pop(name)}, actual {x}")
            # Final check: look at all three again
            for name, target in d["sliders"].items():
                x = ph.open_slider(name)
                if abs(x - target) > TOL:
                    todo[name] = target
            if not todo:
                print("DONE, all three settings are in place and checked.")
                return
            print("  Settings that moved during the check:", ", ".join(todo))
        except Retry as e:
            print(f"  Attempt {k}/{ATTEMPTS}: {e}. Trying again...")
            time.sleep(min(k, 3) * 0.7)
    sys.exit("FAILED. Is the phone sideways and unlocked, with Iriun in front? Then run this again.")


if __name__ == "__main__":
    mode = sys.argv[1] if len(sys.argv) > 1 else ""
    if mode not in ("save", "apply"):
        sys.exit(__doc__)
    t0 = time.time()
    phone = Phone()
    try:
        record(phone) if mode == "save" else apply(phone)
    except Retry as e:
        sys.exit(f"Failed: {e}. Try again.")
    print(f"Time: {time.time() - t0:.1f} s")
