#!/usr/bin/env python3
"""Draws the AZR menu icons (32x32 PNG, transparent) into branding/icons. Original artwork, AZR palette only.

Run:  python3 branding/make-menu-icons.py        (needs Pillow; the PNGs are committed, so this is only for changing an icon)
Each icon is drawn at 8x and scaled down so the edges are smooth. The file name is the icon id used in src/Actions.psd1.
"""
from pathlib import Path
from PIL import Image, ImageDraw

S = 256          # drawing size, scaled to 32 at the end
INDIGO = (67, 56, 202, 255)
VIOLET = (124, 58, 237, 255)
AMBER = (251, 191, 36, 255)
DARK = (30, 27, 75, 255)
WHITE = (255, 255, 255, 255)
OUT = Path(__file__).with_name("icons")


def canvas():
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    return img, ImageDraw.Draw(img)


def gradient_tile(radius=56):
    """Indigo to violet rounded tile, as in the AZR logo."""
    grad = Image.new("RGBA", (S, S))
    px = grad.load()
    for y in range(S):
        for x in range(S):
            t = (x + y) / (2 * S - 2)
            px[x, y] = tuple(int(INDIGO[i] + (VIOLET[i] - INDIGO[i]) * t) for i in range(3)) + (255,)
    mask = Image.new("L", (S, S), 0)
    ImageDraw.Draw(mask).rounded_rectangle((8, 8, S - 8, S - 8), radius, fill=255)
    out = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    out.paste(grad, (0, 0), mask)
    return out


def azr():
    img = gradient_tile()
    d = ImageDraw.Draw(img)
    # a context menu: three rows, the middle one amber, with a cursor on it
    d.rounded_rectangle((52, 52, 170, 188), 14, fill=WHITE)
    d.rounded_rectangle((62, 78, 160, 104), 8, fill=AMBER)
    d.rounded_rectangle((62, 66, 124, 72), 3, fill=(180, 175, 230, 255))
    d.rounded_rectangle((62, 124, 140, 130), 3, fill=(180, 175, 230, 255))
    d.rounded_rectangle((62, 148, 150, 154), 3, fill=(180, 175, 230, 255))
    d.polygon([(142, 92), (142, 176), (162, 158), (176, 190), (192, 183), (178, 152), (204, 150)], fill=DARK, outline=WHITE)
    return img


def client_actions():  # lightning bolt
    img, d = canvas()
    d.polygon([(150, 18), (58, 140), (116, 140), (96, 238), (198, 108), (136, 108)], fill=VIOLET)
    d.polygon([(150, 18), (58, 140), (116, 140), (96, 238), (198, 108), (136, 108)], outline=INDIGO, width=10)
    return img


def client_tools():  # wrench
    img, d = canvas()
    d.line([(78, 190), (170, 98)], fill=INDIGO, width=34)
    d.ellipse((140, 24, 228, 112), fill=VIOLET)
    d.ellipse((168, 52, 200, 84), fill=(0, 0, 0, 0))
    d.polygon([(182, 22), (228, 22), (228, 66), (196, 56)], fill=(0, 0, 0, 0))
    d.ellipse((44, 172, 96, 224), fill=INDIGO)
    d.ellipse((60, 188, 80, 208), fill=AMBER)
    return img


def console_tools():  # terminal window
    img, d = canvas()
    d.rounded_rectangle((20, 40, 236, 216), 26, fill=DARK)
    d.rounded_rectangle((20, 40, 236, 84), 26, fill=INDIGO)
    d.rectangle((20, 66, 236, 84), fill=INDIGO)
    d.line([(64, 114), (104, 146), (64, 178)], fill=AMBER, width=20, joint="curve")
    d.rounded_rectangle((120, 168, 190, 184), 7, fill=WHITE)
    return img


def dashboards():  # bar chart
    img, d = canvas()
    d.rounded_rectangle((22, 22, 234, 234), 28, fill=(238, 236, 253, 255), outline=INDIGO, width=10)
    for i, (x, h, c) in enumerate([(56, 70, INDIGO), (104, 120, VIOLET), (152, 90, INDIGO), (200 - 28, 150, AMBER)]):
        d.rounded_rectangle((x, 208 - h, x + 30, 208), 6, fill=c)
    return img


