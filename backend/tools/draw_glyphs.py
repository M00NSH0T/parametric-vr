"""Draw the white line-art tool glyphs used by the palette, quick wheel and tool buttons into
unity-app/Assets/Resources/Icons/<name>.png (owner request: graphical menus, few words).
Unity tints them by role. Re-run after adding a glyph:

    cd backend; .venv\\Scripts\\python.exe tools\\draw_glyphs.py
"""
from math import cos, pi, radians, sin
from pathlib import Path

from PIL import Image, ImageDraw

OUT = Path(__file__).resolve().parents[2] / "unity-app" / "Assets" / "Resources" / "Icons"
S = 512          # drawing canvas, downsampled to SIZE
SIZE = 128
W = 30           # stroke width on the canvas
WHITE = (255, 255, 255, 255)
GLYPHS = {}


def glyph(fn):
    GLYPHS[fn.__name__.rstrip("_")] = fn
    return fn


def line(d, *pts, w=W):
    d.line([p for p in pts], fill=WHITE, width=w, joint="curve")
    for x, y in (pts[0], pts[-1]):
        d.ellipse((x - w / 2, y - w / 2, x + w / 2, y + w / 2), fill=WHITE)


def box(d, x0, y0, x1, y1, w=W, r=24):
    d.rounded_rectangle((x0, y0, x1, y1), radius=r, outline=WHITE, width=w)


def fbox(d, x0, y0, x1, y1, r=18):
    d.rounded_rectangle((x0, y0, x1, y1), radius=r, fill=WHITE)


def ring(d, cx, cy, r, w=W):
    d.ellipse((cx - r, cy - r, cx + r, cy + r), outline=WHITE, width=w)


def dot(d, cx, cy, r):
    d.ellipse((cx - r, cy - r, cx + r, cy + r), fill=WHITE)


def arrow(d, x0, y0, x1, y1, head=70, w=W):
    line(d, (x0, y0), (x1, y1), w=w)
    a = __import__("math").atan2(y1 - y0, x1 - x0)
    for s in (-1, 1):
        line(d, (x1, y1), (x1 - head * cos(a + s * .5), y1 - head * sin(a + s * .5)), w=w)


def poly(d, pts, fill=False, w=W):
    if fill:
        d.polygon(pts, fill=WHITE)
    else:
        d.line(pts + [pts[0]], fill=WHITE, width=w, joint="curve")


def cube(d, cx, cy, s, w=W):
    """Isometric wire cube centred at (cx, cy) with edge s."""
    h = s * .5
    top = [(cx, cy - s), (cx + s * .87, cy - h), (cx, cy), (cx - s * .87, cy - h)]
    poly(d, top, w=w)
    line(d, (cx - s * .87, cy - h), (cx - s * .87, cy + h), (cx, cy + s), (cx + s * .87, cy + h), (cx + s * .87, cy - h), w=w)
    line(d, (cx, cy), (cx, cy + s), w=w)


def gear_shape(d, cx, cy, r, teeth=8, fill=True, hole=.32):
    pts = []
    for i in range(teeth * 4):
        a = 2 * pi * i / (teeth * 4)
        rr = r if i % 4 in (1, 2) else r * .78
        pts.append((cx + rr * cos(a), cy + rr * sin(a)))
    d.polygon(pts, fill=WHITE)
    d.ellipse((cx - r * hole, cy - r * hole, cx + r * hole, cy + r * hole), fill=(0, 0, 0, 0))


@glyph
def select(d):
    poly(d, [(150, 90), (150, 400), (230, 320), (290, 440), (340, 418), (282, 300), (390, 300)], fill=True)


@glyph
def pushpull(d):
    box(d, 100, 270, 412, 440)
    arrow(d, 256, 330, 256, 70)


@glyph
def sketch(d):
    poly(d, [(70, 360), (300, 300), (450, 400), (220, 460)])
    poly(d, [(250, 330), (390, 90), (440, 120), (300, 360), (240, 380)], fill=True)


