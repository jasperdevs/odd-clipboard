"""Draws the logo and everything made from it. One shape in white on a tile in the color of the app, in the language of OddSnap's logo:
tapered rays with rounded ends around a hole.

    python assets/logo/make.py variants <folder>   the shapes that were compared, at 16, 32 and 256 pixels
    python assets/logo/make.py <odd-suite>         the files of the app and the website, with the tools in that repository

Needs shapely, Pillow, numpy, fonttools and uharfbuzz.
"""
import os
import re
import shutil
import subprocess
import sys
import tempfile
from PIL import Image, ImageDraw
from shapely.affinity import scale, translate
from shapely.geometry import MultiPolygon, Point, Polygon, box
from shapely.ops import unary_union

GREEN = (0x0A, 0x7D, 0x45)  # the color of OddClipboard in the family
HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))


def ray(ax, ay, aw, bx, by, bw):
    """From a (its middle and its half width) to b."""
    import math
    length = math.hypot(bx - ax, by - ay)
    nx, ny = -(by - ay) / length, (bx - ax) / length
    return Polygon([(ax + nx * aw, ay + ny * aw), (bx + nx * bw, by + ny * bw), (bx - nx * bw, by - ny * bw), (ax - nx * aw, ay - ny * aw)])


def mirrored(shape):
    return unary_union([shape, scale(shape, -1, 1, origin=(256, 256))])


def rounded(shape, outer, inner):
    """Rounds the corners that stick out, then those that go in."""
    shape = shape.buffer(-outer).buffer(outer, quad_segs=16)
    return shape.buffer(inner, quad_segs=16).buffer(-inner, quad_segs=16)


def soft_box(x0, y0, x1, y1, r):
    return box(x0 + r, y0 + r, x1 - r, y1 - r).buffer(r, quad_segs=16)


def body(x0, y0, x1, y1):
    return box(x0, y0, x1, y1)


def clip_burst():
    """The burst, with the clip of a clipboard for its top ray and a sheet of paper for its hole."""
    shape = unary_union([body(150, 142, 362, 400),
                         mirrored(ray(190, 190, 62, 62, 66, 17)), mirrored(ray(190, 350, 62, 62, 454, 17)),
                         mirrored(ray(170, 270, 52, 36, 270, 21)), ray(256, 380, 52, 256, 474, 21)])
    clip = Polygon([(176, 175), (208, 34), (304, 34), (336, 175)])
    shape = rounded(unary_union([shape, clip]), 11, 17)
    paper = rounded(box(196, 176, 316, 348).difference(box(224, 160, 288, 204)), 9, 5)
    return shape.difference(paper).difference(Point(256, 84).buffer(15, quad_segs=24))


def clip_burst_plain():
    """The same without the hole in the clip, and a wider one."""
    shape = unary_union([body(142, 138, 370, 402),
                         mirrored(ray(190, 190, 66, 56, 74, 18)), mirrored(ray(190, 350, 66, 56, 454, 18)),
                         mirrored(ray(170, 270, 54, 30, 270, 22)), ray(256, 380, 54, 256, 478, 22)])
    clip = Polygon([(170, 170), (196, 40), (316, 40), (342, 170)])
    shape = rounded(unary_union([shape, clip]), 12, 17)
    paper = rounded(box(190, 178, 322, 350).difference(box(222, 160, 290, 212)), 11, 5)
    return shape.difference(paper)


def board():
    """A clipboard first: a tall board with a clip, and rays only at its sides and corners below."""
    shape = unary_union([body(126, 106, 386, 420), mirrored(ray(170, 370, 60, 58, 470, 18)),
                         mirrored(ray(150, 190, 50, 34, 158, 20)), mirrored(ray(150, 290, 50, 28, 300, 20)), ray(256, 400, 52, 256, 484, 21)])
    clip = Polygon([(176, 130), (196, 28), (316, 28), (336, 130)])
    shape = rounded(unary_union([shape, clip]), 13, 17)
    paper = rounded(box(182, 160, 330, 364).difference(box(216, 140, 296, 200)), 11, 5)
    return shape.difference(paper)


