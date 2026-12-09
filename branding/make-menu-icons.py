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


ICONS = {
    "Azr": azr, "ClientActions": client_actions, "ClientTools": client_tools, "ConsoleTools": console_tools,
    "Dashboards": dashboards, "SecurityTools": security_tools, "RemoteTools": remote_tools, "UserTools": user_tools,
    "ApplicationTools": application_tools, "DistributionPointTools": distribution_point_tools,
    "KioskTools": kiosk_tools, "AutomationTools": automation_tools,
}

if __name__ == "__main__":
    OUT.mkdir(exist_ok=True)
    for name, draw in ICONS.items():
        draw().resize((32, 32), Image.LANCZOS).save(OUT / f"{name}.png")
    print(f"Wrote {len(ICONS)} icons to {OUT}")
