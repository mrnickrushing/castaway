#!/usr/bin/env python3
# The Android notification small icon (Assets/Art/notification_small.png): a white palm on a little island over a
# wave, on transparency (Android tints it; only the alpha counts). Free, PIL only.
#   python3 Tools/art/notification_icon.py Assets/Art/notification_small.png /tmp/preview.png
# ProjectSetup.ApplyAndroidSettings registers it with the Mobile Notifications package as "icon_0" (Reminders.cs).
import math, sys
from PIL import Image, ImageDraw

S = 4 * 192
im = Image.new("L", (S, S), 0)
d = ImageDraw.Draw(im)
k = S / 192.0
def P(x, y): return (x * k, y * k)

# island mound
d.ellipse([P(40, 138), P(152, 186)], fill=255)
# wave under the island (cut a gap, then a wave band)
d.rectangle([P(0, 160), P(192, 192)], fill=0)
pts = []
for i in range(0, 193):
    x = i
    y = 170 + 6 * math.sin((x / 192.0) * 4 * math.pi)
    pts.append(P(x, y))
for i in range(192, -1, -1):
    x = i
    y = 184 + 6 * math.sin((x / 192.0) * 4 * math.pi)
    pts.append(P(x, y))
d.polygon(pts, fill=255)

# trunk: a curved band from the island up and to the right, tapering
def bez(p0, p1, p2, t):
    a = (1 - t) ** 2; b = 2 * (1 - t) * t; c = t * t
    return (a * p0[0] + b * p1[0] + c * p2[0], a * p0[1] + b * p1[1] + c * p2[1])
p0, p1, p2 = (82, 150), (80, 95), (112, 58)
n = 60
for i in range(n + 1):
    t = i / n
    x, y = bez(p0, p1, p2, t)
    r = 9 - 4 * t
    d.ellipse([P(x - r, y - r), P(x + r, y + r)], fill=255)

top = p2
# fronds: tapered curved leaves from the crown
def frond(angle, length, droop, width):
    a = math.radians(angle)
    tip = (top[0] + math.cos(a) * length, top[1] - math.sin(a) * length + droop)
    ctrl = (top[0] + math.cos(a) * length * 0.55, top[1] - math.sin(a) * length * 0.55 - length * 0.18)
    m = 40
    left, right = [], []
    for i in range(m + 1):
        t = i / m
        x, y = bez(top, ctrl, tip, t)
        # tangent
        x2, y2 = bez(top, ctrl, tip, min(1, t + 0.01))
        tx, ty = x2 - x, y2 - y
        L = math.hypot(tx, ty) or 1
        nx, ny = -ty / L, tx / L
        w = width * (math.sin(math.pi * t) ** 0.6) * (1 - 0.35 * t)
        w = max(w, 0)
        left.append(P(x + nx * w, y + ny * w))
        right.append(P(x - nx * w, y - ny * w))
    d.polygon(left + right[::-1], fill=255)

frond(165, 70, 34, 10)
frond(130, 58, 6, 9)
frond(80, 46, 0, 8)
frond(35, 62, 10, 9)
frond(5, 66, 36, 10)
frond(-30, 44, 30, 7)
# coconuts
for cx, cy in [(106, 70), (117, 72)]:
    d.ellipse([P(cx - 6, cy - 6), P(cx + 6, cy + 6)], fill=255)

im = im.resize((192, 192), Image.LANCZOS)
out = Image.new("RGBA", (192, 192), (255, 255, 255, 0))
out.putalpha(im)
out.save(sys.argv[1])
# preview on dark and light backgrounds, big
prev = Image.new("RGBA", (192 * 3 + 40, 220), (40, 40, 40, 255))
prev.alpha_composite(out, (10, 14))
small = out.resize((48, 48), Image.LANCZOS)
prev.alpha_composite(small, (220, 80))
tiny = out.resize((24, 24), Image.LANCZOS)
prev.alpha_composite(tiny, (300, 92))
prev.save(sys.argv[2])
