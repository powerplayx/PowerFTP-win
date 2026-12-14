#!/usr/bin/env python3
"""Generates branded installer banner and background bitmaps for WiX UI."""
import os
from PIL import Image, ImageDraw, ImageFont, ImageFilter

BASE = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ICON = os.path.join(BASE, "assets", "PowerFTP.png")
OUT = os.path.join(BASE, "installer")
os.makedirs(OUT, exist_ok=True)

NAVY = (10, 17, 32)
NAVY2 = (14, 37, 56)
TEAL = (34, 199, 184)
WHITE = (255, 255, 255)
MUTED = (160, 179, 206)


def font(name, size):
    for candidate in (
        os.path.join(os.environ.get("WINDIR", r"C:\Windows"), "Fonts", name),
        "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
    ):
        if os.path.exists(candidate):
            return ImageFont.truetype(candidate, size)
    return ImageFont.load_default()


def gradient(size, top_left, bottom_right):
    w, h = size
    img = Image.new("RGB", (w, h), top_left)
    px = img.load()
    for y in range(h):
        t = y / max(1, h - 1)
        r = int(top_left[0] + (bottom_right[0] - top_left[0]) * t)
        g = int(top_left[1] + (bottom_right[1] - top_left[1]) * t)
        b = int(top_left[2] + (bottom_right[2] - top_left[2]) * t)
        for x in range(w):
            t2 = (x / max(1, w - 1)) * 0.35 + t * 0.65
            r2 = int(top_left[0] + (bottom_right[0] - top_left[0]) * t2)
            g2 = int(top_left[1] + (bottom_right[1] - top_left[1]) * t2)
            b2 = int(top_left[2] + (bottom_right[2] - top_left[2]) * t2)
            px[x, y] = (r2, g2, b2)
    return img


def paste_logo(canvas, box):
    icon = Image.open(ICON).convert("RGBA").resize((box[2], box[3]), Image.LANCZOS)
    canvas.paste(icon, (box[0], box[1]), icon)


def make_banner():
    w, h = 493, 58
    img = gradient((w, h), NAVY, NAVY2)
    draw = ImageDraw.Draw(img)
    # Teal accent curve on the right.
    overlay = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    od = ImageDraw.Draw(overlay)
    od.ellipse((365, -80, 590, 140), fill=(34, 199, 184, 35))
    od.ellipse((425, -20, 570, 120), fill=(34, 199, 184, 45))
    img.paste(Image.alpha_composite(img.convert("RGBA"), overlay).convert("RGB"))
    draw = ImageDraw.Draw(img)
    paste_logo(img, (14, 11, 36, 36))
    title_font = font("segoeuib.ttf", 16)
    sub_font = font("segoeui.ttf", 9)
    draw.text((60, 8), "PowerFTP Setup", font=title_font, fill=WHITE)
    draw.text((61, 31), "Dual-pane FTP / FTPS client for Windows", font=sub_font, fill=MUTED)
    img.save(os.path.join(OUT, "banner.bmp"), format="BMP")


def make_dialog():
    w, h = 493, 312
    img = Image.new("RGB", (w, h), WHITE)
    left_w = 168
    panel = gradient((left_w, h), NAVY, NAVY2)
    img.paste(panel, (0, 0))
    draw = ImageDraw.Draw(img)
    overlay = Image.new("RGBA", (left_w, h), (0, 0, 0, 0))
    od = ImageDraw.Draw(overlay)
    od.ellipse((-70, 200, 150, 420), fill=(34, 199, 184, 38))
    od.ellipse((70, -70, 260, 130), fill=(34, 199, 184, 30))
    img.paste(Image.alpha_composite(img.crop((0, 0, left_w, h)).convert("RGBA"), overlay).convert("RGB"), (0, 0))
    draw = ImageDraw.Draw(img)
    paste_logo(img, (46, 70, 76, 76))
    title_font = font("segoeuib.ttf", 21)
    small_font = font("segoeui.ttf", 10)
    title = "PowerFTP"
    tw = draw.textlength(title, font=title_font)
    draw.text(((left_w - tw) / 2, 166), title, font=title_font, fill=WHITE)
    tag = "FTP / FTPS"
    sw = draw.textlength(tag, font=small_font)
    draw.text(((left_w - sw) / 2, 196), tag, font=small_font, fill=MUTED)
    # Thin teal divider at the right edge of the brand panel.
    draw.rectangle((left_w - 2, 0, left_w, h), fill=TEAL)
    img.save(os.path.join(OUT, "dialog.bmp"), format="BMP")


if __name__ == "__main__":
    make_banner()
    make_dialog()
    print("wrote", os.path.join(OUT, "banner.bmp"), "and", os.path.join(OUT, "dialog.bmp"))