def security_tools():  # shield with a check mark
    img, d = canvas()
    shield = [(128, 18), (216, 52), (216, 126), (128, 238), (40, 126), (40, 52)]
    d.polygon(shield, fill=INDIGO)
    inner = [(128, 48), (190, 72), (190, 124), (128, 202), (66, 124), (66, 72)]
    d.polygon(inner, fill=VIOLET)
    d.line([(92, 124), (120, 152), (170, 92)], fill=AMBER, width=22, joint="curve")
    return img


def remote_tools():  # monitor with a signal arrow
    img, d = canvas()
    d.rounded_rectangle((18, 34, 238, 178), 20, fill=INDIGO)
    d.rounded_rectangle((36, 52, 220, 160), 8, fill=(238, 236, 253, 255))
    d.rectangle((108, 178, 148, 208), fill=INDIGO)
    d.rounded_rectangle((74, 204, 182, 226), 9, fill=INDIGO)
    d.line([(70, 138), (112, 96), (136, 120), (186, 68)], fill=VIOLET, width=14, joint="curve")
    d.polygon([(168, 62), (196, 58), (190, 88)], fill=AMBER)
    return img


def user_tools():  # person
    img, d = canvas()
    d.ellipse((82, 22, 174, 114), fill=VIOLET)
    d.pieslice((36, 124, 220, 308), 180, 360, fill=INDIGO)
    d.ellipse((184, 150, 232, 198), fill=AMBER)
    return img


def application_tools():  # application window with a grid of tiles
    img, d = canvas()
    d.rounded_rectangle((20, 30, 236, 226), 24, fill=(238, 236, 253, 255), outline=INDIGO, width=10)
    d.rounded_rectangle((20, 30, 236, 76), 24, fill=INDIGO)
    d.rectangle((20, 56, 236, 76), fill=INDIGO)
    for r in range(2):
        for c in range(2):
            col = AMBER if (r, c) == (0, 1) else VIOLET
            d.rounded_rectangle((52 + c * 74, 98 + r * 58, 52 + c * 74 + 60, 98 + r * 58 + 44), 8, fill=col)
    return img


def distribution_point_tools():  # server rack
    img, d = canvas()
    for i, y in enumerate((26, 100, 174)):
        d.rounded_rectangle((28, y, 228, y + 58), 14, fill=INDIGO if i != 1 else VIOLET)
        d.ellipse((52, y + 19, 72, y + 39), fill=AMBER if i == 1 else WHITE)
        d.rounded_rectangle((100, y + 22, 200, y + 36), 7, fill=(255, 255, 255, 120))
    return img


def kiosk_tools():  # tablet with a lock
    img, d = canvas()
    d.rounded_rectangle((44, 14, 212, 242), 26, fill=INDIGO)
    d.rounded_rectangle((60, 40, 196, 206), 8, fill=(238, 236, 253, 255))
    d.ellipse((116, 218, 140, 236), fill=WHITE)
    d.rounded_rectangle((88, 118, 168, 178), 10, fill=VIOLET)
    d.arc((102, 78, 154, 134), 180, 360, fill=VIOLET, width=14)
    d.ellipse((120, 136, 136, 152), fill=AMBER)
    return img


def automation_tools():  # three connected workflow steps
    img, d = canvas()
    d.line([(64, 70), (64, 130), (192, 130), (192, 186)], fill=INDIGO, width=14, joint="curve")
    d.rounded_rectangle((26, 24, 104, 78), 14, fill=VIOLET)
    d.rounded_rectangle((152, 104, 230, 158), 14, fill=INDIGO)
    d.rounded_rectangle((152, 186, 230, 240), 14, fill=AMBER)
    d.rounded_rectangle((26, 104, 104, 158), 14, fill=INDIGO)
    return img


LIGHT = (238, 236, 253, 255)
import math


def _ring(d, box, color, width, start=0, end=360):
    d.arc(box, start, end, fill=color, width=width)


