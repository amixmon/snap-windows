# Snap branding

The [original SVG](../src/Snap/Assets/Snap-logo.svg) draws an S from a capture frame. Three paths share one flat orange fill (`#E95420`). Opposing diagonal cuts leave the background visible through the mark. The artwork uses no generated images, fonts or external resources.

## Updating the mark

Edit the SVG and regenerate the checked-in exports from the repository root on Windows with Segoe UI installed. Only this artwork step needs Python. Snap and its installer use the checked-in assets directly.

```powershell
python -m pip install Pillow resvg-py
python tools/render_logo.py
```

Check the transparent icon against light and dark backgrounds at taskbar size. Commit the SVG and its four exports together.

- `src/Snap/Assets/Snap-logo.png` is the 1024 × 1024 transparent logo.
- `src/Snap/Assets/Snap-app.ico` contains 16, 20, 24, 32, 40, 48, 64, 128 and 256 pixel frames for the app, tray, shortcuts and installer.
- `installer/assets/wizard-small.png` and `installer/assets/wizard-large.bmp` supply the setup artwork. The large panel uses charcoal (`#242424`) behind the mark.

Rebuild the app and [installer](../installer/README.md) to embed the new artwork.
