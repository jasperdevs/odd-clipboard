"""Draws the name: the logo as its O, and the other letters from Oddface, the family's font, which is made from the
letters of OddSnap's name. They stand where OddSnap's stand, at the same size.

    python assets/logo/wordmark.py <Oddface-Regular.otf>

Writes wordmark.svg, and wordmark.path with only the letters, for NAME in site/src/components/Logo.tsx. Needs fonttools.
"""
import os
import sys
from fontTools.pens.boundsPen import BoundsPen
from fontTools.pens.svgPathPen import SVGPathPen
from fontTools.pens.transformPen import TransformPen
from fontTools.ttLib import TTFont

HERE = os.path.dirname(os.path.abspath(__file__))
SCALE = 232 / 514  # from the font's units to those of OddSnap's name
START = 271        # close to the logo, like the first d there
GAPS = {("C", "l"): -4, ("r", "d"): -6}  # by eye, in the units of the name


def main(font_file):
    font = TTFont(font_file)
    glyphs, names = font.getGlyphSet(), font.getBestCmap()
    pen = SVGPathPen(glyphs, ntos=lambda value: f"{value:.1f}".rstrip("0").rstrip("."))
    x, end, text = START, 0, "ddClipboard"
    for i, letter in enumerate(text):
        glyph = glyphs[names[ord(letter)]]
        glyph.draw(TransformPen(pen, (SCALE, 0, 0, -SCALE, x, 0)))
        bounds = BoundsPen(glyphs)
        glyph.draw(bounds)
        end = x + bounds.bounds[2] * SCALE
        x += glyph.width * SCALE + GAPS.get((letter, text[i + 1 : i + 2]), 0)
    letters = pen.getCommands()
    with open(os.path.join(HERE, "logo.path")) as file:
        logo = file.read().strip()
    with open(os.path.join(HERE, "wordmark.path"), "w", newline="\n") as file:
        file.write(letters + "\n")
    # The logo is about as large as OddSnap's in its name, and stands on the same middle.
    k = 372 / 399.2
    right = 262
    mark = f'<g transform="translate({right - 460.8 * k:.1f} {-151.5 - 256 * k:.1f}) scale({k:.3f})"><path fill-rule="evenodd" d="{logo}"/></g>'
    left = right - 409.6 * k
    box = f"{left - 4:.0f} -338 {end - left + 8:.0f} 436"
    with open(os.path.join(HERE, "wordmark.svg"), "w", newline="\n") as file:
        file.write(f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="{box}" fill="#0b2fb8">{mark}<path d="{letters}"/></svg>\n')
    print("viewBox", box, "| logo", mark.split('"')[1])


if __name__ == "__main__":
    main(sys.argv[1])