def _arrowhead(d, tip, angle, size, color):
    """Triangle with its point at tip, pointing in direction angle (degrees, 0 = right, 90 = down)."""
    a = math.radians(angle)
    left = (tip[0] - size * math.cos(a - 0.5), tip[1] - size * math.sin(a - 0.5))
    right = (tip[0] - size * math.cos(a + 0.5), tip[1] - size * math.sin(a + 0.5))
    d.polygon([tip, left, right], fill=color)


def _page(d, box=(52, 20, 204, 236), fold=True):
    d.rounded_rectangle(box, 18, fill=LIGHT, outline=INDIGO, width=10)
    return box


def policy():  # page with a check
    img, d = canvas()
    _page(d)
    d.line([(88, 132), (118, 162), (172, 96)], fill=AMBER, width=22, joint="curve")
    d.rounded_rectangle((86, 54, 170, 66), 5, fill=VIOLET)
    return img


def inventory():  # clipboard with rows
    img, d = canvas()
    d.rounded_rectangle((44, 34, 212, 238), 20, fill=LIGHT, outline=INDIGO, width=10)
    d.rounded_rectangle((90, 14, 166, 58), 12, fill=VIOLET)
    for i, y in enumerate((88, 130, 172)):
        d.ellipse((70, y, 90, y + 20), fill=AMBER if i == 0 else INDIGO)
        d.rounded_rectangle((104, y + 3, 190, y + 17), 6, fill=VIOLET)
    return img


def discovery():  # radar rings with a dot
    img, d = canvas()
    _ring(d, (24, 24, 232, 232), INDIGO, 16)
    _ring(d, (68, 68, 188, 188), VIOLET, 16)
    d.ellipse((108, 108, 148, 148), fill=AMBER)
    d.line([(128, 128), (208, 56)], fill=INDIGO, width=14)
    return img


def scan():  # magnifier
    img, d = canvas()
    d.line([(150, 150), (222, 222)], fill=INDIGO, width=34)
    d.ellipse((28, 28, 168, 168), fill=LIGHT, outline=VIOLET, width=18)
    d.line([(64, 98), (92, 126), (134, 70)], fill=AMBER, width=16, joint="curve")
    return img


def evaluate():  # two circular arrows
    img, d = canvas()
    _ring(d, (36, 36, 220, 220), VIOLET, 28, 200, 340)
    _ring(d, (36, 36, 220, 220), INDIGO, 28, 20, 160)
    _arrowhead(d, (212, 112), 100, 62, VIOLET)
    _arrowhead(d, (44, 144), 280, 62, INDIGO)
    d.ellipse((104, 104, 152, 152), fill=AMBER)
    return img


def file_collect():  # page with an arrow in
    img, d = canvas()
    _page(d, (60, 20, 212, 236))
    d.line([(24, 128), (118, 128)], fill=AMBER, width=26)
    _arrowhead(d, (146, 128), 0, 60, AMBER)
    d.rounded_rectangle((150, 70, 190, 82), 5, fill=VIOLET)
    d.rounded_rectangle((150, 176, 190, 188), 5, fill=VIOLET)
    return img


def metering():  # gauge
    img, d = canvas()
    d.pieslice((20, 40, 236, 256), 180, 360, fill=LIGHT, outline=INDIGO, width=10)
    d.pieslice((28, 48, 228, 248), 200, 250, fill=VIOLET)
    d.pieslice((28, 48, 228, 248), 250, 290, fill=AMBER)
    d.line([(128, 148), (176, 84)], fill=DARK, width=14)
    d.ellipse((108, 128, 148, 168), fill=INDIGO)
    return img


def send():  # paper plane
    img, d = canvas()
    d.polygon([(20, 118), (236, 28), (166, 228), (118, 150)], fill=INDIGO)
    d.polygon([(118, 150), (236, 28), (96, 170)], fill=VIOLET)
    d.polygon([(118, 150), (166, 228), (146, 176)], fill=AMBER)
    return img


