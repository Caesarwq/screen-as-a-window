"""
CSE462 - Adim 1b: ChArUco ile canli kamera kalibrasyonu.

Cikti: camera_calib.json  (K, dist, RMS, goruntu boyutu) -> Unity tarafi bunu okuyacak.

Kullanim:
    python calibrate_camera.py --cam 1 --width 1280 --height 720 --square 30.0
    python calibrate_camera.py --cam http://KULLANICI:SIFRE@192.168.x.x:4444/video/mjpeg --square 30.0

Tuslar:
    SPACE : o anki kareyi kaydet (yeterli kose bulunduysa)
    c     : kalibrasyonu calistir ve kaydet
    u     : son kaydedilen kareyi geri al
    x     : son kalibrasyondaki en kotu 3 kareyi sil (sonra tekrar c'ye bas)
    q/ESC : cik

Iyi kalibrasyon icin (hedef RMS < 0.5 px):
  * Tahtayi duz bir yuzeye (karton/kitap kapagi) yapistir, bukulmesin.
  * 20-30 kare al: goruntunun HER yerinde (koseler dahil), farkli egimlerde
    (~30-45 derece), farkli uzakliklarda. Hep ortada-dik tutma.
  * Bulanik kare alma; isik bol olsun.
  * Otomatik odak/pozlama KAPALI olmali (script deniyor; kamera desteklemiyorsa
    surucu/uygulamadan kapat). Projede de AYNI cozunurluk ve odak kullanilmali.
"""
import argparse
import json
import os
import shutil
import time

import cv2
import numpy as np

ap = argparse.ArgumentParser()
ap.add_argument("--cam", default="1", help="kamera numarasi (1) veya akis adresi (http://...:4444/video/mjpeg)")
ap.add_argument("--width", type=int, default=1280)
ap.add_argument("--height", type=int, default=720)
ap.add_argument("--squares_x", type=int, default=7)
ap.add_argument("--squares_y", type=int, default=5)
ap.add_argument("--square", type=float, default=30.0, help="olculen kare kenari (mm)")
ap.add_argument("--marker", type=float, default=None, help="marker kenari (mm), varsayilan square*22/30")
ap.add_argument("--min_corners", type=int, default=12)
HERE = os.path.dirname(os.path.abspath(__file__))
UNITY_DIR = os.path.join(HERE, "..", "ScreenAsWindow", "Assets", "StreamingAssets")
ap.add_argument("--out", default=os.path.join(HERE, "camera_calib.json"))
args = ap.parse_args()

marker_mm = args.marker if args.marker else args.square * 22.0 / 30.0
dictionary = cv2.aruco.getPredefinedDictionary(cv2.aruco.DICT_5X5_100)
board = cv2.aruco.CharucoBoard((args.squares_x, args.squares_y), args.square, marker_mm, dictionary)
detector = cv2.aruco.CharucoDetector(board)

if args.cam.isdigit():
    cap = cv2.VideoCapture(int(args.cam), cv2.CAP_DSHOW)   # Windows webcam / sanal kamera
    cap.set(cv2.CAP_PROP_FRAME_WIDTH, args.width)
    cap.set(cv2.CAP_PROP_FRAME_HEIGHT, args.height)
    cap.set(cv2.CAP_PROP_AUTOFOCUS, 0)          # otomatik odak kapat (destekleniyorsa)
    cap.set(cv2.CAP_PROP_AUTO_EXPOSURE, 0.25)   # DShow'da "manual" anlamina gelir
else:
    # Telefon IP kamera akisi (Android IP Camera). Cozunurluk ve odak uygulamadan ayarlanir.
    cap = cv2.VideoCapture(args.cam)
if not cap.isOpened():
    raise SystemExit("Kamera acilamadi. --cam indeksini kontrol et.")

obj_points, img_points = [], []
image_size = None
last_per_view = []


