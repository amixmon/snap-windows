"""Render the SVG for Windows and Inno Setup. See docs/BRANDING.md."""

from io import BytesIO
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont
from resvg_py import svg_to_bytes

root = Path(__file__).resolve().parents[1]
assets = root / "src" / "Snap" / "Assets"
wizard = root / "installer" / "assets"
svg = (assets / "Snap-logo.svg").read_text(encoding="utf-8")


def render(size):
    # Supersample each frame without sharpening the small transparent gaps.
    side = min(4 * size, 1024)
    png = svg_to_bytes(svg_string=svg, width=side, height=side, skip_system_fonts=True)
    with Image.open(BytesIO(png)) as image:
        return image.resize((size, size), Image.Resampling.BOX)


logo = render(1024)
logo.save(assets / "Snap-logo.png")
frames = [render(size) for size in (16, 20, 24, 32, 40, 48, 64, 128, 256)]
logo.save(assets / "Snap-app.ico", sizes=[frame.size for frame in frames], append_images=frames)

render(147).save(wizard / "wizard-small.png")
panel = Image.new("RGB", (328, 628), "#242424")
mark = render(240)
panel.paste(mark, (44, 104), mark)
draw = ImageDraw.Draw(panel)
draw.text((164, 396), "Snap", "white", ImageFont.truetype("segoeuib.ttf", 34), anchor="mm")
draw.text((164, 444), "Capture. Simply.", "#BEBEBE", ImageFont.truetype("segoeui.ttf", 17), anchor="mm")
panel.save(wizard / "wizard-large.bmp")