@glyph
def sweep(d):
    d.arc((80, 120, 460, 520), 190, 330, fill=WHITE, width=W)
    ring(d, 110, 330, 60)


@glyph
def fasten(d):
    fbox(d, 150, 60, 362, 150, r=20)
    for i in range(6):
        y = 190 + i * 48
        line(d, (200, y), (312, y + 26))
    line(d, (206, 170), (206, 440), (256, 470), (306, 440), (306, 170))


@glyph
def mate(d):
    box(d, 60, 170, 290, 342, r=86)
    box(d, 222, 170, 452, 342, r=86)


@glyph
def library(d):
    gear_shape(d, 175, 175, 115, teeth=8)
    fbox(d, 300, 80, 440, 220)
    dot(d, 175, 375, 78)
    poly(d, [(370, 300), (450, 440), (290, 440)], fill=True)


@glyph
def measure(d):
    poly(d, [(60, 300), (452, 140), (452, 230), (60, 390)])
    for i in range(1, 6):
        x = 60 + i * 65
        y = 300 - i * 26.5
        line(d, (x, y), (x, y + (45 if i % 2 else 70)), w=20)


@glyph
def analyze(d):
    box(d, 70, 200, 442, 312, r=10)
    for x in (150, 256, 362):
        arrow(d, x, 60, x, 180, head=50, w=22)
    poly(d, [(70, 312), (40, 420), (120, 420)], fill=True)


@glyph
def camera(d):
    box(d, 60, 150, 452, 420)
    fbox(d, 170, 100, 300, 160, r=10)
    ring(d, 256, 285, 85)


@glyph
def robot(d):
    fbox(d, 70, 400, 250, 450, r=10)
    line(d, (160, 400), (160, 270), (330, 150))
    dot(d, 160, 270, 34)
    dot(d, 330, 150, 34)
    line(d, (330, 150), (430, 210))
    line(d, (430, 210), (400, 270))


@glyph
def create(d):
    cube(d, 230, 270, 160)
    line(d, (410, 60), (410, 200))
    line(d, (340, 130), (480, 130))


@glyph
def gear(d):
    gear_shape(d, 256, 256, 210, teeth=10)


@glyph
def ratio(d):
    gear_shape(d, 175, 300, 140, teeth=9)
    gear_shape(d, 380, 150, 95, teeth=7)


@glyph
def undo(d):
    d.arc((120, 140, 440, 440), 200, 90, fill=WHITE, width=W)
    poly(d, [(60, 250), (200, 170), (190, 320)], fill=True)


@glyph
def redo(d):
    d.arc((72, 140, 392, 440), 90, 340, fill=WHITE, width=W)
    poly(d, [(452, 250), (312, 170), (322, 320)], fill=True)


@glyph
def save(d):
    arrow(d, 256, 60, 256, 330)
    line(d, (80, 300), (80, 440), (432, 440), (432, 300))


@glyph
def load(d):
    poly(d, [(60, 130), (200, 130), (240, 180), (452, 180), (452, 420), (60, 420)])


@glyph
def export(d):
    box(d, 70, 200, 380, 440)
    arrow(d, 230, 320, 450, 80)


@glyph
def import_(d):
    box(d, 130, 200, 440, 440)
    arrow(d, 60, 70, 280, 320)


@glyph
def exit(d):
    d.arc((90, 110, 422, 442), 300, 240, fill=WHITE, width=W)
    line(d, (256, 60), (256, 260))


@glyph
def units(d):
    box(d, 50, 190, 462, 322, r=12)
    for i in range(1, 8):
        x = 50 + i * 51.5
        line(d, (x, 190), (x, 230 if i % 2 else 260), w=18)


@glyph
def duplicate(d):
    box(d, 70, 170, 330, 430)
    box(d, 180, 80, 440, 340)


@glyph
def delete(d):
    line(d, (90, 130), (422, 130))
    fbox(d, 200, 70, 312, 110, r=8)
    poly(d, [(130, 170), (382, 170), (350, 450), (162, 450)])