def run_calibration():
    global last_per_view
    if len(obj_points) < 10:
        print(f"[!] En az 10 kare gerekli (su an {len(obj_points)}).")
        return
    flags = 0
    rms, K, dist, rvecs, tvecs = cv2.calibrateCamera(obj_points, img_points, image_size, None, None, flags=flags)

    # kare basina hata: kotu kareleri gormek icin
    per_view = []
    for o, i, r, t in zip(obj_points, img_points, rvecs, tvecs):
        proj, _ = cv2.projectPoints(o, r, t, K, dist)
        per_view.append(float(np.sqrt(np.mean(np.sum((proj.reshape(-1, 2) - i.reshape(-1, 2)) ** 2, axis=1)))))

    print("\n===== KALIBRASYON SONUCU =====")
    print(f"Kare sayisi : {len(obj_points)}")
    print(f"RMS hata    : {rms:.4f} px   ({'OK' if rms < 0.5 else 'HEDEF USTU - kotu kareleri sil/tekrar cek'})")
    print("K =\n", np.array2string(K, precision=3, suppress_small=True))
    print("dist =", np.array2string(dist.ravel(), precision=5))
    last_per_view = per_view
    worst = np.argsort(per_view)[::-1][:5]
    print("En kotu 5 kare (index: hata px):", [(int(w), round(per_view[w], 3)) for w in worst])

    data = {
        "image_width": image_size[0],
        "image_height": image_size[1],
        "K": K.tolist(),
        "fx": K[0, 0], "fy": K[1, 1], "cx": K[0, 2], "cy": K[1, 2],
        "dist": dist.ravel().tolist(),   # k1, k2, p1, p2, k3
        "rms_px": rms,
        "per_view_error_px": per_view,
        "num_views": len(obj_points),
        "board": {"squares_x": args.squares_x, "squares_y": args.squares_y,
                  "square_mm": args.square, "marker_mm": marker_mm, "dict": "DICT_5X5_100"},
        "date": time.strftime("%Y-%m-%d %H:%M:%S"),
    }
    with open(args.out, "w") as f:
        json.dump(data, f, indent=2)
    print(f"Kaydedildi -> {args.out}\n")
    if os.path.isdir(UNITY_DIR):
        shutil.copy(args.out, os.path.join(UNITY_DIR, "camera_calib.json"))
        print("Unity projesine de kopyalandi.")


print("SPACE: kare kaydet | c: kalibre et | u: son kareyi geri al | x: en kotu 3 kareyi sil | q: cik")
while True:
    ok, frame = cap.read()
    if not ok:
        break
    gray = cv2.cvtColor(frame, cv2.COLOR_BGR2GRAY)
    image_size = (gray.shape[1], gray.shape[0])
    ch_corners, ch_ids, m_corners, m_ids = detector.detectBoard(gray)
    # OpenCV 5.1 dizileri (N,2)/(N,) seklinde donduruyor; 4.x/5.0 (N,1,2)/(N,1).
    # Hepsini eski sekle getir ki cizim ve matchImagePoints her surumde calissin.
    if ch_ids is not None and len(ch_ids) > 0:
        ch_corners = np.asarray(ch_corners, np.float32).reshape(-1, 1, 2)
        ch_ids = np.asarray(ch_ids, np.int32).reshape(-1, 1)
    else:
        ch_corners, ch_ids = None, None
    if m_ids is not None and len(m_ids) > 0:
        m_ids = np.asarray(m_ids, np.int32).reshape(-1, 1)
        m_corners = tuple(np.asarray(c, np.float32).reshape(1, 4, 2) for c in m_corners)
    else:
        m_corners, m_ids = (), None

    vis = frame.copy()
    n = 0 if ch_ids is None else len(ch_ids)
    if m_ids is not None:
        cv2.aruco.drawDetectedMarkers(vis, m_corners, m_ids)
    if n > 0:
        cv2.aruco.drawDetectedCornersCharuco(vis, ch_corners, ch_ids, (0, 255, 0))
    # kaydedilmis kose noktalarini soluk goster -> kapsama kontrolu
    for ip in img_points:
        for p in ip.reshape(-1, 2)[::3]:
            cv2.circle(vis, (int(p[0]), int(p[1])), 2, (255, 128, 0), -1)
    color = (0, 255, 0) if n >= args.min_corners else (0, 0, 255)
    cv2.putText(vis, f"corners: {n}   saved views: {len(obj_points)}", (20, 40),
                cv2.FONT_HERSHEY_SIMPLEX, 1.0, color, 2)
    cv2.imshow("ChArUco calibration", vis)

    key = cv2.waitKey(1) & 0xFF
    if key in (ord("q"), 27):
        break
    elif key == ord(" "):
        if n >= args.min_corners:
            o, i = board.matchImagePoints(ch_corners, ch_ids)
            obj_points.append(o.astype(np.float32))
            img_points.append(i.astype(np.float32))
            print(f"Kare {len(obj_points)} kaydedildi ({n} kose)")
        else:
            print(f"[!] Yetersiz kose ({n} < {args.min_corners})")
    elif key == ord("c"):
        run_calibration()
    elif key == ord("u") and obj_points:
        obj_points.pop(); img_points.pop(); last_per_view = []
        print(f"Son kare silindi, kalan {len(obj_points)}")
    elif key == ord("x"):
        if len(last_per_view) != len(obj_points):
            print("[!] Once c ile kalibre et.")
        else:
            for w in sorted(np.argsort(last_per_view)[::-1][:3], reverse=True):
                obj_points.pop(int(w)); img_points.pop(int(w))
            last_per_view = []
            print(f"En kotu 3 kare silindi, kalan {len(obj_points)}. Tekrar c'ye bas.")

cap.release()
cv2.destroyAllWindows()
