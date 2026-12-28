"""CSE 462 - guided camera calibration (ChArUco).

    python guided_calibration.py                    move the phone, the program takes the views
    python guided_calibration.py --cam 0            if the camera number is different
    python guided_calibration.py --width-mm 344.2   another laptop: visible screen width (mm)

It opens the board on the laptop screen itself. A view is taken when the image is sharp and still
and also adds a new region or tilt. When the whole grid is green, it computes the result.
Keys: SPACE take by hand | u delete the last view | c compute now | q cancel

Results go to Calibration/runs/<date>/. The calibration used by the program changes only if you
confirm at the end. The old one is not deleted; to switch between them: select_calibration.py
Lock focus and exposure FIRST: if they change, the calibration changes too.
"""
import argparse
import json
import os
import sys
import time

import cv2
import numpy as np

import select_calibration

HERE = os.path.dirname(os.path.abspath(__file__))

SX, SY, SQ_PX = 7, 5, 200                 # board: 7 x 5 squares, one square is 200 screen pixels
W, H = 1280, 720
GX, GY, CELL_MIN = 8, 5, 5                # coverage grid and minimum points per cell
TILTS = ["front", "left", "right", "top", "bottom"]
TILT_MIN, TILT_DEG = 4, 20                # minimum views from each direction, minimum tilt in degrees
MIN_CORNERS, MIN_VIEWS, MAX_VIEWS = 12, 20, 70
STILL_PX, STILL_FRAMES = 0.8, 5           # stillness: mean shift per corner

DICT = cv2.aruco.getPredefinedDictionary(cv2.aruco.DICT_5X5_100)


def make_board(square_mm):
    return cv2.aruco.CharucoBoard((SX, SY), square_mm, square_mm * 22 / 30, DICT)


def board_image(sw, sh):
    img = make_board(30.0).generateImage((SX * SQ_PX, SY * SQ_PX), marginSize=0, borderBits=1)
    page = np.full((sh, sw), 205, np.uint8)             # not pure white: avoids glare in the camera
    x, y = (sw - img.shape[1]) // 2, (sh - img.shape[0]) // 2
    page[y:y + img.shape[0], x:x + img.shape[1]] = np.where(img > 127, 205, 0)
    return cv2.cvtColor(page, cv2.COLOR_GRAY2BGR), x


class Finder:
    """Finds the board corners. Rejects them if they do not fit one flat board (a copy on another screen)."""

    def __init__(self, board):
        self.board, self.det, self.square = board, cv2.aruco.CharucoDetector(board), board.getSquareLength()

    def __call__(self, gray):
        cc, ci, _, _ = self.det.detectBoard(gray)
        if ci is None or len(ci) < 6:
            return None, None
        cc = np.asarray(cc, np.float32).reshape(-1, 1, 2)
        ci = np.asarray(ci, np.int32).reshape(-1, 1)
        o, i = self.board.matchImagePoints(cc, ci)
        o, i = np.asarray(o, np.float32).reshape(-1, 3), np.asarray(i, np.float32).reshape(-1, 2)
        h, ok = cv2.findHomography(o[:, :2], i, cv2.RANSAC, 4.0)
        if h is None or ok.mean() < 0.9:
            return None, None
        ok = ok.ravel() > 0
        return o[ok], i[ok]


def tilt_of(o, i):
    """How the image plane is tilted against the board: 0 front, 1-4 looking from the left, right, top, bottom.

    Only the direction of the optical axis counts. Sliding the phone sideways without turning it is not a tilt:
    such views say almost nothing about the focal length.
    """
    k0 = np.array([[W * 0.7, 0, W / 2], [0, W * 0.7, H / 2], [0, 0, 1]])
    ok, r, _ = cv2.solvePnP(o, i, k0, None)
    if not ok:
        return 0
    x, y, z = cv2.Rodrigues(r)[0][2]                    # optical axis in board coordinates (y points down)
    if np.degrees(np.arccos(np.clip(z, -1, 1))) < TILT_DEG:
        return 0
    return (1 if x > 0 else 2) if abs(x) >= abs(y) else (3 if y > 0 else 4)


def cells(i):
    return np.clip((i[:, 0] * GX / W).astype(int), 0, GX - 1), np.clip((i[:, 1] * GY / H).astype(int), 0, GY - 1)