def store():  # shopping bag
    img, d = canvas()
    d.rounded_rectangle((36, 70, 220, 236), 22, fill=INDIGO)
    d.arc((82, 18, 174, 126), 180, 360, fill=VIOLET, width=18)
    d.ellipse((84, 120, 116, 152), fill=WHITE)
    d.ellipse((140, 120, 172, 152), fill=WHITE)
    d.polygon([(128, 166), (146, 190), (128, 214), (110, 190)], fill=AMBER)
    return img


def info():  # round i
    img, d = canvas()
    d.ellipse((18, 18, 238, 238), fill=VIOLET)
    d.ellipse((108, 46, 148, 86), fill=AMBER)
    d.rounded_rectangle((108, 102, 148, 208), 12, fill=WHITE)
    return img


def health():  # heart with pulse
    img, d = canvas()
    d.polygon([(128, 232), (24, 112)], fill=INDIGO)
    d.ellipse((24, 36, 136, 148), fill=VIOLET)
    d.ellipse((120, 36, 232, 148), fill=VIOLET)
    d.polygon([(30, 118), (226, 118), (128, 234)], fill=VIOLET)
    d.line([(36, 128), (92, 128), (112, 82), (144, 176), (164, 128), (220, 128)], fill=AMBER, width=14, joint="curve")
    return img


def cache():  # stacked boxes
    img, d = canvas()
    for i, y in enumerate((150, 86, 22)):
        d.rounded_rectangle((30, y, 226, y + 70), 14, fill=INDIGO if i != 1 else VIOLET)
        d.ellipse((52, y + 24, 74, y + 46), fill=AMBER if i == 2 else WHITE)
        d.rounded_rectangle((96, y + 28, 196, y + 42), 7, fill=(255, 255, 255, 140))
    return img


def clear():  # trash can
    img, d = canvas()
    d.rounded_rectangle((52, 76, 204, 236), 18, fill=INDIGO)
    d.rounded_rectangle((32, 50, 224, 76), 10, fill=VIOLET)
    d.rounded_rectangle((100, 22, 156, 54), 10, fill=VIOLET)
    for x in (88, 122, 156):
        d.rounded_rectangle((x, 100, x + 14, 208), 7, fill=AMBER if x == 122 else WHITE)
    return img


def sliders():  # size sliders
    img, d = canvas()
    for y, x, c in ((64, 70, AMBER), (128, 160, VIOLET), (192, 100, AMBER)):
        d.rounded_rectangle((26, y - 8, 230, y + 8), 8, fill=INDIGO)
        d.ellipse((x - 24, y - 24, x + 24, y + 24), fill=c, outline=DARK, width=6)
    return img


def restart():  # circular arrow around a power bar
    img, d = canvas()
    _ring(d, (30, 30, 226, 226), VIOLET, 30, 30, 320)
    _arrowhead(d, (232, 100), 50, 78, VIOLET)
    d.rounded_rectangle((112, 70, 144, 160), 14, fill=AMBER)
    return img


def stop():  # octagon stop
    img, d = canvas()
    d.ellipse((18, 18, 238, 238), fill=INDIGO)
    d.rounded_rectangle((76, 76, 180, 180), 16, fill=AMBER)
    return img


def uninstall():  # box with a minus
    img, d = canvas()
    d.polygon([(128, 24), (226, 70), (226, 176), (128, 232), (30, 176), (30, 70)], fill=INDIGO)
    d.polygon([(128, 24), (226, 70), (128, 116), (30, 70)], fill=VIOLET)
    d.ellipse((120, 130, 232, 242), fill=AMBER, outline=DARK, width=8)
    d.rounded_rectangle((144, 178, 208, 196), 8, fill=DARK)
    return img


def collections():  # a group of three squares
    img, d = canvas()
    d.rounded_rectangle((20, 20, 124, 124), 16, fill=INDIGO)
    d.rounded_rectangle((132, 20, 236, 124), 16, fill=VIOLET)
    d.rounded_rectangle((20, 132, 124, 236), 16, fill=VIOLET)
    d.rounded_rectangle((132, 132, 236, 236), 16, fill=AMBER)
    return img


