"""
CSE462 - Step 1a: ChArUco calibration board generator.

Creates a ChArUco board in its TRUE size on a landscape A4 page at 300 DPI.
Output: charuco_A4.png and charuco_A4.pdf
WHEN PRINTING: choose "Actual size / 100%" and turn "Fit to page" OFF.
After printing, measure one square with a ruler; if it is not 30.0 mm, pass the measured value
to calibrate_camera.py with --square (marker = square * 22/30).

Usage:
    pip install opencv-contrib-python pillow
    python generate_charuco.py
"""
import cv2
import numpy as np
from PIL import Image

SQUARES_X, SQUARES_Y = 7, 5        # number of squares (horizontal, vertical)
SQUARE_MM, MARKER_MM = 30.0, 22.0  # square and marker side (mm)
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
print(f"Saved: charuco_A4.png / charuco_A4.pdf  (board {SQUARES_X*SQUARE_MM:.0f} x {SQUARES_Y*SQUARE_MM:.0f} mm)")