class Session:
    def __init__(self):
        self.obj, self.img, self.tilt = [], [], []

    def grid(self):
        g = np.zeros((GY, GX), int)
        for i in self.img:
            x, y = cells(i)
            np.add.at(g, (y, x), 1)
        return g

    def tilts(self):
        return [self.tilt.count(k) for k in range(5)]

    def useful(self, i, t):
        x, y = cells(i)
        return (self.grid()[y, x] < CELL_MIN).sum() >= 1 or self.tilts()[t] < TILT_MIN

    def add(self, o, i, t):
        self.obj.append(o); self.img.append(i); self.tilt.append(t)

    def undo(self):
        if self.obj:
            self.obj.pop(); self.img.pop(); self.tilt.pop()

    def done(self):
        return len(self.obj) >= MIN_VIEWS and self.grid().min() >= CELL_MIN and min(self.tilts()) >= TILT_MIN

    def hint(self):
        g = self.grid()
        if g.min() < CELL_MIN:
            corner = [(0, 0, "TOP LEFT"), (0, GX - 1, "TOP RIGHT"), (GY - 1, 0, "BOTTOM LEFT"), (GY - 1, GX - 1, "BOTTOM RIGHT")]
            for y, x, name in corner:
                if g[y, x] < CELL_MIN:
                    return f"Move the board to the {name} corner of the image"
            return "Move the board to the red cells"
        for k, n in enumerate(self.tilts()):
            if n < TILT_MIN:
                return "View the board straight on" if k == 0 else f"Go to the {TILTS[k].upper()} and turn the phone towards the board"
        return "A few more views" if len(self.obj) < MIN_VIEWS else "Done"


# ------------------------------------------------------------------ computation and testing
def calib(obj, img):
    o = [x.reshape(-1, 1, 3) for x in obj]
    i = [x.reshape(-1, 1, 2) for x in img]
    rms, k, d, r, t, std, _, per = cv2.calibrateCameraExtended(o, i, (W, H), None, None)
    return rms, k, d.ravel()[:5], r, t, std.ravel(), per.ravel()


def residuals(obj, img, k, d, rv, tv):
    return [i - cv2.projectPoints(o, r, t, k, d)[0].reshape(-1, 2) for o, i, r, t in zip(obj, img, rv, tv)]


def holdout(obj, img, folds=5):
    """Calibrate with 80% of the views, measure the error on the 20% it has NEVER seen."""
    n, e = len(obj), []
    for f in range(folds):
        test = [j for j in range(n) if j % folds == f]
        train = [j for j in range(n) if j % folds != f]
        _, k, d, *_ = calib([obj[j] for j in train], [img[j] for j in train])
        for j in test:
            _, r, t = cv2.solvePnP(obj[j], img[j], k, d)
            e.append(img[j] - cv2.projectPoints(obj[j], r, t, k, d)[0].reshape(-1, 2))
    return float(np.sqrt((np.concatenate(e) ** 2).sum(1).mean()))


def rays(k, d):
    u, v = np.meshgrid(np.linspace(0, W - 1, 33), np.linspace(0, H - 1, 19))
    p = np.stack([(u.ravel() - k[0, 2]) / k[0, 0], (v.ravel() - k[1, 2]) / k[1, 1]], 1)
    x = p.copy()
    k1, k2, p1, p2, k3 = d
    for _ in range(80):
        r2 = (x ** 2).sum(1)
        q = 1 + r2 * (k1 + r2 * (k2 + r2 * k3))
        dx = np.stack([2 * p1 * x[:, 0] * x[:, 1] + p2 * (r2 + 2 * x[:, 0] ** 2),
                       p1 * (r2 + 2 * x[:, 1] ** 2) + 2 * p2 * x[:, 0] * x[:, 1]], 1)
        x += 0.7 * ((p - dx) / q[:, None] - x)
    r = np.c_[x, np.ones(len(x))]
    return r / np.linalg.norm(r, axis=1, keepdims=True), (u, v)


def model_difference(k1, d1, k2, d2):
    """How differently do two calibrations map the same pixel to a direction? (px; a small common rotation is removed)"""
    a, _ = rays(k1, d1)
    b, _ = rays(k2, d2)
    u, _, vt = np.linalg.svd(a.T @ b)
    r = u @ np.diag([1, 1, np.linalg.det(u @ vt)]) @ vt
    e = np.linalg.norm(a - b @ r.T, axis=1) * k1[0, 0]
    return float(np.median(e)), float(e.max())


