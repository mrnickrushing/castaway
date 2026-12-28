#!/usr/bin/env python3
"""Paints Last Tide's own interface kit into Assets/Resources/UI/Kit (no AI, no credits, nothing shared with other games).

    python3 Tools/art/ui_kit.py

  canvas.png  lagoon-blue sailcloth, a seamless tile for panel backgrounds (Image.Type.Tiled)
  frame.png   a driftwood frame with lashed brass corners, 9-sliced (border in UIKit.Kit) and hollow in the middle
  button.png  a light, slightly worn plank-and-canvas button with a top highlight and a bottom lip; greyscale so the
              game tints it (teal for actions, gold for rewards, slate for the rest), 9-sliced
  close.png   a round brass-rimmed close button with a rope-dark X
  card.png    an inner card: a lighter canvas tile with a thin brass edge, 9-sliced (panels, list rows)
  slot.png    a tile of pale sand in a dark wooden rim, 9-sliced: every item picture sits on one
  plank.png   the wooden sign each screen's title is painted on, 9-sliced

Everything is drawn from seeded noise, so a rerun gives the same pictures.
"""
import os
import numpy as np
from PIL import Image, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
OUT = os.path.join(ROOT, "Assets", "Resources", "UI", "Kit")
rng = np.random.default_rng(1720)


def noise(h, w, scale, octaves=4, seed=0, tile=True):
    """Tileable value noise in 0..1."""
    r = np.random.default_rng(seed)
    out = np.zeros((h, w))
    amp, total = 1.0, 0.0
    for o in range(octaves):
        cells = max(1, int(scale * (2 ** o)))
        g = r.random((cells, cells))
        ys = np.linspace(0, cells, h, endpoint=False)
        xs = np.linspace(0, cells, w, endpoint=False)
        y0 = np.floor(ys).astype(int); x0 = np.floor(xs).astype(int)
        fy = ys - y0; fx = xs - x0
        fy = fy * fy * (3 - 2 * fy); fx = fx * fx * (3 - 2 * fx)
        y1 = (y0 + 1) % cells; x1 = (x0 + 1) % cells
        a = g[y0][:, x0]; b = g[y0][:, x1]; c = g[y1][:, x0]; d = g[y1][:, x1]
        top = a + (b - a) * fx[None, :]; bot = c + (d - c) * fx[None, :]
        out += amp * (top + (bot - top) * fy[:, None])
        total += amp; amp *= 0.5
    return out / total


def save(name, rgba):
    os.makedirs(OUT, exist_ok=True)
    img = Image.fromarray(np.clip(rgba * 255, 0, 255).astype(np.uint8), "RGBA")
    img.save(os.path.join(OUT, name))
    print("wrote", os.path.join(OUT, name), img.size)


def weave(h, w, pitch=4.0, seed=3):
    """Sailcloth: crossing threads, each a little uneven, with slubs."""
    y, x = np.mgrid[0:h, 0:w].astype(float)
    warp = 0.5 + 0.5 * np.cos(2 * np.pi * x / pitch)
    weft = 0.5 + 0.5 * np.cos(2 * np.pi * y / pitch)
    over = ((np.floor(x / pitch) + np.floor(y / pitch)) % 2)
    t = np.where(over > 0, warp * 0.7 + weft * 0.3, weft * 0.7 + warp * 0.3)
    slub = noise(h, w, 16, 2, seed)
    return t * 0.75 + slub * 0.25


def canvas_tile(n=256):
    base = np.array([0.085, 0.215, 0.245])         # sailcloth dyed lagoon blue (a sea-green black read as an empty screen)
    stain = noise(n, n, 3, 4, 11)                   # tea-dark weathering
    salt = noise(n, n, 6, 3, 12)
    w = weave(n, n, 4.0, 13)
    col = base[None, None, :] * (0.82 + 0.34 * w[..., None])
    col *= (0.86 + 0.28 * stain[..., None])
    col = col + np.array([0.04, 0.035, 0.02])[None, None, :] * np.clip(salt - 0.55, 0, 1)[..., None] * 3  # dried salt
    a = np.ones((n, n, 1))
    return np.concatenate([col, a], axis=2)


def wood(h, w, seed, along_x=True):
    """Weathered driftwood: silver-brown with long grain and darker checks."""
    if not along_x:
        return np.transpose(wood(w, h, seed, True), (1, 0, 2))
    r = np.random.default_rng(seed)
    y, x = np.mgrid[0:h, 0:w].astype(float)
    wob = noise(h, w, 2, 3, seed) * 9
    grain = 0.5 + 0.5 * np.sin((y + wob) * 0.9 + noise(h, w, 4, 2, seed + 1) * 6)
    fine = noise(h, w, 24, 2, seed + 2)
    base = np.array([0.47, 0.41, 0.33])
    col = base[None, None, :] * (0.72 + 0.22 * grain[..., None] + 0.16 * fine[..., None])
    checks = (noise(h, w, 10, 1, seed + 3) > 0.82) * 0.35
    col *= (1 - checks[..., None])
    return col