@glyph
def group(d):
    for i in range(9):
        x0 = 60 + i * 44
        line(d, (x0, 70), (x0 + 22, 70), w=16)
        line(d, (x0, 442), (x0 + 22, 442), w=16)
        line(d, (60, x0), (60, x0 + 22), w=16)
        line(d, (452, x0), (452, x0 + 22), w=16)
    fbox(d, 120, 140, 260, 280)
    dot(d, 340, 340, 75)


@glyph
def run(d):
    poly(d, [(150, 80), (430, 256), (150, 432)], fill=True)


@glyph
def drive(d):
    ring(d, 256, 256, 180)
    dot(d, 256, 256, 45)
    line(d, (90, 256), (420, 256))
    line(d, (256, 256), (256, 430))


@glyph
def anchor(d):
    ring(d, 256, 110, 45)
    line(d, (256, 155), (256, 440))
    line(d, (170, 230), (342, 230))
    d.arc((90, 230, 422, 460), 20, 160, fill=WHITE, width=W)


@glyph
def explode(d):
    fbox(d, 90, 90, 220, 220)
    fbox(d, 292, 90, 422, 220)
    fbox(d, 90, 292, 220, 422)
    fbox(d, 292, 292, 422, 422)


@glyph
def bom(d):
    for i, y in enumerate((120, 256, 392)):
        dot(d, 110, y, 30)
        line(d, (180, y), (440, y))


@glyph
def section(d):
    cube(d, 256, 250, 170)
    poly(d, [(40, 330), (300, 170), (472, 230), (212, 390)], w=18)


@glyph
def circle(d):
    ring(d, 256, 256, 180)
    dot(d, 256, 256, 20)


@glyph
def rectangle(d):
    box(d, 70, 130, 442, 382, r=10)


@glyph
def polygon(d):
    poly(d, [(256 + 190 * cos(radians(90 + 60 * i)), 256 + 190 * sin(radians(90 + 60 * i))) for i in range(6)])


@glyph
def freehand(d):
    pts = [(70, 330), (120, 200), (190, 160), (240, 260), (300, 350), (370, 330), (420, 200), (450, 150)]
    d.line(pts, fill=WHITE, width=W, joint="curve")


@glyph
def check(d):
    line(d, (80, 270), (200, 390), (440, 120))


@glyph
def cancel(d):
    line(d, (110, 110), (402, 402))
    line(d, (402, 110), (110, 402))


@glyph
def back(d):
    line(d, (320, 90), (150, 256), (320, 422))


@glyph
def next_(d):
    line(d, (190, 90), (360, 256), (190, 422))


@glyph
def parameters(d):
    for y, x in ((130, 330), (256, 180), (382, 290)):
        line(d, (70, y), (442, y), w=20)
        dot(d, x, y, 46)


@glyph
def hole(d):
    ring(d, 256, 256, 160)
    line(d, (256, 50), (256, 160), w=20)
    line(d, (256, 352), (256, 462), w=20)
    line(d, (50, 256), (160, 256), w=20)
    line(d, (352, 256), (462, 256), w=20)


@glyph
def fillet(d):
    d.line([(80, 440), (80, 250)], fill=WHITE, width=W)
    d.arc((80, 80, 440, 440), 180, 270, fill=WHITE, width=W)
    d.line([(260, 80), (440, 80)], fill=WHITE, width=W)


@glyph
def chamfer(d):
    line(d, (80, 440), (80, 230), (230, 80), (440, 80))


@glyph
def mirror(d):
    poly(d, [(220, 100), (220, 420), (60, 420)], fill=True)
    poly(d, [(292, 100), (292, 420), (452, 420)])
    for y in range(60, 470, 70):
        line(d, (256, y), (256, y + 30), w=14)


@glyph
def thread(d):
    for i in range(5):
        y = 100 + i * 70
        line(d, (130, y), (382, y + 40))
    line(d, (130, 80), (130, 430))
    line(d, (382, 80), (382, 430))


