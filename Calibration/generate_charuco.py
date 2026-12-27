"""
CSE462 - Adim 1a: ChArUco kalibrasyon tahtasi uretici.

A4 yatay sayfaya 300 DPI'da, GERCEK boyutta bir ChArUco tahtasi uretir.
Cikti: charuco_A4.png ve charuco_A4.pdf
YAZDIRIRKEN: "Gercek boyut / %100 / Actual size" sec, "sayfaya sigdir" KAPALI olsun.
Yazdirdiktan sonra bir kareyi cetvelle olc; 30.0 mm degilse olctugun degeri
calibrate_camera.py'ye --square ile ver (marker = square * 22/30).

Kullanim:
    pip install opencv-contrib-python pillow
    python generate_charuco.py
"""
import cv2
import numpy as np
from PIL import Image

SQUARES_X, SQUARES_Y = 7, 5        # kare sayisi (yatay, dikey)
SQUARE_MM, MARKER_MM = 30.0, 22.0  # kare ve marker kenari (mm)
DICT = cv2.aruco.DICT_5X5_100
DPI = 300
A4_W_MM, A4_H_MM = 297.0, 210.0

px_per_mm = DPI / 25.4
board = cv2.aruco.CharucoBoard((SQUARES_X, SQUARES_Y), SQUARE_MM, MARKER_MM,
                               cv2.aruco.getPredefinedDictionary(DICT))

bw = int(round(SQUARES_X * SQUARE_MM * px_per_mm))
bh = int(round(SQUARES_Y * SQUARE_MM * px_per_mm))
board_img = board.generateImage((bw, bh), marginSize=0, borderBits=1)

page_w = int(round(A4_W_MM * px_per_mm))
page_h = int(round(A4_H_MM * px_per_mm))
page = np.full((page_h, page_w), 255, np.uint8)
x0, y0 = (page_w - bw) // 2, (page_h - bh) // 2
page[y0:y0 + bh, x0:x0 + bw] = board_img

label = (f"ChArUco {SQUARES_X}x{SQUARES_Y}  square={SQUARE_MM}mm  marker={MARKER_MM}mm  "
         f"DICT_5X5_100  - print at 100% (actual size)")
cv2.putText(page, label, (x0, page_h - 60), cv2.FONT_HERSHEY_SIMPLEX, 1.2, 0, 2)

cv2.imwrite("charuco_A4.png", page)
Image.fromarray(page).save("charuco_A4.pdf", resolution=DPI)
print(f"Kaydedildi: charuco_A4.png / charuco_A4.pdf  (tahta {SQUARES_X*SQUARE_MM:.0f} x {SQUARES_Y*SQUARE_MM:.0f} mm)")
