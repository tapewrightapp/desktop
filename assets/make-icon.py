"""Draws the Tapewright icon files from the same shapes as logo.svg. Needs Pillow."""

from pathlib import Path

from PIL import Image, ImageDraw

HERE = Path(__file__).parent
TILE, TAPE, SHADE = (14, 16, 19), (255, 154, 10), (217, 79, 0)
TOP, RIGHT, LOW = (100, 60), (204, 124), (100, 185)
FOLD = [(89, 41), (215, 113), (215, 139), (89, 66)]


def draw(size: int) -> Image.Image:
    scale = size * 8 / 256  # Draw large, then shrink, for smooth edges.
    side = size * 8
    small = size < 40
    width = 34 if small else 36
    grow = 1.1 if small else 1

    def at(point):
        return tuple((128 + (v - 128) * grow) * scale for v in point)

    def band(pen, points, fill, caps):
        w = width * grow * scale
        pen.line([at(p) for p in points], fill=fill, width=round(w))
        for x, y in (at(p) for p in caps):
            pen.ellipse([x - w / 2, y - w / 2, x + w / 2, y + w / 2], fill=fill)

    image = Image.new("RGB", (side, side), TILE)
    pen = ImageDraw.Draw(image)
    band(pen, [TOP, LOW], SHADE, [])
    mask = Image.new("L", (side, side), 0)
    band(ImageDraw.Draw(mask), [RIGHT, LOW], 255, [LOW])
    band(ImageDraw.Draw(mask), [LOW, (-40, 185)], 255, [])

    # The lower band is darkest where it passes behind the fold.
    (x1, y1), (x2, y2) = at((208, 122)), at((146, 158))
    length = (x2 - x1) ** 2 + (y2 - y1) ** 2
    ramp = Image.new("RGB", (256, 256))
    for y in range(256):
        for x in range(256):
            px, py = x * side / 256, y * side / 256
            t = ((px - x1) * (x2 - x1) + (py - y1) * (y2 - y1)) / length
            t = min(1, max(0, (t - 0.3) / 0.7))
            ramp.putpixel((x, y), tuple(round(a + (b - a) * t) for a, b in zip(SHADE, TAPE)))
    image.paste(ramp.resize((side, side), Image.Resampling.BICUBIC), mask=mask)

    # The top band, with slightly rounded corners where the tape folds.
    pen = ImageDraw.Draw(image)
    pen.polygon([at(p) for p in FOLD], fill=TAPE)
    width = 14
    band(pen, [*FOLD, FOLD[0]], TAPE, FOLD)

    tile = Image.new("L", (side, side), 0)
    ImageDraw.Draw(tile).rounded_rectangle([0, 0, side - 1, side - 1], 58 * scale, fill=255)
    image.putalpha(tile)
    return image.resize((size, size), Image.Resampling.LANCZOS)


if __name__ == "__main__":
    sizes = [16, 20, 24, 32, 48, 64, 128, 256]
    frames = [draw(s) for s in sizes]
    frames[-1].save(HERE / "tapewright.ico", sizes=[(s, s) for s in sizes], append_images=frames[:-1])
    draw(512).save(HERE / "logo.png")
