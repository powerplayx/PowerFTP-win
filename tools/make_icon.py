#!/usr/bin/env python3
"""Generates the PowerFTP application icon (rounded teal tile with up/down arrows)."""
import os
from PIL import Image, ImageDraw

BASE = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ASSETS = os.path.join(BASE, "assets")
os.makedirs(ASSETS, exist_ok=True)

SIZE = 1024


def lerp(a, b, t):
    return tuple(int(round(a[i] + (b[i] - a[i]) * t)) for i in range(3))


def draw_round_line(draw, start, end, width, color):
    draw.line([start, end], fill=color, width=width, joint="curve")
    radius = width // 2
    for x, y in (start, end):
        draw.ellipse([x - radius, y - radius, x + radius, y + radius], fill=color)


def main():
    # Diagonal gradient inside a rounded-square mask.
    gradient = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    pixels = gradient.load()
    c1 = (54, 226, 208)
    c2 = (7, 109, 124)
    for y in range(SIZE):
        for x in range(SIZE):
            t = (x + y) / float(2 * SIZE - 2)
            r, g, b = lerp(c1, c2, t)
            pixels[x, y] = (r, g, b, 255)

    mask = Image.new("L", (SIZE, SIZE), 0)
    ImageDraw.Draw(mask).rounded_rectangle([48, 48, SIZE - 48, SIZE - 48], radius=228, fill=255)
    icon = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    icon.paste(gradient, (0, 0), mask)

    draw = ImageDraw.Draw(icon)
    # Subtle inner highlight ring.
    draw.rounded_rectangle([92, 92, SIZE - 92, SIZE - 92], radius=190, outline=(255, 255, 255, 40), width=12)

    white = (255, 255, 255, 255)
    width = 78
    # Left: up arrow.
    draw_round_line(draw, (360, 760), (360, 280), width, white)
    draw_round_line(draw, (360, 280), (222, 418), width, white)
    draw_round_line(draw, (360, 280), (498, 418), width, white)
    # Right: down arrow.
    draw_round_line(draw, (664, 264), (664, 744), width, white)
    draw_round_line(draw, (664, 744), (526, 606), width, white)
    draw_round_line(draw, (664, 744), (802, 606), width, white)

    icon.save(os.path.join(ASSETS, "PowerFTP.png"))
    sizes = [(256, 256), (128, 128), (64, 64), (48, 48), (32, 32), (24, 24), (16, 16)]
    icon.save(os.path.join(ASSETS, "PowerFTP.ico"), format="ICO", sizes=sizes)
    print("Wrote", os.path.join(ASSETS, "PowerFTP.ico"))


if __name__ == "__main__":
    main()