@glyph
def shell(d):
    box(d, 70, 120, 442, 430, w=W)
    box(d, 130, 180, 382, 370, w=18, r=12)


@glyph
def array(d):
    for x in (60, 200, 340):
        fbox(d, x, 190, x + 112, 302)


@glyph
def revolve(d):
    for y in range(50, 470, 70):
        line(d, (110, y), (110, y + 30), w=14)
    poly(d, [(170, 120), (300, 120), (300, 200), (380, 260), (380, 400), (170, 400)])
    d.arc((40, 380, 460, 480), 0, 180, fill=WHITE, width=18)


@glyph
def loft(d):
    ring(d, 256, 400, 150, w=22)
    poly(d, [(176, 80), (336, 80), (336, 160), (176, 160)], w=22)
    line(d, (110, 400), (176, 160), w=18)
    line(d, (402, 400), (336, 160), w=18)


@glyph
def printer(d):
    box(d, 60, 70, 452, 450)
    line(d, (60, 160), (452, 160), w=22)
    fbox(d, 220, 160, 290, 230, r=6)
    fbox(d, 170, 330, 340, 380, r=6)


@glyph
def recenter(d):
    ring(d, 256, 256, 150)
    for a, b in (((256, 50), (256, 150)), ((256, 362), (256, 462)), ((50, 256), (150, 256)), ((362, 256), (462, 256))):
        line(d, a, b, w=22)
    dot(d, 256, 256, 30)


@glyph
def pin(d):
    poly(d, [(200, 70), (312, 70), (292, 230), (360, 300), (152, 300), (220, 230)], fill=True)
    line(d, (256, 300), (256, 450))


@glyph
def backend(d):
    box(d, 90, 70, 422, 210)
    box(d, 90, 300, 422, 440)
    dot(d, 160, 140, 24)
    dot(d, 160, 370, 24)
    line(d, (256, 210), (256, 300), w=22)


@glyph
def help(d):
    d.arc((140, 60, 372, 290), 180, 60, fill=WHITE, width=W)
    line(d, (314, 250), (256, 300), (256, 350))
    dot(d, 256, 430, 30)


@glyph
def physics(d):
    line(d, (50, 450), (462, 260))
    dot(d, 220, 260, 90)


@glyph
def joints(d):
    fbox(d, 60, 200, 230, 312, r=20)
    fbox(d, 282, 200, 452, 312, r=20)
    ring(d, 256, 256, 70)


@glyph
def chip(d):
    box(d, 130, 130, 382, 382, r=16)
    for i in range(4):
        v = 165 + i * 60
        line(d, (v, 60), (v, 130), w=18)
        line(d, (v, 382), (v, 452), w=18)
        line(d, (60, v), (130, v), w=18)
        line(d, (382, v), (452, v), w=18)


@glyph
def interference(d):
    box(d, 60, 110, 320, 370)
    box(d, 192, 142, 452, 402)
    fbox(d, 192, 142, 320, 370, r=0)


@glyph
def search(d):
    ring(d, 210, 210, 130)
    line(d, (305, 305), (440, 440))


@glyph
def view(d):
    d.arc((40, 140, 472, 470), 200, 340, fill=WHITE, width=W)
    d.arc((40, 40, 472, 370), 20, 160, fill=WHITE, width=W)
    dot(d, 256, 256, 70)


@glyph
def spring(d):
    pts = []
    for i in range(7):
        pts += [(130, 80 + i * 55), (382, 107 + i * 55)]
    d.line(pts[:-1], fill=WHITE, width=24, joint="curve")


@glyph
def history(d):
    # a feature timeline: three steps on a line, the last one hollow (suppressed)
    line(d, (70, 256), (442, 256))
    for x in (120, 256):
        dot(d, x, 256, 46)
    ring(d, 392, 256, 46)
    line(d, (120, 150), (120, 205), w=24)
    line(d, (256, 150), (256, 205), w=24)
    line(d, (392, 150), (392, 205), w=24)