def frame(n=192, b=30):
    """Driftwood frame b px wide, lit from the top-left, brass corner plates with rivets. Hollow inside."""
    img = np.zeros((n, n, 4))
    top = wood(b, n, 21, True); bot = wood(b, n, 22, True)
    left = wood(n, b, 23, False); right = wood(n, b, 24, False)
    img[:b, :, :3] = top; img[n - b:, :, :3] = bot
    img[:, :b, :3] = np.maximum(img[:, :b, :3], left); img[:, n - b:, :3] = np.maximum(img[:, n - b:, :3], right)
    y, x = np.mgrid[0:n, 0:n].astype(float)
    edge = np.minimum(np.minimum(x, n - 1 - x), np.minimum(y, n - 1 - y))
    inside = edge < b
    img[..., 3] = inside
    # Bevel: light on the top/left faces of each board, shadow on the bottom/right.
    d_out = edge / b
    bevel = np.where(d_out < 0.18, 1.18, np.where(d_out > 0.82, 0.72, 1.0))
    img[..., :3] *= bevel[..., None]
    # Inner shadow line where the frame meets the canvas.
    shade = np.clip(1 - np.abs(edge - (b - 1)) / 2.0, 0, 1)
    img[..., :3] *= (1 - 0.5 * shade[..., None])
    # Brass corners.
    brass = np.array([0.7, 0.53, 0.25])   # aged, not toy-bright
    for cy, cx in [(0, 0), (0, n - 1), (n - 1, 0), (n - 1, n - 1)]:
        dy = np.abs(y - cy); dx = np.abs(x - cx)
        plate = (dy < b * 1.25) & (dx < b * 1.25)
        light = 0.78 + 0.34 * noise(n, n, 8, 2, 31) + 0.18 * np.clip(1 - (dy + dx) / (b * 2.5), 0, 1)
        img[plate, :3] = (brass[None, :] * light[plate][:, None])
        img[plate, 3] = 1
        # rivet
        ry = abs(cy - b * 0.62); rx = abs(cx - b * 0.62)
        rd = np.sqrt((y - ry) ** 2 + (x - rx) ** 2)
        riv = rd < 4.2
        img[riv, :3] = brass * 0.55 + (np.clip(1 - rd[riv] / 4.2, 0, 1)[:, None] * 0.6)
        # plate rim
        rim = plate & ((np.abs(dy - b * 1.25) < 1.4) | (np.abs(dx - b * 1.25) < 1.4))
        img[rim, :3] *= 0.55
    # A dark outer edge so the frame reads on any background.
    outer = edge < 1.5
    img[outer, :3] *= 0.45
    return img


def rounded_mask(h, w, r):
    y, x = np.mgrid[0:h, 0:w].astype(float) + 0.5
    dx = np.maximum(0, np.maximum(r - x, x - (w - r)))
    dy = np.maximum(0, np.maximum(r - y, y - (h - r)))
    d = np.sqrt(dx * dx + dy * dy)
    return np.clip(r - d + 0.5, 0, 1), y, x


def button(h=96, w=96, r=18):
    """Greyscale so the game can tint it: a light face with canvas grain, a top highlight, a darker bottom lip."""
    m, y, x = rounded_mask(h, w, r)
    face = 0.95 + 0.07 * weave(h, w, 3.0, 41) - 0.06 * noise(h, w, 4, 3, 42)
    t = y / h
    light = np.where(t < 0.12, 1.12, 1.0) * (1.04 - 0.16 * t)
    lip = t > 0.84
    g = face * light
    g = np.where(lip, g * 0.62, g)
    # 1-2 px dark rim
    m_in, _, _ = rounded_mask(h - 4, w - 4, r - 2)
    rim = m - np.pad(m_in, 2)
    g = np.where(rim > 0.5, 0.35, g)
    img = np.zeros((h, w, 4))
    img[..., 0] = img[..., 1] = img[..., 2] = g
    img[..., 3] = m
    return img


