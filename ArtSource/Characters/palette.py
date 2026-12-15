"""ぶっぱフェス キャラクター用パレット（敵・武器共通）。

256x256 の PNG を 8x8 マス（1 マス 32px）に分け、各マスを 1 色で塗る。
メッシュの各面は UV をマスの中心付近に置くことで色が決まる。
発光させたいマス（GLOW_*）は、別画像のエミッションマップにだけ色が入る。

Blender に依存しないので、単体でも `python3 palette.py <出力先>` で画像を書き出せる。
"""
import json
import os
import struct
import sys
import zlib

GRID = 8          # 8x8 マス
CELL = 32         # 1 マスのピクセル数
SIZE = GRID * CELL

# (名前, 行, 列, sRGB 16 進, 発光するか)
# 行 0: 提灯の赤・橙  行 1: ネオンピンク系  行 2: シアン・青  行 3: 緑・木・縄
# 行 4: 無彩色・金属  行 5-6: 発光色  行 7: 予備（肌・特殊）
_ENTRIES = [
    # row 0 — 提灯の暖色
    ("RED",         0, 0, "E8302C", False),
    ("RED_DEEP",    0, 1, "A3162B", False),
    ("ORANGE",      0, 2, "FF7A1A", False),
    ("AMBER",       0, 3, "FFAA2B", False),
    ("YELLOW",      0, 4, "FFD84D", False),
    ("CREAM",       0, 5, "FFF0D4", False),
    ("WHITE",       0, 6, "F6F6FA", False),
    ("GOLD",        0, 7, "E6AE2E", False),
    # row 1 — ピンク・紫
    ("PINK",        1, 0, "FF3E8F", False),
    ("PINK_LIGHT",  1, 1, "FF94C2", False),
    ("MAGENTA",     1, 2, "C42A8F", False),
    ("PURPLE",      1, 3, "7A3BD1", False),
    ("LAVENDER",    1, 4, "B59BFF", False),
    ("PEACH",       1, 5, "FFC4A6", False),
    ("CORAL",       1, 6, "FF6457", False),
    ("PLUM",        1, 7, "5E1A44", False),
    # row 2 — シアン・青
    ("CYAN",        2, 0, "22DDF0", False),
    ("TEAL",        2, 1, "13A1B4", False),
    ("SKY",         2, 2, "5AB6FF", False),
    ("BLUE",        2, 3, "2F5DE2", False),
    ("NAVY",        2, 4, "1F2A63", False),
    ("INDIGO",      2, 5, "2E2066", False),
    ("MINT",        2, 6, "7AF2CF", False),
    ("ICE",         2, 7, "D2F6FF", False),
    # row 3 — 緑・竹・木・縄
    ("LIME",        3, 0, "A6EB3C", False),
    ("GREEN",       3, 1, "35B25A", False),
    ("BAMBOO",      3, 2, "86BE45", False),
    ("BAMBOO_DARK", 3, 3, "4C862C", False),
    ("STRAW",       3, 4, "E8C878", False),
    ("WOOD_LIGHT",  3, 5, "CF8E50", False),
    ("WOOD",        3, 6, "8C5230", False),
    ("WOOD_DARK",   3, 7, "4D2A1C", False),
    # row 4 — 無彩色・金属
    ("INK",         4, 0, "16161F", False),
    ("CHARCOAL",    4, 1, "272A3A", False),
    ("SLATE",       4, 2, "41465C", False),
    ("STEEL",       4, 3, "6F7692", False),
    ("SILVER",      4, 4, "B2B8CC", False),
    ("PAPER",       4, 5, "ECE6D6", False),
    ("BRASS",       4, 6, "CC9C3A", False),
    ("COPPER",      4, 7, "B8663A", False),
    # row 5 — 発光（提灯・ネオン）
    ("GLOW_LANTERN", 5, 0, "FF6428", True),
    ("GLOW_AMBER",   5, 1, "FFB443", True),
    ("GLOW_PINK",    5, 2, "FF4AA2", True),
    ("GLOW_CYAN",    5, 3, "3AF2FF", True),
    ("GLOW_WHITE",   5, 4, "FFF4DC", True),
    ("GLOW_LIME",    5, 5, "B8FF4A", True),
    ("GLOW_PURPLE",  5, 6, "B67BFF", True),
    ("GLOW_RED",     5, 7, "FF2E3A", True),
    # row 6 — 発光（補助）
    ("GLOW_YELLOW",  6, 0, "FFE45A", True),
    ("GLOW_BLUE",    6, 1, "4F8EFF", True),
    ("GLOW_MINT",    6, 2, "5CFFD2", True),
    ("GLOW_GOLD",    6, 3, "FFC83A", True),
    ("GLOW_MAGENTA", 6, 4, "F03CFF", True),
    ("GLOW_ORANGE",  6, 5, "FF8A1E", True),
    ("GLOW_ICE",     6, 6, "B8F4FF", True),
    ("GLOW_HOT",     6, 7, "FFFFFF", True),
    # row 7 — 色違い用のマス（ザコの法被）と予備
    ("VAR_MAIN",     7, 0, "FF7A1A", False),
    ("VAR_SUB",      7, 1, "E8302C", False),
    ("SAND",         7, 2, "D9C29A", False),
    ("OLIVE",        7, 3, "8C8A3A", False),
    ("DUSK",         7, 4, "3A2C55", False),
    ("BERRY",        7, 5, "8E1F5E", False),
    ("SEA",          7, 6, "1E6F8C", False),
    ("BLACK",        7, 7, "0B0B10", False),
]