def two_sheets():
    """Two copies, one behind the other, each with the rays the other leaves free."""
    back = unary_union([body(196, 104, 384, 330), ray(340, 150, 58, 458, 52, 17), ray(290, 130, 50, 280, 28, 20), ray(370, 220, 50, 482, 214, 20)])
    front = unary_union([body(124, 184, 316, 416), ray(170, 370, 58, 54, 462, 17), ray(222, 390, 50, 232, 484, 20), ray(142, 300, 50, 28, 304, 20)])
    corners = unary_union([ray(350, 290, 50, 452, 372, 17), ray(160, 220, 50, 62, 132, 17)])
    shape = rounded(unary_union([back, front, corners]), 11, 17)
    return shape.difference(soft_box(176, 236, 266, 364, 11)).difference(rounded(box(248, 156, 332, 278).difference(box(200, 196, 304, 420)), 8, 4))


def wide_paper():
    """The burst with a taller body, more paper and a clip that is clearly not a ray."""
    shape = unary_union([body(128, 118, 384, 416), mirrored(ray(170, 180, 66, 44, 72, 18)), mirrored(ray(170, 360, 66, 44, 464, 18)),
                         mirrored(ray(150, 268, 52, 20, 268, 22)), ray(256, 390, 52, 256, 486, 22)])
    clip = Polygon([(162, 150), (178, 26), (334, 26), (350, 150)])
    shape = rounded(unary_union([shape, clip]), 12, 17)
    paper = rounded(box(178, 150, 334, 366).difference(box(214, 130, 298, 196)), 11, 11)
    return shape.difference(paper)


def small_board():
    """The burst with a small clipboard for its hole."""
    shape = unary_union([body(130, 130, 382, 410), mirrored(ray(180, 190, 66, 48, 66, 18)), mirrored(ray(180, 350, 66, 48, 460, 18)),
                         mirrored(ray(160, 268, 54, 20, 268, 22)), ray(256, 390, 54, 256, 486, 22), ray(256, 150, 60, 256, 26, 24)])
    shape = rounded(shape, 12, 17)
    hole = rounded(unary_union([box(184, 186, 328, 364), box(220, 152, 292, 200)]), 11, 4)
    return shape.difference(hole)


def four_rays():
    """A clipboard with only the four long rays."""
    shape = unary_union([body(118, 104, 394, 440), mirrored(ray(170, 180, 74, 22, 76, 20)), mirrored(ray(170, 360, 74, 22, 474, 20))])
    clip = Polygon([(160, 130), (182, 24), (330, 24), (352, 130)])
    shape = rounded(unary_union([shape, clip]), 13, 18)
    paper = rounded(box(176, 150, 336, 380).difference(box(212, 130, 300, 196)), 12, 6)
    return shape.difference(paper)


def side_rays():
    """The clip on top, and rays all around the rest."""
    shape = unary_union([body(130, 122, 382, 408), mirrored(ray(170, 170, 60, 34, 108, 19)), mirrored(ray(150, 268, 50, 18, 276, 21)), mirrored(ray(180, 370, 60, 66, 470, 19)), ray(256, 390, 50, 256, 488, 22)])
    clip = Polygon([(168, 150), (186, 24), (326, 24), (344, 150)])
    shape = rounded(unary_union([shape, clip]), 12, 17)
    paper = rounded(box(180, 156, 332, 360).difference(box(214, 130, 298, 200)), 11, 6)
    return shape.difference(paper)


VARIANTS = [clip_burst_plain, wide_paper, small_board, four_rays, side_rays]


def polygons(shape):
    return list(shape.geoms) if isinstance(shape, MultiPolygon) else [shape]


def draw(shape, size, fill, background=None, tile=True, fit=None):
    big = size * 8 if size <= 256 else size * 2
    picture = Image.new("RGBA", (big, big), (*fill, 0))
    pen = ImageDraw.Draw(picture)
    if tile:
        pen.rounded_rectangle((0, 0, big - 1, big - 1), big * 0.227, fill=(*background, 255))
    mask = Image.new("L", (big, big), 0)
    cut = ImageDraw.Draw(mask)
    k = big / 512
    if fit:
        x0, y0, x1, y1 = shape.bounds
        grow = fit * 512 / max(x1 - x0, y1 - y0)
        shape = translate(scale(shape, grow, grow, origin=((x0 + x1) / 2, (y0 + y1) / 2)), 256 - (x0 + x1) / 2, 256 - (y0 + y1) / 2)
    for part in polygons(shape):
        cut.polygon([(x * k, y * k) for x, y in part.exterior.coords], fill=255)
        for hole in part.interiors:
            cut.polygon([(x * k, y * k) for x, y in hole.coords], fill=0)
    picture.paste(Image.new("RGBA", (big, big), (*fill, 255)), (0, 0), mask)
    return picture.resize((size, size), Image.LANCZOS)