@glyph
def paint(d):
    # a brush: handle, ferrule and a loaded tip
    line(d, (390, 90), (250, 260), w=40)
    poly(d, [(225, 245), (285, 300), (250, 340), (190, 290)], fill=True)
    d.ellipse((90, 300, 250, 450), fill=WHITE)


@glyph
def union(d):
    # two overlapping discs, both solid: joined
    d.ellipse((60, 130, 310, 380), fill=WHITE)
    d.ellipse((200, 130, 450, 380), fill=WHITE)


@glyph
def subtract(d):
    # a solid disc with a bite taken by a second, outlined one
    d.ellipse((60, 130, 310, 380), fill=WHITE)
    d.ellipse((200, 130, 450, 380), fill=(0, 0, 0, 0))
    ring(d, 325, 255, 125, w=18)


@glyph
def intersect(d):
    # two outlined discs, only the lens they share is solid
    ring(d, 185, 255, 125, w=18)
    ring(d, 325, 255, 125, w=18)
    lens = Image.new("L", (S, S), 0)
    a, b = ImageDraw.Draw(lens), Image.new("L", (S, S), 0)
    a.ellipse((60, 130, 310, 380), fill=255)
    ImageDraw.Draw(b).ellipse((200, 130, 450, 380), fill=255)
    from PIL import ImageChops
    d.bitmap((0, 0), ImageChops.multiply(lens, b), fill=WHITE)


@glyph
def drawing(d):
    # a drawing sheet: border, three aligned views and a title block
    box(d, 60, 90, 452, 422, w=24, r=12)
    box(d, 110, 140, 230, 230, w=20, r=4)      # top view
    box(d, 110, 260, 230, 360, w=20, r=4)      # front view
    box(d, 260, 260, 330, 360, w=20, r=4)      # side view
    line(d, (300, 380), (440, 380), w=16)       # title block
    line(d, (360, 330), (440, 330), w=16)


@glyph
def snap(d):
    # a horseshoe magnet with two pull lines
    d.arc((120, 120, 392, 392), 180, 360, fill=WHITE, width=70)
    fbox(d, 120, 250, 190, 380, r=8)
    fbox(d, 322, 250, 392, 380, r=8)
    line(d, (155, 420), (155, 470), w=20)
    line(d, (357, 420), (357, 470), w=20)


@glyph
def variable(d):
    # "x =" : a named value
    line(d, (80, 170), (230, 340), w=34)
    line(d, (230, 170), (80, 340), w=34)
    line(d, (290, 220), (430, 220), w=34)
    line(d, (290, 300), (430, 300), w=34)


@glyph
def plus(d):
    line(d, (256, 110), (256, 402), w=56)
    line(d, (110, 256), (402, 256), w=56)


@glyph
def minus(d):
    line(d, (110, 256), (402, 256), w=56)


# ---- clay sculpting (owner request 2026-12-06: a Shapelab-style sculpt mode) ----
def blob(cx, cy, r, lumps=.12, start=0.0, end=2 * pi, n=72):
    pts = []
    for k in range(n + 1):
        a = start + (end - start) * k / n
        rr = r * (1 + lumps * sin(3 * a + .4) + lumps * .5 * cos(5 * a))
        pts.append((cx + rr * cos(a), cy + rr * sin(a)))
    return pts


@glyph
def sculpt(d):
    d.line(blob(230, 290, 150), fill=WHITE, width=W, joint="curve")
    line(d, (330, 190), (440, 80), w=36)
    ring(d, 305, 215, 34, w=22)


@glyph
def clay(d):
    d.polygon(blob(256, 290, 150), fill=WHITE)
    line(d, (256, 40), (256, 150), w=34)
    line(d, (201, 95), (311, 95), w=34)