def add():  # plus in a circle
    img, d = canvas()
    d.ellipse((18, 18, 238, 238), fill=VIOLET)
    d.rounded_rectangle((108, 52, 148, 204), 12, fill=WHITE)
    d.rounded_rectangle((52, 108, 204, 148), 12, fill=WHITE)
    return img


def remove():  # minus in a circle
    img, d = canvas()
    d.ellipse((18, 18, 238, 238), fill=INDIGO)
    d.rounded_rectangle((52, 108, 204, 148), 12, fill=AMBER)
    return img


def messages():  # speech bubble with lines
    img, d = canvas()
    d.rounded_rectangle((18, 28, 238, 188), 30, fill=INDIGO)
    d.polygon([(62, 180), (62, 240), (124, 184)], fill=INDIGO)
    for y, w in ((70, 156), (104, 120), (138, 140)):
        d.rounded_rectangle((52, y, 52 + w, y + 14), 7, fill=WHITE if y != 104 else AMBER)
    return img


def export():  # page with an arrow out
    img, d = canvas()
    _page(d, (28, 20, 180, 236))
    d.line([(112, 128), (206, 128)], fill=AMBER, width=26)
    _arrowhead(d, (240, 128), 0, 60, AMBER)
    d.rounded_rectangle((60, 58, 140, 70), 5, fill=VIOLET)
    d.rounded_rectangle((60, 186, 140, 198), 5, fill=VIOLET)
    return img


def logs():  # page of text lines
    img, d = canvas()
    _page(d)
    for y, w in ((60, 92), (92, 70), (124, 92), (156, 54), (188, 80)):
        d.rounded_rectangle((80, y, 80 + w, y + 14), 7, fill=AMBER if y == 124 else VIOLET)
    return img


def power():  # power symbol
    img, d = canvas()
    _ring(d, (34, 44, 222, 232), INDIGO, 28, 310, 230)
    d.rounded_rectangle((112, 14, 144, 130), 14, fill=AMBER)
    return img


def wake():  # power symbol with signal waves
    img, d = canvas()
    _ring(d, (24, 74, 176, 226), INDIGO, 24, 310, 230)
    d.rounded_rectangle((88, 30, 112, 118), 12, fill=AMBER)
    _ring(d, (150, 20, 236, 106), VIOLET, 12, 270, 360)
    _ring(d, (170, 40, 216, 86), VIOLET, 12, 270, 360)
    return img


def ping():  # signal arcs from a dot
    img, d = canvas()
    d.ellipse((104, 176, 152, 224), fill=AMBER)
    for box, w in (((60, 100, 196, 236), 20), ((20, 60, 236, 276), 20), ((-20, 20, 276, 316), 20)):
        d.arc(box, 235, 305, fill=VIOLET if w else INDIGO, width=w)
    return img


def folder():  # folder
    img, d = canvas()
    d.rounded_rectangle((18, 52, 238, 220), 22, fill=INDIGO)
    d.rounded_rectangle((18, 30, 112, 80), 16, fill=VIOLET)
    d.rounded_rectangle((18, 84, 238, 220), 22, fill=VIOLET)
    d.rounded_rectangle((60, 120, 196, 134), 7, fill=AMBER)
    return img


def computer():  # desktop computer
    img, d = canvas()
    d.rounded_rectangle((22, 28, 234, 176), 20, fill=INDIGO)
    d.rounded_rectangle((40, 46, 216, 158), 8, fill=LIGHT)
    d.rectangle((108, 176, 148, 208), fill=INDIGO)
    d.rounded_rectangle((70, 204, 186, 226), 10, fill=VIOLET)
    d.ellipse((108, 84, 148, 124), fill=AMBER)
    return img


def key():  # key
    img, d = canvas()
    d.ellipse((20, 40, 132, 152), fill=VIOLET)
    d.ellipse((54, 74, 98, 118), fill=(0, 0, 0, 0))
    d.line([(120, 128), (226, 222)], fill=INDIGO, width=30)
    d.rounded_rectangle((176, 170, 214, 186), 6, fill=AMBER)
    d.rounded_rectangle((196, 190, 232, 206), 6, fill=AMBER)
    return img