def close_button(n=128):
    y, x = np.mgrid[0:n, 0:n].astype(float) + 0.5
    c = n / 2
    d = np.sqrt((x - c) ** 2 + (y - c) ** 2)
    R = n / 2 - 2
    img = np.zeros((n, n, 4))
    img[..., 3] = np.clip(R - d + 0.5, 0, 1)
    brass = np.array([0.86, 0.66, 0.3])
    ring = d > R - 12
    shade = 0.75 + 0.45 * np.clip((c - y) / n + 0.5, 0, 1)
    img[..., :3] = np.where(ring[..., None], brass[None, None, :] * shade[..., None],
                            np.array([0.1, 0.13, 0.135])[None, None, :] * (0.85 + 0.3 * weave(n, n, 4, 51)[..., None]))
    img[np.abs(d - (R - 12)) < 1.5, :3] *= 0.4
    # The X: two rounded strokes in cream.
    def seg(ax, ay, bx, by, wdt):
        px, py = x - ax, y - ay
        vx, vy = bx - ax, by - ay
        t = np.clip((px * vx + py * vy) / (vx * vx + vy * vy), 0, 1)
        dd = np.sqrt((px - vx * t) ** 2 + (py - vy * t) ** 2)
        return np.clip(wdt - dd, 0, 1)
    k = n * 0.3
    xs = np.maximum(seg(c - k * 0.62, c - k * 0.62, c + k * 0.62, c + k * 0.62, 6.5), seg(c + k * 0.62, c - k * 0.62, c - k * 0.62, c + k * 0.62, 6.5))
    cream = np.array([0.98, 0.94, 0.84])
    img[..., :3] = img[..., :3] * (1 - xs[..., None]) + cream[None, None, :] * xs[..., None]
    return img


def card(n=96, r=12):
    m, y, x = rounded_mask(n, n, r)
    base = np.array([0.135, 0.32, 0.35])
    col = base[None, None, :] * (0.96 + 0.06 * noise(n, n, 6, 2, 61)[..., None])   # 9-sliced: a weave here stretches into a grid
    m_in, _, _ = rounded_mask(n - 4, n - 4, r - 2)
    rim = m - np.pad(m_in, 2)
    brass = np.array([0.7, 0.55, 0.28])
    col = np.where((rim > 0.4)[..., None], brass[None, None, :], col)
    return np.concatenate([col, m[..., None]], axis=2)


def slot(n=96, r=14):
    m, y, x = rounded_mask(n, n, r)
    grains = noise(n, n, 30, 2, 71)
    sand = np.array([0.80, 0.70, 0.53])
    col = sand[None, None, :] * (0.9 + 0.16 * grains[..., None]) * (1.06 - 0.16 * (y / n))[..., None]
    # Set into the rim: shade falls from the top and left edges.
    edge = np.minimum(np.minimum(x, n - x), np.minimum(y, n - y))
    col *= (1 - 0.34 * np.clip(1 - (np.minimum(x, y) - 5) / 9, 0, 1))[..., None]
    m_in, _, _ = rounded_mask(n - 10, n - 10, r - 4)
    rim = m - np.pad(m_in, 5)
    wd = np.array([0.33, 0.235, 0.15])[None, None, :] * (0.85 + 0.3 * noise(n, n, 10, 2, 72)[..., None])
    wd = np.where((edge < 1.8)[..., None], wd * 0.5, wd)
    col = col * (1 - rim[..., None]) + wd * rim[..., None]
    return np.concatenate([col, m[..., None]], axis=2)


def plank(h=96, w=256, r=10):
    m, y, x = rounded_mask(h, w, r)
    col = wood(h, w, 81, True) * np.array([1.12, 0.93, 0.74])[None, None, :]
    t = y / h
    col *= (np.where(t < 0.07, 1.35, 1.0) * np.where(t > 0.88, 0.6, 1.0) * (1.06 - 0.2 * t))[..., None]
    seam = np.abs(t - 0.5) < 0.012
    col[seam] *= 0.6
    m_in, _, _ = rounded_mask(h - 5, w - 5, r - 2)
    rim = m - np.pad(m_in, ((2, 3), (2, 3)))
    col = np.where((rim > 0.5)[..., None], col * 0.35, col)
    for cx in (22, w - 22):
        for cy in (h * 0.26, h * 0.72):
            d = np.sqrt((x - cx) ** 2 + (y - cy) ** 2)
            nail = d < 5
            col[nail] = np.array([0.72, 0.56, 0.3]) * (1.15 - 0.09 * d[nail])[:, None]
            col[(d >= 5) & (d < 6.5)] *= 0.45
    return np.concatenate([col, m[..., None]], axis=2)


if __name__ == "__main__":
    save("canvas.png", canvas_tile())
    save("frame.png", frame())
    save("button.png", button())
    save("close.png", close_button())
    save("card.png", card())
    save("slot.png", slot())
    save("plank.png", plank())
