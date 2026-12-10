"""Generates placeholder UI/environment art for VinoAge.

Run:  python Tools/generate_placeholder_art.py
Output: Assets/VinoAge/Art/Generated/*.png  (overwrite any of them with real art later,
        keeping the same file name, and every reference in Unity updates automatically).
"""
import math
import os
import random

from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "Assets", "VinoAge", "Art", "Generated")
FONTS = "C:/Windows/Fonts"
SS = 4  # supersampling factor

GOLD_TOP = (255, 226, 150)
GOLD_MID = (214, 162, 72)
GOLD_BOT = (128, 82, 30)
WINE = (110, 18, 40)
WINE_DARK = (52, 8, 20)
INK = (14, 10, 14)

random.seed(7)


def font(name, size):
    for n in (name, "georgiab.ttf", "timesbd.ttf"):
        try:
            return ImageFont.truetype(os.path.join(FONTS, n), size)
        except OSError:
            continue
    return ImageFont.load_default()


def vgradient(w, h, stops):
    """stops: list of (t, (r,g,b[,a]))."""
    img = Image.new("RGBA", (w, h))
    px = img.load()
    for y in range(h):
        t = y / max(1, h - 1)
        for i in range(len(stops) - 1):
            t0, c0 = stops[i]
            t1, c1 = stops[i + 1]
            if t0 <= t <= t1:
                k = (t - t0) / max(1e-6, t1 - t0)
                c = tuple(int(c0[j] + (c1[j] - c0[j]) * k) for j in range(len(c0)))
                if len(c) == 3:
                    c = c + (255,)
                break
        for x in range(w):
            px[x, y] = c
    return img


def gold_fill(mask):
    w, h = mask.size
    g = vgradient(w, h, [(0, GOLD_TOP), (0.5, GOLD_MID), (1, GOLD_BOT)])
    out = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    out.paste(g, (0, 0), mask)
    return out


def down(img, size):
    return img.resize(size, Image.LANCZOS)


def save(img, name):
    os.makedirs(OUT, exist_ok=True)
    img.save(os.path.join(OUT, name))
    print("wrote", name, img.size)