COLORS = {name: dict(row=r, col=c, hex=h, glow=g) for name, r, c, h, g in _ENTRIES}


def _rgb(hexstr):
    return tuple(int(hexstr[i:i + 2], 16) for i in (0, 2, 4))


def cell_uv(name):
    """色名 → (u, v) マス中心。PNG の上端が行 0（UV の v=1 側）。"""
    e = COLORS[name]
    u = (e["col"] + 0.5) / GRID
    v = 1.0 - (e["row"] + 0.5) / GRID
    return u, v


CELL_UV = 1.0 / GRID


def _write_png(path, width, height, rows_rgb):
    raw = b"".join(b"\x00" + bytes(row) for row in rows_rgb)

    def chunk(tag, data):
        c = struct.pack(">I", len(data)) + tag + data
        return c + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF)

    png = b"\x89PNG\r\n\x1a\n"
    png += chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 2, 0, 0, 0))
    # sRGB チャンク（知覚的レンダリング）で、色空間を明示する
    png += chunk(b"sRGB", b"\x00")
    png += chunk(b"IDAT", zlib.compress(raw, 9))
    png += chunk(b"IEND", b"")
    with open(path, "wb") as f:
        f.write(png)


def _image_rows(emission, override=None):
    grid = [[(0, 0, 0)] * GRID for _ in range(GRID)]
    for name, e in COLORS.items():
        rgb = _rgb((override or {}).get(name, e["hex"]))
        if emission and not e["glow"]:
            rgb = (0, 0, 0)
        grid[e["row"]][e["col"]] = rgb
    rows = []
    for y in range(SIZE):
        row = []
        for x in range(SIZE):
            row.extend(grid[y // CELL][x // CELL])
        rows.append(row)
    return rows


# 色違いパレット：VAR_MAIN / VAR_SUB の 2 マスだけを差し替えた画像（ザコの色違い用）
VARIANTS = {
    "Pink": {"VAR_MAIN": "FF4F9E", "VAR_SUB": "9B2CC8"},
    "Cyan": {"VAR_MAIN": "22CDE8", "VAR_SUB": "2F5DE2"},
    "Lime": {"VAR_MAIN": "93E23A", "VAR_SUB": "1E9C66"},
}

ALBEDO_NAME = "T_BuppaPalette.png"
EMISSION_NAME = "T_BuppaPalette_Emission.png"


def variant_name(v):
    return "T_BuppaPalette_Var%s.png" % v


def write_textures(out_dir, variants=False):
    os.makedirs(out_dir, exist_ok=True)
    a = os.path.join(out_dir, ALBEDO_NAME)
    e = os.path.join(out_dir, EMISSION_NAME)
    _write_png(a, SIZE, SIZE, _image_rows(False))
    _write_png(e, SIZE, SIZE, _image_rows(True))
    out = [a, e]
    if variants:
        for v, ov in VARIANTS.items():
            p = os.path.join(out_dir, variant_name(v))
            _write_png(p, SIZE, SIZE, _image_rows(False, ov))
            out.append(p)
    return out


def write_json(path):
    data = {
        "texture": ALBEDO_NAME,
        "emission": EMISSION_NAME,
        "size": SIZE,
        "grid": GRID,
        "variants": {v: {"texture": variant_name(v), "override": {k: "#" + h for k, h in ov.items()}}
                     for v, ov in VARIANTS.items()},
        "colors": {n: {"row": e["row"], "col": e["col"], "hex": "#" + e["hex"], "glow": e["glow"],
                       "uv": [round(v, 5) for v in cell_uv(n)]}
                   for n, e in COLORS.items()},
    }
    with open(path, "w", encoding="utf-8") as f:
        json.dump(data, f, ensure_ascii=False, indent=1)


if __name__ == "__main__":
    print(write_textures(sys.argv[1] if len(sys.argv) > 1 else ".", variants="--variants" in sys.argv))
