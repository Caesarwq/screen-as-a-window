# Screen as a Window

Turn a laptop screen into a window onto a virtual 3D world. A hand-held phone camera is tracked relative to the screen in every frame, the scene is rendered with an off-axis frustum computed from the camera position, and the result is composited onto the screen in the camera image. As the camera moves, the world behind the screen shows correct perspective and parallax.

Term project for CSE 462/562 Augmented Reality, Gebze Technical University, Fall 2026.

| Front | Right | Above |
|---|---|---|
| ![City, front](Docs/images/city_front.jpg) | ![City, right](Docs/images/city_right.jpg) | ![City, above](Docs/images/city_above.jpg) |
| ![Tunnel, front](Docs/images/tunnel_front.jpg) | ![Tunnel, right](Docs/images/tunnel_right.jpg) | ![Tunnel, above](Docs/images/tunnel_above.jpg) |

Top: the virtual world. Bottom: the calibration scene. The yellow front edges of the 1 m deep tunnel should coincide with the screen edges from every viewpoint.

## Features

- Camera calibration with a ChArUco board
- Screen tracking with 18 ArUco markers drawn on the screen itself, with an optical-flow fallback for blurred frames
- Hand-built off-axis projection matrix (no head-tracking package)
- Homography compositing with lens distortion handled per pixel
- Constant-velocity Kalman filter on the eye position
- Two scenes: a wireframe tunnel test and a ruined city
- **Fish-tank mode:** the off-axis view is shown on the laptop screen itself, so the raw camera video already looks correct
- Built-in recording of jitter, corner error, frame rate and end-to-end latency

## How it works

For every camera frame:

1. **Detect** the ArUco markers. Their positions in millimetres are known from the pixel pitch of the screen.
2. **Estimate the pose** (R, t) of the screen with `solvePnP` (IPPE, then iterative refinement).
3. **Compute the eye position** in the window frame: `e = -Rᵀ t`, and filter it.
4. **Render** the scene with the asymmetric frustum through the eye and the screen edges. For a `w × h` mm screen and near plane `n`:

   ```
   left  = (-w/2 - ex) · n / ez      right = (w/2 - ex) · n / ez
   bottom = (-h/2 - ey) · n / ez     top   = (h/2 - ey) · n / ez
   ```
5. **Composite** the image onto the screen quadrilateral with a homography.

| Frame | Origin | Axes | Unit |
|---|---|---|---|
| Camera C | optical centre | x right, y down, z forward | mm |
| Window W | screen centre | x right, y up, z out of the screen | mm |
| Unity | screen centre | same as W with z flipped (left-handed) | mm |

## Requirements