# ---------------------------------------------------------------- UI pieces
def rounded_panel(w, h, radius, fill_stops, border, border_w, inner_line=None, corners=False):
    W, H, R = w * SS, h * SS, radius * SS
    img = vgradient(W, H, fill_stops)
    mask = Image.new("L", (W, H), 0)
    ImageDraw.Draw(mask).rounded_rectangle([0, 0, W - 1, H - 1], R, fill=255)
    base = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    base.paste(img, (0, 0), mask)
    d = ImageDraw.Draw(base)
    bw = border_w * SS
    d.rounded_rectangle([bw // 2, bw // 2, W - 1 - bw // 2, H - 1 - bw // 2], R, outline=border, width=bw)
    if inner_line:
        off = inner_line[0] * SS
        d.rounded_rectangle([off, off, W - 1 - off, H - 1 - off], max(1, R - off),
                            outline=inner_line[1], width=max(1, SS))
    if corners:
        s = 10 * SS
        for cx, cy in ((bw * 2, bw * 2), (W - bw * 2, bw * 2), (bw * 2, H - bw * 2), (W - bw * 2, H - bw * 2)):
            d.polygon([(cx, cy - s), (cx + s, cy), (cx, cy + s), (cx - s, cy)], fill=GOLD_MID + (255,),
                      outline=GOLD_TOP + (255,))
    return down(base, (w, h))


def make_panel():
    img = rounded_panel(512, 512, 28,
                        [(0, (34, 20, 28, 238)), (1, (12, 8, 12, 242))],
                        GOLD_MID + (255,), 4, inner_line=(14, (150, 108, 52, 200)), corners=True)
    save(img, "ui_panel_frame.png")


def make_button():
    img = rounded_panel(256, 80, 14,
                        [(0, (150, 34, 58)), (0.55, WINE), (1, WINE_DARK)],
                        GOLD_MID + (255,), 3, inner_line=(7, (255, 200, 140, 90)))
    save(img, "ui_button.png")


def make_button_secondary():
    img = rounded_panel(256, 80, 14,
                        [(0, (58, 50, 58)), (1, (22, 18, 24))],
                        (150, 120, 80, 255), 3)
    save(img, "ui_button_secondary.png")


def make_input():
    img = rounded_panel(256, 64, 10,
                        [(0, (6, 4, 8, 235)), (1, (20, 14, 18, 235))],
                        (120, 88, 48, 255), 2)
    save(img, "ui_input_field.png")


def make_key():
    img = rounded_panel(96, 96, 14,
                        [(0, (70, 56, 60)), (1, (30, 22, 28))],
                        (140, 104, 60, 255), 2, inner_line=(5, (255, 230, 190, 50)))
    save(img, "ui_key.png")


def make_toggle():
    bg = rounded_panel(64, 64, 10, [(0, (6, 4, 8)), (1, (24, 16, 20))], GOLD_MID + (255,), 3)
    save(bg, "ui_toggle_bg.png")
    W = 64 * SS
    chk = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    ImageDraw.Draw(chk).line([(14 * SS, 34 * SS), (27 * SS, 47 * SS), (50 * SS, 18 * SS)],
                             fill=GOLD_TOP + (255,), width=8 * SS, joint="curve")
    save(down(chk, (64, 64)), "ui_toggle_check.png")


def make_divider():
    W, H = 512 * SS, 32 * SS
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    cy = H // 2
    for x in range(W):
        a = int(255 * (1 - abs(x - W / 2) / (W / 2)) ** 0.6)
        d.line([(x, cy - SS), (x, cy + SS)], fill=GOLD_MID + (a,))
    s = 10 * SS
    d.polygon([(W // 2, cy - s), (W // 2 + s, cy), (W // 2, cy + s), (W // 2 - s, cy)],
              fill=GOLD_TOP + (255,), outline=GOLD_BOT + (255,))
    for k in (-1, 1):
        x = W // 2 + k * 26 * SS
        d.ellipse([x - 4 * SS, cy - 4 * SS, x + 4 * SS, cy + 4 * SS], fill=GOLD_MID + (255,))
    save(down(img, (512, 32)), "ui_divider.png")


# ---------------------------------------------------------------- emblem / logo
def draw_grapes(d, cx, cy, r, color_fn):
    """Cluster of grapes pointing down, centered at (cx, cy) top."""
    rows = [4, 3, 3, 2, 1]
    y = cy
    for n in rows:
        x0 = cx - (n - 1) * r
        for i in range(n):
            x = x0 + i * 2 * r
            d.ellipse([x - r, y - r, x + r, y + r], fill=color_fn(), outline=(20, 0, 10, 255), width=max(1, r // 6))
            d.ellipse([x - r * 0.45, y - r * 0.6, x - r * 0.05, y - r * 0.2], fill=(255, 210, 230, 110))
        y += int(r * 1.7)


def make_crest():
    W = 256 * SS
    img = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    # shield
    pts = [(W * 0.15, W * 0.12), (W * 0.85, W * 0.12), (W * 0.85, W * 0.5), (W * 0.5, W * 0.93), (W * 0.15, W * 0.5)]
    d.polygon(pts, fill=WINE_DARK + (255,))
    d.line(pts + [pts[0]], fill=GOLD_MID + (255,), width=8 * SS, joint="curve")
    # vine leaf + grapes
    d.ellipse([W * 0.52, W * 0.18, W * 0.72, W * 0.32], fill=(70, 120, 50, 255))
    d.line([(W * 0.5, W * 0.2), (W * 0.5, W * 0.32)], fill=(90, 60, 30, 255), width=4 * SS)
    draw_grapes(d, int(W * 0.5), int(W * 0.36), int(W * 0.055),
                lambda: (random.randint(90, 130), 20, random.randint(60, 90), 255))
    save(down(img, (256, 256)), "crest_icon.png")


def make_logo():
    W, H = 1024 * SS, 320 * SS
    f = font("georgiab.ttf", 150 * SS)
    text = "VINOAGE"
    mask = Image.new("L", (W, H), 0)
    md = ImageDraw.Draw(mask)
    bbox = md.textbbox((0, 0), text, font=f)
    tw = bbox[2] - bbox[0]
    tx, ty = (W - tw) // 2 - bbox[0], 30 * SS
    md.text((tx, ty), text, font=f, fill=255)
    outline = mask.filter(ImageFilter.MaxFilter(13))
    glow = outline.filter(ImageFilter.GaussianBlur(14 * SS))

    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    img.paste(Image.new("RGBA", (W, H), (160, 20, 50, 170)), (0, 0), glow)
    img.paste(Image.new("RGBA", (W, H), INK + (255,)), (0, 0), outline)
    img.alpha_composite(gold_fill(mask))

    sub = "CHRONICLES OF THE VINE"
    fs = font("georgia.ttf", 40 * SS)
    sb = md.textbbox((0, 0), sub, font=fs)
    smask = Image.new("L", (W, H), 0)
    ImageDraw.Draw(smask).text(((W - (sb[2] - sb[0])) // 2 - sb[0], 220 * SS), sub, font=fs, fill=255)
    img.paste(Image.new("RGBA", (W, H), INK + (255,)), (0, 0), smask.filter(ImageFilter.MaxFilter(7)))
    img.alpha_composite(gold_fill(smask))
    # small diamonds flanking the subtitle
    d = ImageDraw.Draw(img)
    for k in (-1, 1):
        cx = W // 2 + k * ((sb[2] - sb[0]) // 2 + 40 * SS)
        cy = 248 * SS
        s = 12 * SS
        d.polygon([(cx, cy - s), (cx + s, cy), (cx, cy + s), (cx - s, cy)], fill=GOLD_MID + (255,))
    save(down(img, (1024, 320)), "logo_vinoage.png")


# ---------------------------------------------------------------- environment
def make_sky():
    """Equirectangular panorama (2:1) for Skybox/Panoramic."""
    W, H = 2048, 1024
    img = vgradient(W, H, [
        (0.0, (6, 6, 18)),
        (0.30, (20, 14, 40)),
        (0.44, (72, 22, 48)),
        (0.50, (170, 70, 50)),   # horizon glow
        (0.53, (40, 16, 22)),
        (1.0, (8, 6, 8)),
    ])
    d = ImageDraw.Draw(img)
    for _ in range(1400):  # stars
        x, y = random.randrange(W), int(random.random() ** 1.6 * H * 0.44)
        b = random.randint(120, 255)
        d.point((x, y), fill=(b, b, min(255, b + 20), 255))
        if random.random() < 0.05:
            d.ellipse([x - 1, y - 1, x + 1, y + 1], fill=(b, b, 255, 255))
    # moon with halo
    mx, my, mr = int(W * 0.62), int(H * 0.22), 26
    halo = Image.new("L", (W, H), 0)
    ImageDraw.Draw(halo).ellipse([mx - mr * 4, my - mr * 4, mx + mr * 4, my + mr * 4], fill=90)
    img.paste(Image.new("RGBA", (W, H), (255, 220, 200, 255)), (0, 0), halo.filter(ImageFilter.GaussianBlur(40)))
    d.ellipse([mx - mr, my - mr, mx + mr, my + mr], fill=(255, 236, 214, 255))
    # mountain silhouettes (two layers, seamless across the wrap)
    for layer, (base, amp, col) in enumerate([(0.47, 70, (34, 14, 26)), (0.495, 40, (16, 8, 12))]):
        pts = [(0, H)]
        phase = [random.random() * 6.28 for _ in range(4)]
        for x in range(0, W + 1, 4):
            t = x / W * 2 * math.pi
            y = H * base - amp * (0.55 * math.sin(3 * t + phase[0]) + 0.3 * math.sin(7 * t + phase[1])
                                  + 0.15 * math.sin(17 * t + phase[2]) + 0.4)
            pts.append((x, y))
        pts.append((W, H))
        d.polygon(pts, fill=col + (255,))
    save(img, "sky_panorama.png")


def make_ground():
    S = 512
    noise = Image.effect_noise((S, S), 60).convert("L")
    tiled = Image.new("L", (S * 3, S * 3))
    for i in range(3):
        for j in range(3):
            tiled.paste(noise, (i * S, j * S))
    tiled = tiled.filter(ImageFilter.GaussianBlur(3)).crop((S, S, 2 * S, 2 * S))
    base = Image.merge("RGBA", (
        tiled.point(lambda v: 40 + v // 4),
        tiled.point(lambda v: 34 + v // 5),
        tiled.point(lambda v: 32 + v // 5),
        Image.new("L", (S, S), 255),
    ))
    d = ImageDraw.Draw(base)
    # flagstone grid with offset rows (tileable: 4 rows x 4 cols)
    step = S // 4
    for r in range(4):
        y = r * step
        d.line([(0, y), (S, y)], fill=(14, 10, 10, 255), width=4)
        off = (step // 2) if r % 2 else 0
        for c in range(5):
            x = (c * step + off) % S
            d.line([(x, y), (x, y + step)], fill=(14, 10, 10, 255), width=4)
    save(base, "ground_stone.png")


def make_soft_particle():
    S = 64
    img = Image.new("RGBA", (S, S), (255, 255, 255, 0))
    px = img.load()
    for y in range(S):
        for x in range(S):
            r = math.hypot(x - S / 2 + 0.5, y - S / 2 + 0.5) / (S / 2)
            px[x, y] = (255, 255, 255, int(255 * max(0.0, 1 - r) ** 2))
    save(img, "fx_soft_particle.png")


if __name__ == "__main__":
    make_soft_particle()
    make_panel()
    make_button()
    make_button_secondary()
    make_input()
    make_key()
    make_toggle()
    make_divider()
    make_crest()
    make_logo()
    make_sky()
    make_ground()
