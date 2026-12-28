"""The two "plug in the socket" diagrams: python3 plug-pins.py writes ../pictures/plug-way-{up,over}.webp (needs Pillow).

Every contact of a USB-C plug keeps a hint of its signal colour, nearly gone; only D+ and D- are at full strength, and B6 and B7 are not
in the plug. "over" is the same plug turned 180 degrees. Colours and layout follow the app's own plug diagrams. The background
is transparent and the labels are a middle grey, so one picture reads on light and dark."""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

S = 3  # drawn large, so it stays sharp when opened
TOP = [("A12", "GND"), ("A11", "RX+"), ("A10", "RX−"), ("A9", "V+"), ("A8", "SBU"), ("A7", "D−"), ("A6", "D+"), ("A5", "CC"),
       ("A4", "V+"), ("A3", "TX−"), ("A2", "TX+"), ("A1", "GND")]
BOTTOM = [("B1", "GND"), ("B2", "TX+"), ("B3", "TX−"), ("B4", "V+"), ("B5", "VCONN"), ("B6", "D+"), ("B7", "D−"), ("B8", "SBU"),
          ("B9", "V+"), ("B10", "RX−"), ("B11", "RX+"), ("B12", "GND")]
NOT_IN_PLUG = {"B6", "B7"}
COLOUR = {"GND": "#8A919C", "V+": "#E5484D", "CC": "#C98200", "VCONN": "#C98200", "D+": "#2A8CFF", "D−": "#2A8CFF", "SBU": "#8E4EC6"}
FAST, METAL, CAVITY, TEXT, BRIGHT = "#0E9C7E", "#B9C0C9", "#1B1E24", "#80868F", "#1F7AE0"
TONED = 0.14  # almost gone, a hint of the colour left (owner 2026-12-28)
FAINT = 90  # the other contacts' names, see-through


def rgb(value):
    return tuple(int(value[i:i + 2], 16) for i in (1, 3, 5))


def mix(colour, back, share):
    return tuple(round(c * share + b * (1 - share)) for c, b in zip(rgb(colour), rgb(back)))


def font(size):
    for name in ("Inter-SemiBold.ttf", "DejaVuSans-Bold.ttf"):
        try:
            return ImageFont.truetype(name, size * S)
        except OSError:
            pass
    return ImageFont.load_default(size * S)


def draw(top, bottom):
    width, height, pitch = 512, 190, 37
    picture = Image.new("RGBA", (width * S, height * S))
    pen = ImageDraw.Draw(picture)

    def box(x0, y0, x1, y1, radius, **paint):
        pen.rounded_rectangle([x0 * S, y0 * S, x1 * S, y1 * S], radius * S, **paint)

    def text(x, y, value, size, colour):
        fill = rgb(colour) + (255 if colour == BRIGHT else FAINT,)
        pen.text((x * S, y * S), value, font=font(size), fill=fill, anchor="mm")

    box(0, 40, width, 150, 22, fill=METAL)
    box(8, 48, width - 8, 142, 20, fill=CAVITY)
    for row, pins in enumerate((top, bottom)):
        for i, (pin, name) in enumerate(pins):
            if pin in NOT_IN_PLUG:
                continue
            x = (width - pitch * 12) / 2 + pitch * i + pitch / 2
            bright = name in ("D+", "D−")
            colour = COLOUR.get(name, FAST)
            y = 56 if row == 0 else 104
            box(x - 13, y, x + 13, y + 30, 3, fill=mix(colour, CAVITY, 1 if bright else TONED),
                outline=rgb("#E7C873") if bright else mix("#E7C873", CAVITY, TONED), width=2 * S)
            size = 8 if name == "VCONN" else 14 if bright else 11
            text(x, 28 if row == 0 else 162, name, size, BRIGHT if bright else TEXT)
            text(x, 10 if row == 0 else 180, pin, 10 if bright else 8, BRIGHT if bright else TEXT)
    return picture


pictures = Path(__file__).resolve().parent.parent / "pictures"
up = draw(TOP, BOTTOM)
up.save(pictures / "plug-way-up.webp", lossless=True)
draw(BOTTOM[::-1], TOP[::-1]).save(pictures / "plug-way-over.webp", lossless=True)