- Windows 10/11, Unity **6000.7.0f1**
- Two displays: the tracked screen (primary, at its native 1920×1080) and a second one for the composited view
- A phone used as a webcam (tested with a Samsung phone and [Iriun Webcam](https://iriun.com)) at 1280×720 with **focus locked**
- Python 3.10+ for calibration: `pip install opencv-contrib-python numpy pillow`

## Setup

### 1. Get the code and the OpenCV libraries

```
git clone https://github.com/Caesarwq/screen-as-a-window.git
```

Run `ScreenAsWindow/Install_OpenCvSharp.bat` **before opening Unity**. It downloads OpenCvSharp 4.11 from nuget.org into `Assets/Plugins` (the binaries are not stored in this repository). Then add the `ScreenAsWindow` folder in Unity Hub and open it.

### 2. Calibrate the camera

Use the same resolution, zoom and focus as in the demo. If any of them changes, calibrate again.

1. Lock the focus and exposure of the phone and connect it as a webcam.
2. Double-click `1_CALIBRATE.bat`, or run:

   ```
   cd Calibration
   python guided_calibration.py --cam 1 --width-mm 381.9
   ```

   `--width-mm` is the visible width of the tracked screen in millimetres. If camera 1 is not the phone, try 0 or 2.
3. The ChArUco board appears full screen. Move the phone and follow the instructions on the screen. A view is taken automatically when the image is sharp and still and adds a new image region or viewing angle. Red cells still need points. Keys: **Space** take a view, **u** undo, **c** calibrate now, **q** cancel.
4. The tool reports the RMS error (aim for below 0.5 px), the error on views left out of the fit, and the error near the image corners. Poor corner coverage gives a low RMS error but bends the window near the image corners.
5. Answer **y** (yes) to use the new calibration in the program, or **n** (no) to only save it.

Every run is kept in `Calibration/runs`. To switch between calibrations, run `2_SELECT_CALIBRATION.bat`. The program reads the calibration at start-up, so no rebuild is needed.

`Calibration/manual_calibration` holds the earlier manual tool, in which every view is taken by hand. The calibration used for the reported results was made with it. For a printed board, use `calibrate_camera.py` with `charuco_A4.pdf` from that folder. It overwrites `camera_calib.json`.

### 3. Set the screen size

Measure the **visible** area of the tracked screen with a ruler, without the bezel. In Unity, open `Assets/Scenes/Main`, select the **Tracker** object and set:

| Component | Field | Meaning |
|---|---|---|
| Window Model | Width Mm, Height Mm | visible screen size (381.9 × 214.8 for the 17.3" panel used here) |
| Window Model | Res X, Res Y | native resolution |
| Monitor Tracker | Camera Index | webcam index of the phone, same as `--cam` |

### 4. Build and run

1. Set the displays to **Extend**, with the tracked screen as the primary display.
2. In Unity choose **AR462 → 2 Build and Run**.
3. The markers appear on the tracked screen and the composited view on the second display. Point the phone at the tracked screen from 30 cm to 1 m.

Always test with the build. The Editor's Game view scales the markers, so distances would be wrong.

## Controls

Click the program window first so that it receives the keys.

| Key | Action |
|---|---|
| `1` / `2` | tunnel test / virtual world |
| `T` | fish-tank mode on or off |
| `L` | measure end-to-end latency (hold the phone still, about 40 s) and use it for fish-tank prediction |
| `↑` / `↓` | adjust fish-tank prediction by 10 ms |
| `R` | start or stop recording to `ScreenAsWindow/Measurements` |
| `F` | Kalman filter on or off (display only, both values are recorded) |
| `C` | compositing on or off |
| `D` | draw detected markers and screen outline |
| `Esc` | quit |

## Results

Measured with a 17.3" 1920×1080 screen and a 1280×720, 30 fps phone camera. The recordings are in `ScreenAsWindow/Measurements`.

| Measure | Value |
|---|---|
| Calibration RMS error | 0.223 px (93 views) |
| Three repeated calibrations, next day | 0.219–0.259 px (50–64 views), focal length within 0.3% |
| Frame rate | 30.0 fps (limited by the camera) |
| End-to-end latency | 158 ms median (139–179 ms, 40 samples) |
| Pose reprojection error | 0.64 px median |

**Corner error** (median / 95th percentile, px) by viewing angle:

| Mode | 0–15° | 15–30° | 30–45° | 45–55° |
|---|---|---|---|---|
| Composited | 0.84 / 1.39 | 1.16 / 1.85 | 1.51 / 3.66 | 1.22 / 2.65 |
| Fish-tank | 1.30 / 2.76 | 1.65 / 2.68 | 1.86 / 3.87 | – |

The marker at each screen corner is left out of the pose estimate, then its outer corner (about 1 cm from the screen corner) is projected and compared with its detected position. For fish-tank mode this measures tracking only, not the shift caused by latency.

**Independent check:** on eight still frames, the corners were also detected without markers, by intersecting lines fitted to the edges of the white area (2.8 mm inside the screen corner). Over 32 corners the error is 0.78 px median and 2.37 px maximum.

**Jitter** of the eye position:

| Camera | Frame-to-frame jitter, raw → filtered | Standard deviation, raw → filtered |
|---|---|---|
| Resting | 0.118 → 0.045 mm | 0.304 → 0.304 mm |
| Hand-held, still | 0.547 → 0.241 mm | 6.19 → 6.23 mm |

Frame-to-frame jitter is the median magnitude of the second difference of the position. The filter removes this shake. The standard deviation also contains slow, real camera motion, which the filter should keep.

## Limitations

- Tracking weakens during fast motion, because the markers blur, and beyond about 1 m.
- Fish-tank mode depends on predicting the camera position about 160 ms ahead, so distant objects slide when the direction changes suddenly.
- Up to 3.7 px of lens-model error remains in the outermost 50 px of the camera image.
- The full marker grid needs a second display. With one display only the four corner markers are used.

## Repository layout

```
1_CALIBRATE.bat              guided camera calibration
2_SELECT_CALIBRATION.bat     switch between saved calibrations
Calibration/                 guided calibration, saved calibrations, camera_calib.json
  manual_calibration/        earlier manual tool, check script and printable ChArUco board
Docs/images/                 screenshots
K_config/                    optional script that restores the Iriun camera sliders over USB (`python iriun_settings.py apply`)
ScreenAsWindow/              Unity project
  Assets/Scripts/
    WindowModel.cs           screen size, marker layout, pixel-to-mm conversion
    MarkerOverlay.cs         draws the markers and sets up the displays
    MonitorTracker.cs        capture, marker detection, PnP, eye position, recording
    WindowMath.cs            off-axis matrix, homography, undistortion, Kalman filter
    WindowRenderer.cs        rendering, compositing, fish-tank mode
    LatencyMeter.cs          end-to-end latency measurement
    WastelandWorld.cs        the virtual city
    WorldMesh.cs             mesh helpers and the tunnel scene
  Assets/Resources/          shaders
  Measurements/              recordings behind the results above
```

## Third-party software

[OpenCvSharp](https://github.com/shimat/opencvsharp) 4.11 (OpenCV for .NET), [OpenCV](https://opencv.org) for Python, Unity 6 and Iriun Webcam.