@glyph
def carve(d):
    d.line(blob(256, 300, 160), fill=WHITE, width=W, joint="curve")
    d.chord((176, 170, 336, 330), 200, 340, fill=WHITE)
    line(d, (190, 70), (322, 70), w=34)


@glyph
def smooth(d):
    pts = [(70 + 12 * k, 200 + 55 * sin(k * .9) * (1 - k / 32)) for k in range(31)]
    d.line(pts, fill=WHITE, width=W, joint="curve")
    line(d, (70, 360), (442, 360))


@glyph
def drag(d):
    d.line(blob(200, 300, 120), fill=WHITE, width=W, joint="curve")
    arrow(d, 250, 250, 430, 90, head=80)


@glyph
def flatten(d):
    pts = blob(256, 300, 160)
    d.line([(x, max(y, 200)) for x, y in pts], fill=WHITE, width=W, joint="curve")
    line(d, (80, 120), (432, 120), w=40)
    arrow(d, 256, 60, 256, 170, head=50, w=24)


@glyph
def inflate(d):
    ring(d, 256, 256, 95)
    for a in range(0, 360, 60):
        x, y = cos(radians(a)), sin(radians(a))
        arrow(d, 256 + 135 * x, 256 + 135 * y, 256 + 225 * x, 256 + 225 * y, head=45, w=24)


@glyph
def symmetric(d):
    d.line(blob(256, 270, 150, lumps=0, start=-pi / 2, end=pi / 2, n=36), fill=WHITE, width=W, joint="curve")
    d.line([(512 - x, y) for x, y in blob(256, 270, 150, lumps=0, start=-pi / 2, end=pi / 2, n=36)], fill=WHITE, width=W, joint="curve")
    for y in range(60, 460, 70):
        line(d, (256, y), (256, y + 35), w=20)


@glyph
def print_(d):
    # a 3D printer: frame, gantry with nozzle, layered part on the bed
    box(d, 70, 60, 442, 452, r=20)
    line(d, (70, 150), (442, 150))
    fbox(d, 220, 150, 292, 205, r=8)
    poly(d, [(236, 205), (276, 205), (256, 240)], fill=True)
    line(d, (110, 400), (402, 400))
    for i, y in enumerate((370, 340, 310)):
        fbox(d, 190 + i * 12, y - 20, 322 - i * 12, y, r=6)


@glyph
def store(d):
    # a shopping bag with handles
    poly(d, [(110, 180), (402, 180), (430, 450), (82, 450)], fill=False)
    d.arc([180, 70, 332, 260], 180, 360, fill=WHITE, width=W)
    dot(d, 190, 230, 18)
    dot(d, 322, 230, 18)


@glyph
def price(d):
    # a price tag with a hole and a dollar sign
    poly(d, [(90, 90), (270, 90), (440, 260), (260, 440), (90, 270)], fill=False)
    ring(d, 170, 170, 30, w=22)
    line(d, (318, 230), (278, 205), (240, 230), (250, 262), (300, 282), (308, 318), (268, 342), (226, 318), w=22)
    line(d, (272, 180), (272, 365), w=18)


@glyph
def mic(d):
    # a microphone capsule on a cradle and stand
    fbox(d, 186, 60, 326, 300, r=70)
    d.arc([126, 150, 386, 380], 0, 180, fill=WHITE, width=W)
    line(d, (256, 380), (256, 450))
    line(d, (170, 452), (342, 452))


@glyph
def assistant(d):
    # a speech bubble holding a four-point spark: ask the AI anything
    box(d, 60, 80, 452, 362, r=60)
    poly(d, [(150, 356), (130, 450), (240, 360)], fill=True)
    poly(d, [(256, 130), (282, 196), (348, 222), (282, 248), (256, 314), (230, 248), (164, 222), (230, 196)], fill=True)



# HSET-37: starting shapes.
@glyph
def sphere(d):
    ring(d, 256, 256, 190)
    d.arc([66, 196, 446, 316], 0, 180, fill=WHITE, width=18)


