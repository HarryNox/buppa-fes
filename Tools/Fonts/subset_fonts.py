#!/usr/bin/env python3
# tako:run python3 Tools/Fonts/subset_fonts.py
"""
Cut the Japanese UI fonts down to the characters the game actually shows.

The full fonts (Tools/Fonts/source/) hold ~7,000 kanji and weigh 2.5-3.6 MB each, which would
all land in the WebGL download. This script scans every string literal in the game's C# code
(Assets/_Project/Scripts/**/*.cs) for non-ASCII characters, adds printable ASCII and a few
Japanese punctuation marks, and writes subset copies into Assets/_Project/Fonts/.

It also writes small WOFF copies for the WebGL page (Assets/WebGLTemplates/BuppaFes/TemplateData/
fonts/), cut to the characters of the page's own text (the loading screen and error messages), so
the loading screen uses the same lettering as the game before the engine has started.

Re-run it whenever UI text or the WebGL page's text changes (the EditMode test JapaneseFontTests fails if a string uses a
character the subset font lacks):

    python3 Tools/Fonts/subset_fonts.py

Needs fontTools (pip install fonttools). The name table is kept whole so the copyright and the
SIL Open Font License notice stay inside the subset fonts.
"""
import pathlib
import re
import sys

from fontTools import subset
from fontTools.ttLib import TTFont

ROOT = pathlib.Path(__file__).resolve().parents[2]
SCRIPTS = ROOT / "Assets/_Project/Scripts"
SOURCE = ROOT / "Tools/Fonts/source"
OUT = ROOT / "Assets/_Project/Fonts"
TEMPLATE = ROOT / "Assets/WebGLTemplates/BuppaFes"
TEMPLATE_FONTS = TEMPLATE / "TemplateData/fonts"

FONTS = [
    # (source file, output file, must cover every character). The body font draws all HUD and
    # menu text; the display font only draws the logo and headings, so a gap there (e.g. the
    # slider arrows) is reported but not an error.
    ("MPLUSRounded1c-ExtraBold.ttf", "MPLUSRounded1c-ExtraBold-Subset.ttf", True),
    ("DelaGothicOne-Regular.ttf", "DelaGothicOne-Subset.ttf", False),
]

# Always present: printable ASCII and the punctuation Japanese UI text tends to need.
ALWAYS = "".join(chr(c) for c in range(0x20, 0x7F)) + "、。・ー〜「」『』（）！？：／×％＋－…◀▶←→↑↓　"

# C# string literals: regular, interpolated and verbatim ("...", $"...", @"..."). Escapes are
# skipped so an escaped quote does not end the literal.
STRING = re.compile(r'"((?:[^"\\\n]|\\.)*)"')
LINE_COMMENT = re.compile(r"//.*$", re.MULTILINE)
BLOCK_COMMENT = re.compile(r"/\*.*?\*/", re.DOTALL)


def characters_in_code():
    chars = set()
    for path in sorted(SCRIPTS.rglob("*.cs")):
        text = path.read_text(encoding="utf-8")
        text = BLOCK_COMMENT.sub("", text)
        # Strip line comments outside strings: good enough because UI strings never contain "//".
        lines = []
        for line in text.splitlines():
            stripped = line.lstrip()
            if stripped.startswith("//"):
                continue
            lines.append(line)
        for literal in STRING.findall("\n".join(lines)):
            for ch in literal:
                if ord(ch) > 0x7E:
                    chars.add(ch)
    return chars


def characters_in_template():
    chars = set()
    for path in TEMPLATE.glob("*.html"):
        chars.update(ch for ch in path.read_text(encoding="utf-8") if ord(ch) > 0x7E)
    return chars


def subset_options():
    options = subset.Options()
    options.name_IDs = ["*"]          # keep copyright + license (OFL) records
    options.name_languages = ["*"]
    options.name_legacy = True
    options.layout_features = ["*"]   # keep vertical/proportional alternates the font defines
    options.notdef_outline = True
    options.hinting = False           # Unity rasterises with its own hinting
    options.desubroutinize = True
    return options


def write_template_fonts():
    """WOFF (zlib) copies for the WebGL page: the page text plus printable ASCII."""
    text = "".join(sorted(set(ALWAYS) | characters_in_template()))
    TEMPLATE_FONTS.mkdir(parents=True, exist_ok=True)
    for src_name, _, _ in FONTS:
        src = SOURCE / src_name
        out = TEMPLATE_FONTS / (src_name.replace("-Regular", "").replace(".ttf", "-Template.woff"))
        font = TTFont(src)
        options = subset_options()
        options.flavor = "woff"
        sub = subset.Subsetter(options)
        sub.populate(text=text)
        sub.subset(font)
        font.flavor = "woff"
        font.save(out)
        print(f"  {out.relative_to(ROOT)}: {out.stat().st_size / 1024:.1f} KB")


def main():
    code_chars = characters_in_code()
    wanted = set(ALWAYS) | code_chars
    text = "".join(sorted(wanted))
    print(f"{len(code_chars)} non-ASCII characters in code strings, {len(wanted)} in total")

    OUT.mkdir(parents=True, exist_ok=True)
    status = 0
    for src_name, out_name, required in FONTS:
        src = SOURCE / src_name
        out = OUT / out_name
        font = TTFont(src)
        cmap = font.getBestCmap()
        missing = [ch for ch in code_chars if ord(ch) not in cmap]
        if missing:
            print(f"  {src_name}: no glyph for {''.join(sorted(missing))}", file=sys.stderr)
            if required:
                status = 1

        sub = subset.Subsetter(subset_options())
        sub.populate(text=text)
        sub.subset(font)
        font.save(out)
        print(f"  {out.relative_to(ROOT)}: {src.stat().st_size / 1024:.0f} KB -> {out.stat().st_size / 1024:.1f} KB")

    write_template_fonts()
    return status


if __name__ == "__main__":
    sys.exit(main())
