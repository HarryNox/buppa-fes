#!/usr/bin/env python3
# tako:run python3 Tools/Icon/make_icon.py
"""アプリのアイコン（1024×1024）を、タイトルのロゴから作る。

  python3 Tools/Icon/make_icon.py        # Assets/_Project/Art/Icon/AppIcon.png を書き出す

ロゴはタイトル画面と同じ作り：Dela Gothic One の「ぶっぱ／フェス」を金色（1, 0.82, 0.3）で、
濃い赤（0.55, 0.08, 0.22）の太い縁取りと、紫がかった影を落とす（MenuSceneBuilder の Logo）。
背景は夜祭りの空（紺→紫）に、提灯の連なりと、ロゴの後ろに開く花火。
角を丸めた正方形を、まわりに少し余白を残して置く（macOS の Dock で他のアプリと大きさが揃う）。
Python 3 + Pillow。乱数は固定なので、何度実行しても同じ画像になる。
"""
from __future__ import annotations

import math
import os
import random
import sys

from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
FONT = os.path.join(ROOT, "Assets", "_Project", "Fonts", "DelaGothicOne-Subset.ttf")
OUT = os.path.join(ROOT, "Assets", "_Project", "Art", "Icon", "AppIcon.png")

SIZE = 1024
SS = 2  # draw at 2x, then downsample for smooth edges
GOLD = (255, 209, 77)
DEEP_RED = (140, 20, 56)
SHADOW = (20, 3, 31)
SKY_TOP = (24, 17, 74)
SKY_BOTTOM = (92, 30, 104)
LANTERNS = [(255, 112, 82), (255, 214, 102), (255, 164, 216), (255, 244, 214), (255, 128, 64)]


def rounded_mask(size: int, inset: int, radius: int) -> Image.Image:
    m = Image.new("L", (size, size), 0)
    ImageDraw.Draw(m).rounded_rectangle((inset, inset, size - inset - 1, size - inset - 1), radius=radius, fill=255)
    return m


def sky(size: int) -> Image.Image:
    img = Image.new("RGB", (size, size))
    d = ImageDraw.Draw(img)
    for y in range(size):
        k = y / (size - 1)
        c = tuple(int(SKY_TOP[i] + (SKY_BOTTOM[i] - SKY_TOP[i]) * k) for i in range(3))
        d.line((0, y, size, y), fill=c)
    return img


def firework(layer: Image.Image, cx: float, cy: float, r: float, color, rng: random.Random, rays: int = 30):
    d = ImageDraw.Draw(layer)
    for i in range(rays):
        a = i / rays * math.tau + rng.uniform(-0.04, 0.04)
        r0 = r * 0.28
        r1 = r * rng.uniform(0.85, 1.0)
        for t in range(10):
            k = t / 9
            rr = r0 + (r1 - r0) * k
            x, y = cx + math.cos(a) * rr, cy + math.sin(a) * rr
            s = (1.0 - 0.6 * k) * r * 0.026
            alpha = int(255 * (0.35 + 0.65 * k))
            d.ellipse((x - s, y - s, x + s, y + s), fill=color + (alpha,))


def lantern_string(layer: Image.Image, size: int, rng: random.Random):
    d = ImageDraw.Draw(layer)
    # a sagging string across the top, lanterns hanging from it
    pts = []
    for i in range(41):
        k = i / 40
        x = size * (-0.05 + 1.1 * k)
        y = size * (0.20 + 0.07 * math.sin(k * math.pi))
        pts.append((x, y))
    d.line(pts, fill=(40, 22, 60, 255), width=int(size * 0.006))
    for i in range(1, 40, 3):
        x, y = pts[i]
        c = LANTERNS[(i // 3) % len(LANTERNS)]
        w, h = size * 0.028, size * 0.036
        d.ellipse((x - w, y, x + w, y + 2 * h), fill=c + (255,))
        d.rectangle((x - w * 0.45, y - size * 0.004, x + w * 0.45, y + size * 0.006), fill=(50, 26, 60, 255))


def text_layer(size: int, lines: list[str], font_px: int, centers: list[float]) -> tuple[Image.Image, Image.Image, Image.Image]:
    """Gold fill, red outline and shadow layers of the stacked logo (one line per center height)."""
    font = ImageFont.truetype(FONT, font_px)
    fill = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    outline = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    shadow = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    stroke = int(font_px * 0.09)
    off = font_px * 0.06
    for line, cy in zip(lines, centers):
        at = (size / 2, cy)
        ImageDraw.Draw(shadow).text((at[0] + off, at[1] + off * 1.2), line, font=font, anchor="mm", fill=SHADOW + (230,),
                                    stroke_width=stroke, stroke_fill=SHADOW + (230,))
        ImageDraw.Draw(outline).text(at, line, font=font, anchor="mm", fill=DEEP_RED + (255,), stroke_width=stroke,
                                     stroke_fill=DEEP_RED + (255,))
        ImageDraw.Draw(fill).text(at, line, font=font, anchor="mm", fill=GOLD + (255,))
    return fill, outline, shadow


def main() -> int:
    if not os.path.exists(FONT):
        print(f"font not found: {FONT}", file=sys.stderr)
        return 1
    rng = random.Random(20261216)
    S = SIZE * SS
    canvas = sky(S).convert("RGBA")

    glow = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    firework(glow, S * 0.5, S * 0.6, S * 0.44, (255, 196, 92), rng, rays=36)
    firework(glow, S * 0.18, S * 0.82, S * 0.2, (255, 140, 200), rng, rays=22)
    firework(glow, S * 0.84, S * 0.84, S * 0.18, (120, 220, 255), rng, rays=22)
    canvas.alpha_composite(glow.filter(ImageFilter.GaussianBlur(S * 0.012)))
    canvas.alpha_composite(glow)

    moon = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    ImageDraw.Draw(moon).ellipse((S * 0.08, S * 0.06, S * 0.2, S * 0.18), fill=(250, 244, 226, 255))
    canvas.alpha_composite(moon.filter(ImageFilter.GaussianBlur(S * 0.02)))
    canvas.alpha_composite(moon)

    lanterns = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    lantern_string(lanterns, S, rng)
    canvas.alpha_composite(lanterns.filter(ImageFilter.GaussianBlur(S * 0.01)))
    canvas.alpha_composite(lanterns)

    fill, outline, shadow = text_layer(S, ["ぶっぱ", "フェス"], int(S * 0.235), [S * 0.49, S * 0.75])
    canvas.alpha_composite(shadow.filter(ImageFilter.GaussianBlur(S * 0.006)))
    canvas.alpha_composite(outline)
    canvas.alpha_composite(fill)

    # Rounded tile with a small margin, then a soft drop shadow under it.
    inset = int(S * 0.04)
    mask = rounded_mask(S, inset, int(S * 0.2))
    tile = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    tile.paste(canvas, (0, 0), mask)
    under = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    under.paste((0, 0, 0, 110), (0, int(S * 0.008)), mask)
    under = under.filter(ImageFilter.GaussianBlur(S * 0.01))
    under.alpha_composite(tile)

    out = under.resize((SIZE, SIZE), Image.LANCZOS)
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    out.save(OUT, optimize=True)
    print(f"wrote {os.path.relpath(OUT, ROOT)}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