@glyph
def cone(d):
    poly(d, [(256, 60), (440, 400), (72, 400)])
    d.arc([72, 350, 440, 450], 0, 180, fill=WHITE, width=W)


@glyph
def pyramid(d):
    poly(d, [(256, 60), (450, 380), (300, 450), (62, 380)])
    line(d, (256, 60), (300, 450))


@glyph
def wedge(d):
    poly(d, [(80, 420), (432, 420), (432, 110)])
    poly(d, [(432, 110), (470, 80), (470, 390), (432, 420)])


@glyph
def torus(d):
    d.ellipse([50, 140, 462, 400], outline=WHITE, width=W)
    d.ellipse([180, 230, 332, 300], outline=WHITE, width=W)


@glyph
def hexagon(d):
    poly(d, [(256 + 190 * cos(radians(a)), 256 + 190 * sin(radians(a))) for a in range(30, 390, 60)])


@glyph
def shapes(d):
    cube(d, 160, 330, 130)
    ring(d, 360, 330, 80)
    poly(d, [(256, 50), (340, 200), (172, 200)])


@glyph
def scale(d):
    # a small square growing into a big one along its diagonal: scale in proportion
    box(d, 60, 260, 250, 452, r=14)
    box(d, 60, 60, 452, 452, w=18, r=24)
    arrow(d, 200, 312, 400, 112, head=80)


@glyph
def shrinkme(d):
    # a tiny person standing beside a big part: you get smaller, the part keeps its size
    cube(d, 310, 250, 175)
    ring(d, 82, 322, 32, w=24)
    line(d, (82, 356), (82, 420), w=26)
    line(d, (52, 380), (112, 380), w=26)
    line(d, (82, 420), (60, 466), w=26)
    line(d, (82, 420), (104, 466), w=26)


@glyph
def hand(d):
    # an open hand holding a small cube: scan a part held in the hand
    box(d, 120, 250, 330, 460, r=60)
    for x, top in ((140, 110), (195, 70), (250, 80), (305, 120)):
        line(d, (x, 260), (x, top), w=34)
    line(d, (330, 360), (420, 270), w=34)
    fbox(d, 360, 70, 470, 180, r=12)


@glyph
def regrip(d):
    # a hand with a turning arrow: hold the part a new way
    box(d, 150, 230, 362, 450, r=60)
    for x, top in ((170, 120), (225, 90), (280, 100), (335, 140)):
        line(d, (x, 240), (x, top), w=30)
    d.arc([40, 40, 472, 472], 200, 330, fill=WHITE, width=W)
    arrow(d, 400, 110, 440, 140, head=60, w=24)

@glyph
def focus(d):
    # a translucent orb marking an area for the AI: sphere outline, equator, highlight and a speech tail
    ring(d, 236, 236, 170)
    d.arc([66, 186, 406, 286], 0, 180, fill=WHITE, width=18)
    d.arc([126, 116, 236, 226], 190, 260, fill=WHITE, width=22)
    dot(d, 236, 236, 26)
    poly(d, [(360, 360), (470, 470), (330, 420)], fill=True)


@glyph
def fits(d):
    # a gear on a shaft with a tick: parts that fit what is already there
    line(d, (40, 300), (330, 300), w=40)
    gear_shape(d, 190, 300, 150, teeth=9)
    line(d, (330, 140), (390, 200), (480, 70), w=36)


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    for name, fn in GLYPHS.items():
        image = Image.new("RGBA", (S, S), (0, 0, 0, 0))
        fn(ImageDraw.Draw(image))
        alpha = image.resize((SIZE, SIZE), Image.LANCZOS).getchannel("A")
        # White everywhere, shape in alpha only: filtered edges never pick up a dark fringe.
        out = Image.new("RGBA", (SIZE, SIZE), (255, 255, 255, 0))
        out.putalpha(alpha)
        out.save(OUT / f"{name}.png", optimize=True)
    print(f"wrote {len(GLYPHS)} glyphs to {OUT}")


if __name__ == "__main__":
    main()