def lock():  # padlock
    img, d = canvas()
    d.arc((66, 18, 190, 150), 180, 360, fill=VIOLET, width=26)
    d.rounded_rectangle((38, 108, 218, 238), 24, fill=INDIGO)
    d.ellipse((108, 144, 148, 184), fill=AMBER)
    d.rounded_rectangle((120, 170, 136, 208), 7, fill=AMBER)
    return img


def unlock():  # open padlock
    img, d = canvas()
    d.arc((60, 8, 184, 140), 180, 340, fill=VIOLET, width=26)
    d.line([(184, 74), (184, 112)], fill=VIOLET, width=26)
    d.rounded_rectangle((38, 108, 218, 238), 24, fill=INDIGO)
    d.ellipse((108, 144, 148, 184), fill=AMBER)
    d.rounded_rectangle((120, 170, 136, 208), 7, fill=AMBER)
    return img


def updates():  # arrow down into a tray
    img, d = canvas()
    d.rounded_rectangle((30, 156, 226, 232), 18, fill=INDIGO)
    d.rounded_rectangle((60, 176, 196, 192), 8, fill=(255, 255, 255, 150))
    d.rounded_rectangle((108, 20, 148, 118), 10, fill=AMBER)
    _arrowhead(d, (128, 160), 90, 84, AMBER)
    return img


def directory():  # org tree
    img, d = canvas()
    d.line([(128, 82), (128, 128), (56, 128), (56, 164)], fill=INDIGO, width=14)
    d.line([(128, 128), (200, 128), (200, 164)], fill=INDIGO, width=14)
    d.rounded_rectangle((78, 20, 178, 82), 14, fill=VIOLET)
    d.rounded_rectangle((12, 164, 100, 232), 14, fill=INDIGO)
    d.rounded_rectangle((156, 164, 244, 232), 14, fill=AMBER)
    return img


def chip():  # processor
    img, d = canvas()
    for v in (68, 108, 148, 188):
        d.rounded_rectangle((v, 14, v + 20, 242), 6, fill=VIOLET)
        d.rounded_rectangle((14, v, 242, v + 20), 6, fill=VIOLET)
    d.rounded_rectangle((44, 44, 212, 212), 22, fill=INDIGO)
    d.rounded_rectangle((88, 88, 168, 168), 12, fill=AMBER)
    return img


def users():  # two people
    img, d = canvas()
    d.ellipse((136, 40, 220, 124), fill=VIOLET)
    d.pieslice((112, 132, 244, 264), 180, 360, fill=VIOLET)
    d.ellipse((38, 52, 132, 146), fill=INDIGO)
    d.pieslice((8, 156, 162, 310), 180, 360, fill=INDIGO)
    return img


def user():  # one person
    img, d = canvas()
    d.ellipse((72, 24, 184, 136), fill=VIOLET)
    d.pieslice((28, 150, 228, 350), 180, 360, fill=INDIGO)
    return img


def check():  # check in a circle
    img, d = canvas()
    d.ellipse((18, 18, 238, 238), fill=VIOLET)
    d.line([(66, 134), (112, 178), (190, 82)], fill=WHITE, width=26, joint="curve")
    return img


def block():  # circle with a slash
    img, d = canvas()
    d.ellipse((18, 18, 238, 238), fill=INDIGO)
    d.ellipse((50, 50, 206, 206), fill=INDIGO, outline=WHITE, width=22)
    d.line([(76, 180), (180, 76)], fill=AMBER, width=26)
    return img


def clock():  # clock
    img, d = canvas()
    d.ellipse((18, 18, 238, 238), fill=LIGHT, outline=INDIGO, width=16)
    d.line([(128, 128), (128, 62)], fill=VIOLET, width=18)
    d.line([(128, 128), (180, 156)], fill=AMBER, width=18)
    d.ellipse((112, 112, 144, 144), fill=INDIGO)
    return img


