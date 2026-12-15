#!/usr/bin/env python3
"""Last Tide's Game Center feat pictures: docs/appstore/gamecenter/<id>.png, 512x512, one per feat in
docs/appstore/gamecenter.json. A low sun over sea and sand inside a rope ring, the feat's own mark on top.

  python3 Tools/art/feat_badges.py
"""
import json, math, os
from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
OUT = os.path.join(ROOT, "docs", "appstore", "gamecenter")
FONT = os.path.join(ROOT, "Assets", "Resources", "Fonts", "BarlowCondensed-Bold.ttf")
S, K = 512, 2                     # drawn at 2x, then reduced
INK = (38, 30, 22)


def scene(tier):
    w = S * K
    img = Image.new("RGBA", (w, w), (0, 0, 0, 0))
    sky = Image.new("RGBA", (w, w))
    top, low = [(64, 148, 196), (236, 140, 72), (122, 66, 160)][tier], [(250, 214, 150), (255, 206, 120), (250, 170, 120)][tier]
    d = ImageDraw.Draw(sky)
    for y in range(w):
        t = y / w
        d.line([(0, y), (w, y)], fill=tuple(int(top[i] + (low[i] - top[i]) * t) for i in range(3)) + (255,))
    d.ellipse([w * 0.34, w * 0.38, w * 0.66, w * 0.70], fill=(255, 236, 170, 255))          # the low sun
    d.rectangle([0, w * 0.58, w, w * 0.78], fill=(22, 106, 140, 255))                         # sea
    for i in range(6):                                                                        # glints
        y = w * (0.61 + i * 0.028)
        d.line([(w * (0.40 - i * 0.02), y), (w * (0.60 + i * 0.02), y)], fill=(255, 236, 170, 140), width=K * 3)
    d.pieslice([-w * 0.3, w * 0.70, w * 1.3, w * 1.5], 180, 360, fill=(232, 200, 140, 255))  # sand
    mask = Image.new("L", (w, w), 0)
    ImageDraw.Draw(mask).ellipse([w * 0.06, w * 0.06, w * 0.94, w * 0.94], fill=255)
    img.paste(sky, (0, 0), mask)
    ring = ImageDraw.Draw(img)
    for r, col in ((0.06, (120, 84, 46, 255)), (0.075, (196, 152, 92, 255))):              # rope ring
        ring.ellipse([w * r, w * r, w * (1 - r), w * (1 - r)], outline=col, width=int(w * 0.03))
    for i in range(36):                                                                       # rope twists
        a = i / 36 * math.tau
        cx, cy, rr = w / 2 + math.cos(a) * w * 0.43, w / 2 + math.sin(a) * w * 0.43, w * 0.012
        ring.line([(cx - rr, cy - rr), (cx + rr, cy + rr)], fill=(92, 62, 32, 255), width=K * 3)
    return img


def mark(img, glyph):
    w = S * K
    d = ImageDraw.Draw(img)
    cx, cy = w / 2, w * 0.47
    if glyph.isdigit():
        f = ImageFont.truetype(FONT, int(w * 0.34))
        d.text((cx, cy), glyph, font=f, anchor="mm", fill=(255, 250, 236, 255), stroke_width=int(w * 0.018), stroke_fill=INK + (255,))
        return
    lw = int(w * 0.03)
    if glyph == "hut":
        d.polygon([(cx - w * .22, cy + w * .02), (cx, cy - w * .2), (cx + w * .22, cy + w * .02)], fill=(176, 120, 60, 255), outline=INK, width=lw)
        d.rectangle([cx - w * .16, cy + w * .02, cx + w * .16, cy + w * .2], fill=(140, 92, 48, 255), outline=INK, width=lw)
        d.rectangle([cx - w * .045, cy + w * .08, cx + w * .045, cy + w * .2], fill=INK)
    elif glyph == "swords":
        for s in (1, -1):
            tip, hilt = (cx - s * w * .2, cy - w * .2), (cx + s * w * .12, cy + w * .12)
            d.line([tip, hilt], fill=INK, width=int(w * .06))                                   # blade, outlined
            d.line([tip, hilt], fill=(232, 236, 240, 255), width=int(w * .036))
            gx, gy = hilt
            d.line([(gx + s * w * .07, gy - w * .07), (gx - s * w * .07, gy + w * .07)], fill=(212, 168, 64, 255), width=int(w * .035))   # crossguard
            d.line([hilt, (gx + s * w * .08, gy + w * .08)], fill=(120, 72, 36, 255), width=int(w * .04))                 # grip
            d.ellipse([gx + s * w * .08 - w * .025, gy + w * .08 - w * .025, gx + s * w * .08 + w * .025, gy + w * .08 + w * .025], fill=(212, 168, 64, 255), outline=INK)
    elif glyph == "sail":
        d.polygon([(cx - w * .2, cy + w * .14), (cx + w * .2, cy + w * .14), (cx + w * .14, cy + w * .22), (cx - w * .14, cy + w * .22)], fill=(140, 92, 48, 255), outline=INK, width=lw)
        d.line([(cx, cy + w * .14), (cx, cy - w * .22)], fill=INK, width=lw)
        d.polygon([(cx + w * .02, cy - w * .2), (cx + w * .18, cy + w * .1), (cx + w * .02, cy + w * .1)], fill=(250, 244, 226, 255), outline=INK, width=lw)
    elif glyph == "compass":
        d.ellipse([cx - w * .2, cy - w * .2, cx + w * .2, cy + w * .2], fill=(250, 244, 226, 255), outline=INK, width=lw)
        d.polygon([(cx, cy - w * .17), (cx + w * .05, cy), (cx, cy + w * .17), (cx - w * .05, cy)], fill=(196, 64, 48, 255), outline=INK)
    elif glyph == "paw":
        d.ellipse([cx - w * .11, cy - w * .02, cx + w * .11, cy + w * .16], fill=(250, 244, 226, 255), outline=INK, width=lw)
        for dx, dy in ((-.15, -.07), (-.06, -.16), (.06, -.16), (.15, -.07)):
            d.ellipse([cx + w * (dx - .06), cy + w * (dy - .06), cx + w * (dx + .06), cy + w * (dy + .06)], fill=(250, 244, 226, 255), outline=INK, width=lw)
    elif glyph == "fist":
        d.rounded_rectangle([cx - w * .16, cy - w * .14, cx + w * .16, cy + w * .14], radius=int(w * .05), fill=(214, 160, 112, 255), outline=INK, width=lw)
        for i in range(1, 4):
            x = cx - w * .16 + i * w * .08
            d.line([(x, cy - w * .14), (x, cy - w * .02)], fill=INK, width=lw)
        d.line([(cx - w * .16, cy + w * .04), (cx + w * .16, cy + w * .04)], fill=INK, width=lw)


def main():
    feats = json.load(open(os.path.join(ROOT, "docs", "appstore", "gamecenter.json")))["feats"]
    os.makedirs(OUT, exist_ok=True)
    for f in feats:
        tier = 0 if f["points"] < 25 else 1 if f["points"] < 60 else 2
        img = scene(tier)
        mark(img, f["glyph"])
        img = img.filter(ImageFilter.SMOOTH).resize((S, S), Image.LANCZOS)
        img.save(os.path.join(OUT, f["id"] + ".png"))
        print(f["id"])


if __name__ == "__main__":
    main()