def zones(img, res):
    p, e = np.concatenate(img), (np.concatenate(res) ** 2).sum(1)
    r = np.hypot(p[:, 0] - W / 2, p[:, 1] - H / 2) / np.hypot(W / 2, H / 2)
    out = []
    for name, lo, hi in (("center", 0, .4), ("middle", .4, .7), ("corner", .7, 1.01)):
        m = (r >= lo) & (r < hi)
        out.append((name, int(m.sum()), float(np.sqrt(e[m].mean())) if m.any() else float("nan")))
    return out


def solve(s, square_mm):
    obj, img = list(s.obj), list(s.img)
    rms, k, d, rv, tv, std, per = calib(obj, img)
    keep = per <= max(1.0, 3 * np.median(per))          # blurred or misread view
    if not keep.all() and keep.sum() >= 10:
        obj = [o for o, q in zip(obj, keep) if q]
        img = [i for i, q in zip(img, keep) if q]
        rms, k, d, rv, tv, std, per = calib(obj, img)
    res = residuals(obj, img, k, d, rv, tv)
    return dict(rms=float(rms), K=k, dist=d, std=std, per=per, obj=obj, img=img, res=res, square=square_mm,
                dropped=int((~keep).sum()) if keep.sum() >= 10 else 0, holdout=holdout(obj, img), zones=zones(img, res),
                tilts=s.tilts(), grid=s.grid())


def save(q, folder, width_mm):
    os.makedirs(folder, exist_ok=True)
    k, d = q["K"], q["dist"]
    data = {"image_width": W, "image_height": H, "K": k.tolist(), "fx": k[0, 0], "fy": k[1, 1], "cx": k[0, 2],
            "cy": k[1, 2], "dist": d.tolist(), "rms_px": q["rms"], "per_view_error_px": q["per"].tolist(),
            "num_views": len(q["obj"]),
            "board": {"squares_x": SX, "squares_y": SY, "square_mm": q["square"], "marker_mm": q["square"] * 22 / 30,
                      "dict": "DICT_5X5_100"},
            "date": time.strftime("%Y-%m-%d %H:%M:%S"),
            "holdout_rms_px": q["holdout"], "std": dict(zip(["fx", "fy", "cx", "cy", "k1", "k2", "p1", "p2", "k3"], q["std"][:9].tolist())),
            "zone_rms_px": {n: e for n, _, e in q["zones"]}, "screen_width_mm": width_mm}
    with open(os.path.join(folder, "camera_calib.json"), "w") as f:
        json.dump(data, f, indent=2)
    np.savez_compressed(os.path.join(folder, "points.npz"), n=[len(o) for o in q["obj"]],
                        obj=np.concatenate(q["obj"]), img=np.concatenate(q["img"]), res=np.concatenate(q["res"]))
    cv2.imwrite(os.path.join(folder, "coverage.png"), coverage_picture(q))