def oddsnap():
    text = open(os.path.join(ROOT, "external/odd-snap/site/src/components/Logo.tsx"), encoding="utf-8").read()
    path = re.search(r'LOGO = "([^"]+)"', text).group(1)
    rings = [[tuple(map(float, p)) for p in re.findall(r"(-?[\d.]+) (-?[\d.]+)", part)] for part in path.split("Z") if part.strip()]
    return Polygon(rings[0], rings[1:])


def variants(folder):
    shapes = [(oddsnap(), GREEN)] + [(make(), GREEN) for make in VARIANTS]
    sheet = Image.new("RGB", (len(shapes) * 290 + 20, 420), (128, 128, 128))
    ImageDraw.Draw(sheet).rectangle((0, 0, sheet.width, 300), fill=(245, 245, 245))
    for i, (shape, color) in enumerate(shapes):
        x = 20 + i * 290
        for size, at in ((256, (x, 20)), (64, (x, 320)), (32, (x + 80, 320)), (16, (x + 130, 320)), (24, (x + 160, 320))):
            icon = draw(shape, size, (255, 255, 255), color, fit=0.8)
            sheet.paste(icon, at, icon)
    os.makedirs(folder, exist_ok=True)
    sheet.save(os.path.join(folder, "variants.png"))


LOGO = wide_paper


def centered(shape, size=0.8):
    x0, y0, x1, y1 = shape.bounds
    grow = size * 512 / max(x1 - x0, y1 - y0)
    return translate(scale(shape, grow, grow, origin=((x0 + x1) / 2, (y0 + y1) / 2)), 256 - (x0 + x1) / 2, 256 - (y0 + y1) / 2)


def path(shape):
    rings = [ring for part in polygons(shape.simplify(0.15)) for ring in (part.exterior, *part.interiors)]
    return "".join("M" + "L".join(f"{x:.1f} {y:.1f}" for x, y in list(ring.coords)[:-1]) + "Z" for ring in rings)


def icons(suite):
    """Every icon, and the name with the logo as its O, by the tools of the family."""
    logo = os.path.join(HERE, "logo.svg")
    with tempfile.TemporaryDirectory() as made:
        subprocess.run([sys.executable, os.path.join(suite, "design/logo/logo.py"), "build", logo, made, "--name", "OddClipboard"], check=True)
        subprocess.run([sys.executable, os.path.join(suite, "font/wordmark.py"), "OddClipboard", logo, os.path.join(HERE, "wordmark.svg")], check=True)
        app = "src/OddClipboard/Assets"
        for source, target in {
            "app/oddclipboard.ico": f"{app}/oddclipboard.ico", "app/oddclipboard_on_dark.png": f"{app}/oddclipboard_on_dark.png", "app/oddclipboard_on_light.png": f"{app}/oddclipboard_on_light.png",
            "app/linux/512x512/oddclipboard.png": f"{app}/menu-icon.png", "app/oddclipboard.icns": "src/OddClipboard.Desktop/Assets/oddclipboard.icns", "oddclipboard-square.png": "assets/oddclipboard-square.png",
            **{f"site/{name}": f"site/public/assets/site/{name}" for name in ("favicon.ico", "favicon.svg", "apple-touch-icon.png", "icon-192.png", "icon-512.png", "icon-maskable-512.png")},
        }.items():
            shutil.copyfile(os.path.join(made, source), os.path.join(ROOT, target))


def files():
    shape = centered(LOGO())
    # Alone in one color, to be drawn in the color of the taskbar.
    draw(shape, 128, (0, 0, 0), tile=False, fit=0.94).save(os.path.join(ROOT, "src/OddClipboard/Assets/oddclipboard_square.png"), optimize=True)
    data = path(shape)
    with open(os.path.join(HERE, "logo.svg"), "w", newline="\n") as file:
        file.write(f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512"><rect width="512" height="512" rx="116" fill="#{GREEN[0]:02x}{GREEN[1]:02x}{GREEN[2]:02x}"/><path fill="#fff" fill-rule="evenodd" d="{data}"/></svg>\n')
    with open(os.path.join(HERE, "logo.path"), "w", newline="\n") as file:
        file.write(data + "\n")


if __name__ == "__main__":
    if sys.argv[1:2] == ["variants"]:
        variants(sys.argv[2])
    else:
        files()
        icons(sys.argv[1])