def gear():  # cog
    img, d = canvas()
    for k in range(8):
        a = math.radians(k * 45)
        cx, cy = 128 + 98 * math.cos(a), 128 + 98 * math.sin(a)
        d.ellipse((cx - 22, cy - 22, cx + 22, cy + 22), fill=INDIGO)
    d.ellipse((38, 38, 218, 218), fill=INDIGO)
    d.ellipse((88, 88, 168, 168), fill=AMBER)
    d.ellipse((108, 108, 148, 148), fill=(0, 0, 0, 0))
    return img


def registry():  # cube grid
    img, d = canvas()
    for r in range(3):
        for c in range(3):
            col = AMBER if (r, c) == (1, 1) else (INDIGO if (r + c) % 2 == 0 else VIOLET)
            d.rounded_rectangle((20 + c * 74, 20 + r * 74, 20 + c * 74 + 62, 20 + r * 74 + 62), 12, fill=col)
    return img


def deploy():  # arrow up out of a box
    img, d = canvas()
    d.rounded_rectangle((30, 150, 226, 232), 18, fill=INDIGO)
    d.rounded_rectangle((60, 180, 196, 196), 8, fill=(255, 255, 255, 150))
    d.rounded_rectangle((108, 70, 148, 168), 10, fill=AMBER)
    _arrowhead(d, (128, 14), 270, 84, AMBER)
    return img


def server():  # one server unit with a lamp
    img, d = canvas()
    d.rounded_rectangle((24, 56, 232, 200), 22, fill=INDIGO)
    d.rounded_rectangle((24, 56, 232, 128), 22, fill=VIOLET)
    d.rectangle((24, 100, 232, 128), fill=VIOLET)
    d.ellipse((52, 84, 84, 116), fill=AMBER)
    d.ellipse((52, 144, 84, 176), fill=WHITE)
    d.rounded_rectangle((110, 90, 200, 110), 8, fill=(255, 255, 255, 150))
    d.rounded_rectangle((110, 150, 200, 170), 8, fill=(255, 255, 255, 150))
    return img


def warning():  # triangle with an exclamation mark
    img, d = canvas()
    d.polygon([(128, 18), (240, 224), (16, 224)], fill=AMBER, outline=DARK)
    d.rounded_rectangle((112, 88, 144, 158), 12, fill=DARK)
    d.ellipse((110, 174, 146, 210), fill=DARK)
    return img


ICONS = {
    "Azr": azr, "ClientActions": client_actions, "ClientTools": client_tools, "ConsoleTools": console_tools,
    "Dashboards": dashboards, "SecurityTools": security_tools, "RemoteTools": remote_tools, "UserTools": user_tools,
    "ApplicationTools": application_tools, "DistributionPointTools": distribution_point_tools,
    "KioskTools": kiosk_tools, "AutomationTools": automation_tools,
    "Policy": policy,
    "Inventory": inventory,
    "Discovery": discovery,
    "Scan": scan,
    "Evaluate": evaluate,
    "FileCollect": file_collect,
    "Metering": metering,
    "Send": send,
    "Store": store,
    "Info": info,
    "Health": health,
    "Cache": cache,
    "Clear": clear,
    "Sliders": sliders,
    "Restart": restart,
    "Stop": stop,
    "Uninstall": uninstall,
    "Collections": collections,
    "Add": add,
    "Remove": remove,
    "Messages": messages,
    "Export": export,
    "Logs": logs,
    "Power": power,
    "Wake": wake,
    "Ping": ping,
    "Folder": folder,
    "Computer": computer,
    "Key": key,
    "Lock": lock,
    "Unlock": unlock,
    "Updates": updates,
    "Directory": directory,
    "Chip": chip,
    "Users": users,
    "User": user,
    "Check": check,
    "Block": block,
    "Clock": clock,
    "Gear": gear,
    "Registry": registry,
    "Deploy": deploy,
    "Server": server,
    "Warning": warning,
}

if __name__ == "__main__":
    OUT.mkdir(exist_ok=True)
    for name, draw in ICONS.items():
        draw().resize((32, 32), Image.LANCZOS).save(OUT / f"{name}.png")
    print(f"Wrote {len(ICONS)} icons to {OUT}")
