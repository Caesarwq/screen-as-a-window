"""Iriun ayarlari yeniden girildikten sonra: eski kalibrasyon hala gecerli mi?

1. charuco_screen_1920x1080.png'yi laptop ekraninda tam ekran ac.
2. python calib_check.py            (kamera numarasi farkliysa: python calib_check.py 0)
3. SPACE ile 10 kare al: 40-70 cm, cogu 30-45 derece egik, farkli yonlerden.
4. c = sonucu goster | u = son kareyi sil | q = cik

Sadece odak uzakligini yeniden kestirir, camera_calib.json'u DEGISTIRMEZ.
Sag taraftaki goruntu distorsiyonu duzeltilmis halidir: duz kenarlar duz gorunmeli.
"""
import json
import os
import sys

import cv2
import numpy as np


def estimate_focal(obj, img, size, K, dist):
    """Merkez ve distorsiyon sabit; yalniz fx, fy serbest."""
    flags = (cv2.CALIB_USE_INTRINSIC_GUESS | cv2.CALIB_FIX_PRINCIPAL_POINT | cv2.CALIB_FIX_TANGENT_DIST
             | cv2.CALIB_FIX_K1 | cv2.CALIB_FIX_K2 | cv2.CALIB_FIX_K3)
    rms, K2, _, _, _ = cv2.calibrateCamera(obj, img, size, K.copy(), dist.copy(), flags=flags)
    return rms, K2[0, 0], K2[1, 1]


def main():
    c = json.load(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "camera_calib.json")))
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
            print("kare okunamadi"); break
        if (f.shape[1], f.shape[0]) != size:
            print("Cozunurluk kalibrasyondan farkli:", f.shape); break
        cc, ci, _, _ = detector.detectBoard(cv2.cvtColor(f, cv2.COLOR_BGR2GRAY))
        n = 0 if ci is None else len(ci)
        u = cv2.remap(f, m1, m2, cv2.INTER_LINEAR)
        cv2.putText(f, f"corners: {n}   kare: {len(obj)}/10", (20, 40), cv2.FONT_HERSHEY_SIMPLEX, 1,
                    (0, 255, 0) if n >= 12 else (0, 0, 255), 2)
        cv2.imshow("sol: ham | sag: duzeltilmis", cv2.resize(np.hstack([f, u]), None, fx=0.7, fy=0.7))
        k = cv2.waitKey(1) & 0xFF
        if k == ord("q"):
            break
        if k == ord("u") and obj:
            obj.pop(); img.pop()
        if k == ord(" ") and n >= 12:
            o, i = board.matchImagePoints(cc, ci)
            obj.append(o.astype(np.float32)); img.append(i.astype(np.float32))
            print("kare", len(obj))
        if k == ord("c"):
            if len(obj) < 8:
                print("En az 8 kare gerekli."); continue
            rms, fx, fy = estimate_focal(obj, img, size, K, dist)
            d = 100 * ((fx + fy) / (K[0, 0] + K[1, 1]) - 1)
            good = abs(d) < 1.0 and rms < 0.6
            print(f"fx {K[0, 0]:.1f} -> {fx:.1f}   fark %{d:+.2f}   RMS {rms:.3f} px")
            print("SONUC: kalibrasyon GECERLI" if good else
                  "SONUC: odak tutmadi. Netlik degerini kontrol et ya da calibrate_camera.py ile yeniden kalibre et.")
    cap.release()
    cv2.destroyAllWindows()


if __name__ == "__main__":
    main()
