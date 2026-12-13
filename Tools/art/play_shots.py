"""Google Play phone screenshots for Last Tide: each App Store shot (docs/appstore/screens/iphone_N.jpg) under a
strip of the game's own tarred sailcloth (Resources/UI/Kit/canvas.png, tiled and darkened) hemmed with a twisted
rope, in the game's type (Barlow Condensed Bold over Barlow Semi Condensed Medium).

    python3 Tools/art/play_shots.py    -> docs/play/screens/phone_1..6.jpg
    play-publish images com.rushingtech.lasttide docs/play/screens
"""
import os
from PIL import Image, ImageDraw, ImageEnhance, ImageFont

BASE = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
IN = os.path.join(BASE, "docs", "appstore", "screens")
OUT = os.path.join(BASE, "docs", "play", "screens")
CLOTH = os.path.join(BASE, "Assets", "Resources", "UI", "Kit", "canvas.png")
TITLE = os.path.join(BASE, "Assets", "Resources", "Fonts", "BarlowCondensed-Bold.ttf")
LINE = os.path.join(BASE, "Assets", "Resources", "Fonts", "BarlowSemiCondensed-Medium.ttf")

LOG = [   # (App Store shot, headline, line under it)
    (1, "SURVIVE THE SHIPWRECK", "Gather, craft and build a camp on a wild tropical island"),
    (3, "SAIL TO EIGHT ISLANDS", "Every island has its own coast, wildlife and loot that washes back in"),
    (2, "FIGHT FOR THE ISLANDS", "Giant crabs, vipers, drowned smugglers and Red Jack's raiders"),
    (4, "CRAFT TOOLS, WEAPONS AND GEAR", "From a rusty hatchet to iron harpoons and cutlasses"),
    (6, "RESCUE THE SURVIVORS", "Follow the radio calls, and a story that ends with Red Jack"),
    (5, "EXPLORE BEACHES AND JUNGLE", "Day turns to night: sneak past danger or hold your ground"),
]

W, H, HEM = 1920, 1080, 200
BONE, SEA = (243, 230, 196), (132, 214, 196)
ROPE_LIGHT, ROPE_DARK = (196, 160, 104), (110, 82, 46)


def letter(path, text, size, room):
    while size > 20 and ImageFont.truetype(path, size).getlength(text) > room:
        size -= 2
    return ImageFont.truetype(path, size)


def sailcloth():
    tile = Image.open(CLOTH).convert("RGB")
    strip = Image.new("RGB", (W, HEM))
    for x in range(0, W, tile.width):
        for y in range(0, HEM, tile.height):
            strip.paste(tile, (x, y))
    return ImageEnhance.Brightness(strip).enhance(0.9)


def rope(d, y):
    d.rectangle([0, y - 13, W, y + 13], fill=ROPE_DARK)
    for x in range(-26, W + 26, 24):   # strands twisting along the rope
        d.polygon([(x, y + 13), (x + 13, y - 13), (x + 26, y - 13), (x + 13, y + 13)], fill=ROPE_LIGHT)
        d.line([(x + 13, y - 13), (x, y + 13)], fill=ROPE_DARK, width=2)


def make(n, head, sub, index):
    shot = Image.open(os.path.join(IN, "iphone_%d.jpg" % n)).convert("RGB")
    h = round(shot.height * W / shot.width)
    shot = shot.resize((W, h), Image.LANCZOS)
    view = H - HEM
    page = Image.new("RGB", (W, H))
    page.paste(shot.crop((0, (h - view) // 2, W, (h - view) // 2 + view)), (0, HEM))
    page.paste(sailcloth(), (0, 0))
    d = ImageDraw.Draw(page)
    rope(d, HEM - 10)
    f = letter(TITLE, head, 96, W - 180)
    d.text((W // 2 + 3, 76 + 4), head, font=f, fill=(20, 14, 8), anchor="mm")
    d.text((W // 2, 76), head, font=f, fill=BONE, anchor="mm")
    s = letter(LINE, sub, 42, W - 200)
    d.text((W // 2, 146), sub, font=s, fill=SEA, anchor="mm")
    os.makedirs(OUT, exist_ok=True)
    path = os.path.join(OUT, "phone_%d.jpg" % index)
    page.save(path, quality=92)
    return path


if __name__ == "__main__":
    for i, (n, head, sub) in enumerate(LOG, 1):
        print(make(n, head, sub, i))
