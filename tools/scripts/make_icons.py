"""Draws the XC Multiplayer title-bar icons (white on transparent, like the game's icons).

Output: src/XC.Multiplayer/UI/Icons/*.png (embedded resources, used by TitleIconsView.bsml).
Run again after changing a shape:  python tools/scripts/make_icons.py
Needs Pillow. Shapes are drawn 4x larger and scaled down for smooth edges.
"""
import math
import os

from PIL import Image, ImageDraw

SIZE = 128
SCALE = 4
WHITE = (255, 255, 255, 255)
OUT_DIR = os.path.join(os.path.dirname(__file__), "..", "..", "src", "XC.Multiplayer", "UI", "Icons")


def canvas():
    image = Image.new("RGBA", (SIZE * SCALE, SIZE * SCALE), (0, 0, 0, 0))
    return image, ImageDraw.Draw(image)


def s(value):
    """Icon units (0..128) to drawing pixels."""
    return int(round(value * SCALE))


def save(image, name):
    image.resize((SIZE, SIZE), Image.LANCZOS).save(os.path.join(OUT_DIR, name + ".png"))


def lock(open_shackle):
    image, draw = canvas()
    # Body
    draw.rounded_rectangle([s(26), s(58), s(102), s(112)], radius=s(10), fill=WHITE)
    # Shackle: a thick arc; the open lock lifts it and swings it to the right.
    width = s(11)
    if open_shackle:
        box = [s(56), s(14), s(104), s(62)]
        draw.arc(box, 180, 360, fill=WHITE, width=width)
        draw.line([s(98.5), s(38), s(98.5), s(50)], fill=WHITE, width=width)
    else:
        box = [s(38), s(18), s(90), s(70)]
        draw.arc(box, 180, 360, fill=WHITE, width=width)
        draw.line([s(43.5), s(44), s(43.5), s(62)], fill=WHITE, width=width)
        draw.line([s(84.5), s(44), s(84.5), s(62)], fill=WHITE, width=width)
    # Keyhole (cut out)
    draw.ellipse([s(57), s(74), s(71), s(88)], fill=(0, 0, 0, 0))
    draw.rectangle([s(61), s(84), s(67), s(98)], fill=(0, 0, 0, 0))
    return image


def reroll():
    """Two arrows chasing each other around a circle ("new code")."""
    image, draw = canvas()
    centre, radius, width = 64, 38, 11
    box = [s(centre - radius), s(centre - radius), s(centre + radius), s(centre + radius)]
    for start in (200, 20):
        draw.arc(box, start, start + 130, fill=WHITE, width=s(width))
        # Arrow head at the end of each arc, pointing along the circle.
        end = math.radians(start + 130)
        tip_x = centre + radius * math.cos(end)
        tip_y = centre + radius * math.sin(end)
        tangent = end + math.pi / 2
        normal = end
        head = 15
        points = [
            (tip_x + head * math.cos(tangent), tip_y + head * math.sin(tangent)),
            (tip_x + head * math.cos(normal), tip_y + head * math.sin(normal)),
            (tip_x - head * math.cos(normal), tip_y - head * math.sin(normal)),
        ]
        draw.polygon([(s(x), s(y)) for x, y in points], fill=WHITE)
    return image


def eye(crossed):
    image, draw = canvas()
    # Almond outline from two circle arcs.
    width = s(9)
    draw.arc([s(8), s(30), s(120), s(150)], 222, 318, fill=WHITE, width=width)
    draw.arc([s(8), s(-22), s(120), s(98)], 42, 138, fill=WHITE, width=width)
    draw.ellipse([s(46), s(46), s(82), s(82)], fill=WHITE)
    if crossed:
        draw.line([s(22), s(110), s(106), s(18)], fill=(0, 0, 0, 0), width=s(20))
        draw.line([s(24), s(108), s(104), s(20)], fill=WHITE, width=s(9))
    return image


def main():
    os.makedirs(OUT_DIR, exist_ok=True)
    save(lock(False), "lock_closed")
    save(lock(True), "lock_open")
    save(reroll(), "reroll")
    save(eye(False), "eye")
    save(eye(True), "eye_off")
    print("Icons written to", os.path.abspath(OUT_DIR))


if __name__ == "__main__":
    main()