def coverage_picture(q):
    """All collected points + error arrows enlarged 30 times"""
    v = np.full((H, W, 3), 255, np.uint8)
    for x in range(1, GX):
        cv2.line(v, (x * W // GX, 0), (x * W // GX, H), (225, 225, 225), 1)
    for y in range(1, GY):
        cv2.line(v, (0, y * H // GY), (W, y * H // GY), (225, 225, 225), 1)
    for p, e in zip(np.concatenate(q["img"]), np.concatenate(q["res"])):
        a = tuple(int(c) for c in p)
        cv2.line(v, a, tuple(int(c) for c in p + 30 * e), (60, 60, 210), 1, cv2.LINE_AA)
        cv2.circle(v, a, 2, (170, 90, 20), -1, cv2.LINE_AA)
    cv2.rectangle(v, (0, 0), (W - 1, H - 1), (120, 120, 120), 1)
    return v


def report(q, old):
    k, d, s = q["K"], q["dist"], q["std"]
    print("\n================ CALIBRATION RESULT ================")
    print(f"Views: {len(q['obj'])}   points: {sum(map(len, q['obj']))}   dropped views: {q['dropped']}")
    print(f"fx = {k[0, 0]:.2f} +- {s[0]:.2f}    fy = {k[1, 1]:.2f} +- {s[1]:.2f}   (pixels)")
    print(f"cx = {k[0, 2]:.2f} +- {s[2]:.2f}    cy = {k[1, 2]:.2f} +- {s[3]:.2f}")
    print("k1 k2 p1 p2 k3 =", np.array2string(d, precision=4, suppress_small=True))
    checks = [("RMS error", q["rms"], 0.5, "project target"),
              ("Error on unseen views", q["holdout"], 0.6, "not overfitted?"),
              ("Error at image corners", q["zones"][2][2], 0.6, "does the window bend?")]
    good = True
    for name, v, lim, why in checks:
        ok = v < lim
        good &= bool(ok)
        print(f"  [{'OK' if ok else 'BAD'}] {name:<26} {v:.3f} px  (limit {lim})  {why}")
    if old:
        m, x = model_difference(np.array(old["K"]), np.array(old["dist"][:5]), k, d)
        print(f"  Difference from the calibration in use: median {m:.2f} px, max {x:.2f} px")
        q["diff"] = (m, x)
        change = 100 * (k[0, 0] / old["K"][0][0] - 1)
        if abs(change) > 1:
            print(f"  [WARNING] The focal length changed by {change:+.1f}%: check the focus setting and repeat")
    print("RESULT:", "RELIABLE" if good else "REPEAT IT (take more corner and tilted views)")
    return good


# ------------------------------------------------------------------ screen
def hide_board(frame, o, i, square):
    """If the board stays readable in the preview, the phone also sees its copy on the second display: paint over it."""
    if i is None or len(i) < 4:
        return cv2.blur(frame, (31, 31))
    v = frame.copy()
    h, _ = cv2.findHomography(o[:, :2], i, cv2.RANSAC, 4.0)
    if h is None:
        return cv2.blur(frame, (31, 31))
    e, w, b = square * 0.4, SX * square, SY * square
    q = cv2.perspectiveTransform(np.float32([[[-e, -e], [w + e, -e], [w + e, b + e], [-e, b + e]]]), h)[0]
    if np.abs(q).max() > 1e5:
        return cv2.blur(frame, (31, 31))
    cv2.fillConvexPoly(v, q.astype(np.int32), (170, 150, 120))
    return v


def draw(frame, s, i, still, msg):
    v = frame.copy()
    g, over = s.grid(), v.copy()
    for y in range(GY):
        for x in range(GX):
            full = g[y, x] >= CELL_MIN
            a, b = (x * W // GX, y * H // GY), ((x + 1) * W // GX, (y + 1) * H // GY)
            cv2.rectangle(over, a, b, (70, 170, 60) if full else (50, 50, 200), -1)
            cv2.rectangle(v, a, b, (90, 90, 90), 1)
    v = cv2.addWeighted(over, 0.22, v, 0.78, 0)
    if i is not None:
        for p in i:
            cv2.circle(v, (int(p[0]), int(p[1])), 5, (0, 255, 0) if still else (0, 200, 255), 2)
    cv2.rectangle(v, (0, 0), (W, 84), (20, 20, 20), -1)
    cv2.putText(v, msg or s.hint(), (16, 36), cv2.FONT_HERSHEY_SIMPLEX, 1.0, (255, 255, 255), 2, cv2.LINE_AA)
    t = "  ".join(f"{n} {min(c, TILT_MIN)}/{TILT_MIN}" for n, c in zip(TILTS, s.tilts()))
    cv2.putText(v, f"views {len(s.obj)}   cells {(g >= CELL_MIN).sum()}/{GX * GY}   tilt: {t}", (16, 72),
                cv2.FONT_HERSHEY_SIMPLEX, 0.7, (200, 220, 255), 2, cv2.LINE_AA)
    return v


def displays():
    if os.name != "nt":
        return 1920, 1080, 1
    import ctypes
    try:
        ctypes.windll.shcore.SetProcessDpiAwareness(2)      # otherwise Windows scaling enlarges the board
    except Exception:
        ctypes.windll.user32.SetProcessDPIAware()
    m = ctypes.windll.user32.GetSystemMetrics
    return m(0), m(1), m(80)


def beep(good=True):
    if os.name == "nt":
        import winsound
        winsound.MessageBeep(winsound.MB_OK if good else winsound.MB_ICONHAND)


def open_camera(cam):
    cap = cv2.VideoCapture(cam, cv2.CAP_DSHOW) if os.name == "nt" else cv2.VideoCapture(cam)
    cap.set(cv2.CAP_PROP_FRAME_WIDTH, W); cap.set(cv2.CAP_PROP_FRAME_HEIGHT, H)
    cap.set(cv2.CAP_PROP_AUTOFOCUS, 0)
    return cap


def collect(cap, finder, show=None, wait=lambda: 255):
    s, prev, still, last, msg, msg_until, bad = Session(), None, 0, 0.0, "", 0.0, 0
    while True:
        ok, frame = cap.read()
        if not ok:
            bad += 1
            if bad > 60:
                return s if len(s.obj) >= 10 else None
            continue
        bad = 0
        if frame.shape[1] != W or frame.shape[0] != H:
            sys.exit(f"The camera gives {frame.shape[1]}x{frame.shape[0]}, it must be 1280x720.")
        o, i = finder(cv2.cvtColor(frame, cv2.COLOR_BGR2GRAY))
        now = time.time()
        if i is None or len(i) < MIN_CORNERS:
            prev, still = None, 0
        else:
            cur = {tuple(a): b for a, b in zip(o[:, :2].round(2).tolist(), i)}
            common = [np.linalg.norm(cur[a] - prev[a]) for a in cur if prev and a in prev]
            still = still + 1 if len(common) >= MIN_CORNERS - 3 and np.mean(common) < STILL_PX else 0
            prev = cur
        key = wait()
        ready = still >= STILL_FRAMES
        if key == ord("q"):
            return None
        if key == ord("u"):
            s.undo()
        if key == ord("c") and len(s.obj) >= 10:
            return s
        take = False
        if i is not None and len(i) >= MIN_CORNERS:
            t = tilt_of(o, i)
            take = (ready and s.useful(i, t)) or key == ord(" ")
        if take:
            s.add(o, i, t); still = 0
            msg, msg_until = f"VIEW {len(s.obj)} TAKEN", now + 0.5
            beep()
        if show:
            show(draw(hide_board(frame, o, i, finder.square), s, i, ready, msg if now < msg_until else ("" if i is not None else "No board: " + s.hint())))
        if s.done() or len(s.obj) >= MAX_VIEWS:
            return s


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--cam", type=int, default=1)
    ap.add_argument("--width-mm", type=float, default=381.9, help="visible screen width (mm)")
    a = ap.parse_args()
    sw, sh, monitors = displays()
    if sw < SX * SQ_PX or sh < SY * SQ_PX:
        sys.exit(f"Screen is {sw}x{sh}: the board does not fit, at least {SX * SQ_PX}x{SY * SQ_PX} is needed.")
    square = SQ_PX * a.width_mm / sw
    print(f"Screen {sw}x{sh}, {a.width_mm} mm  ->  one board square is {square:.2f} mm")
    page, margin = board_image(sw, sh)
    cap = open_camera(a.cam)
    if not cap.isOpened():
        sys.exit("Could not open the camera. Is Iriun running? Is another program using it? Try --cam 0 or 2.")
    cv2.namedWindow("board", cv2.WINDOW_NORMAL)
    cv2.moveWindow("board", 0, 0)
    cv2.setWindowProperty("board", cv2.WND_PROP_FULLSCREEN, cv2.WINDOW_FULLSCREEN)
    cv2.imshow("board", page)
    if monitors > 1:
        cv2.namedWindow("camera", cv2.WINDOW_NORMAL)
        cv2.resizeWindow("camera", W, H)
        cv2.moveWindow("camera", sw + 40, 40)

    def show(v):
        if monitors > 1:
            cv2.imshow("camera", v)
        else:                                    # single display: preview in the empty strip beside the board
            w = margin - 16
            small = cv2.resize(v, (w, w * H // W), interpolation=cv2.INTER_AREA)
            p = page.copy()
            p[20:20 + small.shape[0], sw - w - 8:sw - 8] = small
            cv2.imshow("board", p)

    s = collect(cap, Finder(make_board(square)), show, lambda: cv2.waitKey(1) & 0xFF)
    cap.release()
    cv2.destroyAllWindows()
    if s is None:
        sys.exit("Cancelled, nothing was changed.")
    print("Computing...")
    q = solve(s, square)
    cur = os.path.join(HERE, "camera_calib.json")
    old = json.load(open(cur)) if os.path.exists(cur) else None
    good = report(q, old)
    folder = os.path.join(HERE, "runs", time.strftime("%Y%m%d_%H%M%S"))
    save(q, folder, a.width_mm)
    print("Saved:", folder)
    if not good:
        print("The calibration in use was not changed.")
        return
    if input("\nUse this calibration in the program? (y / n): ").strip().lower() != "y":
        print("The calibration in use was not changed. To switch later: 2_SELECT_CALIBRATION.bat")
        return
    select_calibration.activate(os.path.join(folder, "camera_calib.json"))


if __name__ == "__main__":
    main()
