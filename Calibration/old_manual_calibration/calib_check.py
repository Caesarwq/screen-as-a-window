"""After entering the Iriun settings again: is the old calibration still valid?

1. Open charuco_screen_1920x1080.png full screen on the laptop.
2. python calib_check.py            (if the camera number is different: python calib_check.py 0)
3. Take 10 views with SPACE: 40-70 cm away, most tilted by 30-45 degrees, from different directions.
4. c = show the result | u = delete the last view | q = quit

It only estimates the focal length again and does NOT change camera_calib.json.
The image on the right is undistorted: straight edges should look straight.
"""
import json
import os
import sys

import cv2
import numpy as np


def estimate_focal(obj, img, size, K, dist):
    """Centre and distortion fixed; only fx, fy are free."""
    flags = (cv2.CALIB_USE_INTRINSIC_GUESS | cv2.CALIB_FIX_PRINCIPAL_POINT | cv2.CALIB_FIX_TANGENT_DIST
             | cv2.CALIB_FIX_K1 | cv2.CALIB_FIX_K2 | cv2.CALIB_FIX_K3)
    rms, K2, _, _, _ = cv2.calibrateCamera(obj, img, size, K.copy(), dist.copy(), flags=flags)
    return rms, K2[0, 0], K2[1, 1]


def main():
    c = json.load(open(os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "camera_calib.json")))
    K, dist = np.array(c["K"], np.float64), np.array(c["dist"], np.float64)
    size = (c["image_width"], c["image_height"])
    b = c["board"]
    board = cv2.aruco.CharucoBoard((b["squares_x"], b["squares_y"]), b["square_mm"], b["marker_mm"],
                                   cv2.aruco.getPredefinedDictionary(getattr(cv2.aruco, b["dict"])))
    detector = cv2.aruco.CharucoDetector(board)
    cap = cv2.VideoCapture(int(sys.argv[1]) if len(sys.argv) > 1 else 1, cv2.CAP_DSHOW)
    cap.set(cv2.CAP_PROP_FRAME_WIDTH, size[0])
    cap.set(cv2.CAP_PROP_FRAME_HEIGHT, size[1])
    m1, m2 = cv2.initUndistortRectifyMap(K, dist, None, K, size, cv2.CV_16SC2)
    obj, img = [], []
    print(__doc__)
    while True:
        ok, f = cap.read()
        if not ok:
            print("could not read a frame"); break
        if (f.shape[1], f.shape[0]) != size:
            print("Resolution differs from the calibration:", f.shape); break
        cc, ci, _, _ = detector.detectBoard(cv2.cvtColor(f, cv2.COLOR_BGR2GRAY))
        n = 0 if ci is None else len(ci)
        u = cv2.remap(f, m1, m2, cv2.INTER_LINEAR)
        cv2.putText(f, f"corners: {n}   views: {len(obj)}/10", (20, 40), cv2.FONT_HERSHEY_SIMPLEX, 1,
                    (0, 255, 0) if n >= 12 else (0, 0, 255), 2)
        cv2.imshow("left: raw | right: undistorted", cv2.resize(np.hstack([f, u]), None, fx=0.7, fy=0.7))
        k = cv2.waitKey(1) & 0xFF
        if k == ord("q"):
            break
        if k == ord("u") and obj:
            obj.pop(); img.pop()
        if k == ord(" ") and n >= 12:
            o, i = board.matchImagePoints(cc, ci)
            obj.append(o.astype(np.float32)); img.append(i.astype(np.float32))
            print("view", len(obj))
        if k == ord("c"):
            if len(obj) < 8:
                print("At least 8 views are needed."); continue
            rms, fx, fy = estimate_focal(obj, img, size, K, dist)
            d = 100 * ((fx + fy) / (K[0, 0] + K[1, 1]) - 1)
            good = abs(d) < 1.0 and rms < 0.6
            print(f"fx {K[0, 0]:.1f} -> {fx:.1f}   difference {d:+.2f}%   RMS {rms:.3f} px")
            print("RESULT: the calibration is VALID" if good else
                  "RESULT: the focal length does not match. Check the focus setting or calibrate again with calibrate_camera.py.")
    cap.release()
    cv2.destroyAllWindows()


if __name__ == "__main__":
    main()
