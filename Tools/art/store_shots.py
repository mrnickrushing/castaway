"""Store pictures for Last Tide: one strong shot and one short headline each, painted on the game's own wooden sign
(Resources/UI/Kit/plank.png) hung on two ropes, in the game's type.

    python3 Tools/art/store_shots.py
        art-src/store/{iphone,ipad}_<shot>.png  (raw, from Tools/store-shot.sh; menus and story scenes straight from the
                                                 Game view at 2868x1320 / 2752x2064, which the store camera darkens)
     -> docs/appstore/screens/{iphone,ipad}_1..6.jpg   (2868x1320, 2752x2064)
     -> docs/play/screens/phone_1..6.jpg               (1920x1080)
"""
import os
from PIL import Image, ImageDraw, ImageEnhance, ImageFont

BASE = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
RAW = os.path.join(BASE, "art-src", "store")
KIT = os.path.join(BASE, "Assets", "Resources", "UI", "Kit")
TITLE = os.path.join(BASE, "Assets", "Resources", "Fonts", "BarlowCondensed-Bold.ttf")

SHOTS = [   # (raw shot, headline, where the subject stands across the picture 0..1, light)
    ("hero", "SURVIVE THE SHIPWRECK", 0.55, 1.06),
    ("duel", "FACE RED JACK", 0.5, 1.22),
    ("light", "SAIL TO EIGHT ISLANDS", 0.42, 1.08),
    ("craft", "CRAFT YOUR GEAR", None, 1.0),      # a whole screen: shown smaller, uncropped
    ("dog", "BRING BISCUIT HOME", 0.36, 1.0),
    ("camp", "MAKE A CAMP BEFORE DARK", 0.45, 1.15),
]


def nine(name, w, h, b, s):
    """The kit sprite stretched the way the game does it: corners kept (b px, drawn s times larger), edges stretched."""
    im = Image.open(os.path.join(KIT, name + ".png")).convert("RGBA")
    W, H, B = im.width, im.height, int(b * s)
    out = Image.new("RGBA", (w, h))
    xs, ys = [(0, b, 0, B), (b, W - b, B, w - B), (W - b, W, w - B, w)], [(0, b, 0, B), (b, H - b, B, h - B), (H - b, H, h - B, h)]
    for x0, x1, X0, X1 in xs:
        for y0, y1, Y0, Y1 in ys:
            out.paste(im.crop((x0, y0, x1, y1)).resize((X1 - X0, Y1 - Y0), Image.LANCZOS), (X0, Y0))
    return out


def sign(page, text):
    """The headline's sign: hung from the top edge on two ropes."""
    W, H = page.size
    size = round(min(W * 0.075, H * 0.125))
    font = ImageFont.truetype(TITLE, size)
    w, h = round(font.getlength(text) + size * 2.2), round(size * 1.5)
    x, y = (W - w) // 2, round(size * 0.42)
    d = ImageDraw.Draw(page)
    for rx in (x + size, x + w - size):
        t = max(4, size // 11)
        d.rectangle([rx - t, 0, rx + t, y + 6], fill=(110, 82, 46))
        for k in range(-t, y + 6, t * 2):
            d.polygon([(rx - t, k + t), (rx + t, k - t // 2), (rx + t, k + t // 2), (rx - t, k + 2 * t)], fill=(196, 160, 104))
    board = nine("plank", w, h, 36, size / 100)
    shade = Image.new("RGBA", board.size, (0, 0, 0, 110)); shade.putalpha(board.getchannel("A").point(lambda a: a * 110 // 255))
    page.paste(shade, (x + size // 14, y + size // 9), shade)
    page.paste(board, (x, y), board)
    d.text((W // 2, y + h // 2), text, font=font, anchor="mm", fill=(255, 238, 200), stroke_width=max(2, size // 18), stroke_fill=(44, 26, 14))


def picture(raw, W, H, focus, light):
    im = Image.open(raw).convert("RGB")
    if focus is None:
        tile = Image.open(os.path.join(KIT, "canvas.png")).convert("RGB")
        page = Image.new("RGB", (W, H))
        for x in range(0, W, tile.width):
            for y in range(0, H, tile.height):
                page.paste(tile, (x, y))
        room = H * 0.77
        k = min(room / im.height, W * 0.94 / im.width)
        im = im.resize((round(im.width * k), round(im.height * k)), Image.LANCZOS)
        page.paste(im, ((W - im.width) // 2, round(H - im.height - (H * 0.79 - im.height) / 2)))
        return page
    k = max(W / im.width, H / im.height)
    im = im.resize((round(im.width * k), round(im.height * k)), Image.LANCZOS)
    x = round(min(max(im.width * focus - W / 2, 0), im.width - W))
    return ImageEnhance.Brightness(im.crop((x, im.height - H, x + W, im.height))).enhance(light)


if __name__ == "__main__":
    for n, (shot, text, focus, light) in enumerate(SHOTS, 1):
        for device, W, H, out in (("iphone", 2868, 1320, "appstore/screens/iphone_%d.jpg"), ("ipad", 2752, 2064, "appstore/screens/ipad_%d.jpg"),
                                  ("iphone", 1920, 1080, "play/screens/phone_%d.jpg")):
            page = picture(os.path.join(RAW, "%s_%s.png" % (device, shot)), W, H, focus, light)
            sign(page, text)
            path = os.path.join(BASE, "docs", *(out % n).split("/"))
            page.save(path, quality=92, subsampling=0)
            print("wrote", path)
