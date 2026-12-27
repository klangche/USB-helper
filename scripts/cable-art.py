#!/usr/bin/env python3
"""Draws the cable pictures of the USB standards page (src/UsbHelper.App/Assets/cables/).

Our own drawings, rendered from scratch: every wire is a round tube along a curve, lit from the upper left, with a
transparent background so it works in light and dark. The colours are the page's legend, not real wire colours.
Run from the repository root: python3 scripts/cable-art.py  (needs numpy and Pillow).
"""
from pathlib import Path

import numpy as np
from PIL import Image

SS = 2  # supersampling
LIGHT = np.array([-0.35, -0.75, 0.56])
LIGHT /= np.linalg.norm(LIGHT)
HALF = LIGHT + np.array([0.0, 0.0, 1.0])
HALF /= np.linalg.norm(HALF)


def rgb(text):
    return np.array([int(text[i:i + 2], 16) for i in (1, 3, 5)], float) / 255


JACKET, WRAP, BRAID, FOIL = rgb("#3B3F47"), rgb("#E4E6E9"), rgb("#AEB5BF"), rgb("#BFC5CD")
POWER, GROUND, SETUP = rgb("#E5484D"), rgb("#3A3F47"), rgb("#D98A0B")
D_PLUS, D_MINUS = rgb("#0062CC"), rgb("#4D9BF0")
FAST_A, FAST_B, SIDE = rgb("#0E7C66"), rgb("#2FAE8F"), rgb("#8E4EC6")
COPPER, TIN, WHITE = rgb("#D9823F"), rgb("#C3C8CF"), rgb("#EEF0F2")
WINDING, CORE_SKIN = rgb("#C9A66B"), rgb("#34373D")


def unit(v):
    return v / (np.linalg.norm(v) + 1e-9)


def bezier(p0, p1, p2, p3, n=400):
    t = np.linspace(0, 1, n)[:, None]
    p0, p1, p2, p3 = (np.array(p, float) for p in (p0, p1, p2, p3))
    return (1 - t) ** 3 * p0 + 3 * (1 - t) ** 2 * t * p1 + 3 * (1 - t) * t ** 2 * p2 + t ** 3 * p3


def lengths(path):
    return np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(path, axis=0), axis=1))])


def resample(path, step):
    s = lengths(path)
    at = np.linspace(0, s[-1], max(2, int(s[-1] / step) + 1))
    return np.stack([np.interp(at, s, path[:, k]) for k in range(3)], axis=1), at


def frames(path):
    """A tangent and two normals at every point, carried along the path so nothing flips."""
    tangents = np.gradient(path, axis=0)
    tangents /= np.linalg.norm(tangents, axis=1)[:, None] + 1e-9
    normals = np.empty_like(path)
    n = unit(np.cross(tangents[0], [0.0, 0.0, 1.0]))
    for i, t in enumerate(tangents):
        n = unit(n - t * np.dot(n, t))
        normals[i] = n
    return tangents, normals, np.cross(tangents, normals)


def helix(path, radius, turns_per_px, phase, until=1.0):
    """A path that winds around another: a twisted pair, or the strands of a wire."""
    points, s = resample(path, 2.0)
    _, n, b = frames(points)
    # Past "until" the winding stops, easing out, so the stripped ends lie side by side.
    ease = 0.12 * s[-1]
    past = np.clip(s - (until * s[-1] - ease), 0, ease)
    wound = np.minimum(s, until * s[-1] - ease) + past - past * past / (2 * ease)
    angle = phase + (s if until >= 1 else wound) * turns_per_px * 2 * np.pi
    r = np.broadcast_to(radius if np.isscalar(radius) else np.interp(s / s[-1], *radius), s.shape)
    return points + (n * np.cos(angle)[:, None] + b * np.sin(angle)[:, None]) * r[:, None]


def part(path, a, b):
    """The stretch of a path between two fractions of its length."""
    s = lengths(path)
    at = np.linspace(a * s[-1], b * s[-1], max(2, int((b - a) * len(path)) + 2))
    return np.stack([np.interp(at, s, path[:, k]) for k in range(3)], axis=1)


class Scene:
    def __init__(self, width, height):
        self.w, self.h = width * SS, height * SS
        self.z = np.full((self.h, self.w), -1e9)
        self.c = np.zeros((self.h, self.w, 3))

    def put(self, y0, x0, z, colour, mask):
        window = (slice(y0, y0 + z.shape[0]), slice(x0, x0 + z.shape[1]))
        near = mask & (z > self.z[window])
        self.z[window][near] = z[near]
        self.c[window][near] = colour[near]

    def box(self, centre, r):
        x0, x1 = max(0, int(centre[0] - r)), min(self.w, int(centre[0] + r) + 2)
        y0, y1 = max(0, int(centre[1] - r)), min(self.h, int(centre[1] + r) + 2)
        if x1 <= x0 or y1 <= y0:
            return None
        xs, ys = np.meshgrid(np.arange(x0, x1) + 0.5, np.arange(y0, y1) + 0.5)
        return x0, y0, xs - centre[0], ys - centre[1]

    def tube(self, path, radius, colour, look="plastic", cut=True):
        """A round length along a path; cut=True squares off its last end and shows the face."""
        r = radius * SS
        points, s = resample(path * SS, max(1.0, r * 0.035))
        t, n, b = frames(points)
        end, out = points[-1], t[-1]
        for i, c in enumerate(points):
            found = self.box(c, r)
            if found is None:
                continue
            x0, y0, dx, dy = found
            d2 = dx * dx + dy * dy
            inside = d2 < r * r
            dz = np.sqrt(np.maximum(r * r - d2, 0))
            z = c[2] + dz
            if cut and s[-1] - s[i] < r * 1.5:
                inside &= (c[0] + dx - end[0]) * out[0] + (c[1] + dy - end[1]) * out[1] + (z - end[2]) * out[2] <= 0
            normal = np.stack([dx, dy, dz], axis=-1) / r
            along = (s[i] + normal @ t[i] * r) / SS
            around = np.arctan2(normal @ b[i], normal @ n[i])
            self.put(y0, x0, z, shade(normal, colour, look, along, around), inside)
        if cut and out[2] > 0.05:
            found = self.box(end, r)
            if found:
                x0, y0, dx, dy = found
                dz = -(out[0] * dx + out[1] * dy) / out[2]
                far = np.sqrt(dx * dx + dy * dy + dz * dz)
                face = {"braid": colour * 0.28, "plastic": colour * 0.82, "wrap": colour * 0.93}.get(look, colour * 0.7)
                lit = 0.55 + 0.45 * max(0.0, float(out @ LIGHT))
                shadowed = np.clip(0.55 + 0.45 * far / r, 0, 1) if look == "braid" else np.ones_like(far)
                self.put(y0, x0, end[2] + dz, face[None, None, :] * lit * shadowed[..., None], far <= r)

    def image(self, fade=0):
        solid = self.z > -1e8
        colour = self.c.copy()
        # Soft shadows: what is nearer, towards the light, darkens what lies behind it.
        dark = np.zeros_like(self.z)
        for step in range(3, 40, 3):
            dy, dx = int(round(LIGHT[1] * step * SS)), int(round(LIGHT[0] * step * SS))
            nearer = np.roll(self.z, (-dy, -dx), axis=(0, 1))
            dark += (nearer > self.z + 6 * SS) / 12
        colour *= (1 - 0.45 * np.clip(dark, 0, 1))[..., None]
        data = np.dstack([np.clip(colour, 0, 1) * 255, solid * 255]).astype(np.uint8)
        small = Image.fromarray(data, "RGBA").convert("RGBa").resize((self.w // SS, self.h // SS), Image.LANCZOS)
        picture = np.array(small.convert("RGBA"))
        if fade:  # the cable goes on: it fades out instead of ending at the picture's edge
            ramp = np.clip((picture.shape[1] - np.arange(picture.shape[1])) / fade, 0, 1)
            picture[..., 3] = (picture[..., 3] * ramp).astype(np.uint8)
        return Image.fromarray(picture, "RGBA")


def shade(normal, colour, look, along, around):
    diffuse = np.clip(normal @ LIGHT, 0, 1)
    gloss = np.clip(normal @ HALF, 0, 1)
    base = np.broadcast_to(colour, normal.shape).copy()
    power, shine = 40, 0.45
    if look == "braid":
        a = along / 13 + around * 12 / (2 * np.pi)
        b = along / 13 - around * 12 / (2 * np.pi)
        over = (np.floor(a) + np.floor(b)) % 2 == 0
        thread = np.where(over, (a * 4) % 1, (b * 4) % 1)
        lift = np.where(over, (b) % 1, (a) % 1)
        base *= (0.45 + 0.75 * np.sin(np.pi * thread) * (0.55 + 0.45 * np.sin(np.pi * lift)))[..., None]
        power, shine = 14, 0.55
    elif look == "wrap":
        base *= (0.93 + 0.07 * np.sin(along * 1.7 + around * 23) * np.sin(along * 0.45 - around * 9))[..., None]
        power, shine = 10, 0.12
    elif look == "foil":
        base *= (0.92 + 0.08 * np.sin(along * 0.5 + around * 3))[..., None]
        power, shine = 18, 0.6
    elif look == "spiral":  # fine wires wound around a coax
        thread = (along / 11 + around * 16 / (2 * np.pi)) % 1
        base *= (0.55 + 0.65 * np.sin(np.pi * thread))[..., None]
        power, shine = 16, 0.55
    elif look == "metal":
        power, shine = 24, 0.7
    elif look == "jacket":
        power, shine = 16, 0.22
    light = 0.30 + 0.78 * diffuse
    return base * light[..., None] + (shine * gloss ** power)[..., None] + (0.10 * (1 - normal[..., 2]) ** 3)[..., None]


def bare(scene, path, radius, colour=COPPER):
    """Stripped conductor: copper strands twisted together."""
    strand = radius * 0.40
    for k in range(7):
        wound = path if k == 6 else helix(path, radius * 0.66, 1 / 46, k * np.pi / 3)
        scene.tube(wound, strand, colour, "metal", cut=False)


def wire(scene, path, radius, colour, stripped=0.17):
    scene.tube(part(path, 0, 1 - stripped), radius, colour)
    bare(scene, part(path, 1 - stripped - 0.02, 1), radius * 0.62)


def coax(scene, path, radius, colour):
    """Micro coax, stepped back layer by layer: jacket, wound shield, foil, insulation, copper core."""
    scene.tube(part(path, 0, 0.52), radius, colour)
    scene.tube(part(path, 0.49, 0.67), radius * 0.88, WINDING, "spiral")
    scene.tube(part(path, 0.64, 0.76), radius * 0.74, FOIL, "foil")
    scene.tube(part(path, 0.73, 0.88), radius * 0.62, CORE_SKIN)
    bare(scene, part(path, 0.85, 1), radius * 0.36)


class Cable:
    """The peeled cable itself: jacket, wrap, shield, coming in from the upper right."""

    def __init__(self, scene, shielded=True):
        self.cut = np.array([640.0, 250.0, 20.0])
        jacket = bezier((1130, 150, -400), (940, 112, -280), (760, 196, -110), self.cut)
        self.out = unit(jacket[-1] - jacket[-2])
        scene.tube(jacket, 98, JACKET, "jacket")
        self.face = self.cut
        if shielded:
            self.face = self._layer(scene, self.face, 46, 87, WRAP, "wrap")
            self.face = self._layer(scene, self.face, 74, 79, BRAID, "braid")
        _, n, b = frames(np.stack([self.face - self.out, self.face]))
        self.n, self.b = n[-1], b[-1]

    def _layer(self, scene, start, length, radius, colour, look):
        end = start + self.out * length
        scene.tube(bezier(start - self.out * 30, start, end - self.out * 10, end, 60), radius, colour, look)
        return end

    def run(self, across, up, to, bend):
        """A conductor from a spot on the cut face to its tip, bending on the way."""
        start = self.face + self.n * across + self.b * up - self.out * 25
        to, bend = np.array(to, float), np.array(bend, float)
        return bezier(start, start + self.out * 150, to + bend, to)


def pair(scene, path, first, second, radius, split=18, turns=1 / 105, tips=(0.0, 0.0)):
    """Two wires twisted around each other, opening a little towards their tips."""
    for k, colour in enumerate((first, second)):
        wound = helix(path, ([0, 0.7, 1], [radius * 1.02, radius * 1.1, split]), turns, k * np.pi + tips[0], until=0.8)
        wire(scene, part(wound, 0, 1 - tips[1] * k), radius, colour)


def foiled(scene, path, radius=9.5):
    """A fast pair in its own foil shield, stripped back to the two twisted wires."""
    scene.tube(part(path, 0, 0.46), radius * 2.05, FOIL, "foil")
    pair(scene, part(path, 0.43, 1), FAST_A, FAST_B, radius, split=17, tips=(0.8, 0.07))


def full_featured():
    scene = Scene(1000, 520)
    cable = Cable(scene)
    run = cable.run
    wire(scene, run(-10, -52, (300, 62, -40), (110, -20, -20)), 9, SIDE, 0.13)
    foiled(scene, run(30, -38, (205, 112, -5), (150, -50, 0)))
    wire(scene, run(-35, -35, (100, 205, 35), (170, -90, 0)), 16, POWER, 0.15)
    wire(scene, run(45, -12, (330, 150, 0), (90, 30, 0)), 8, SETUP, 0.14)
    foiled(scene, run(-44, 4, (50, 300, 25), (190, -20, 0)))
    pair(scene, run(6, -2, (135, 345, 70), (170, -70, 20)), D_PLUS, D_MINUS, 9, split=20, turns=1 / 90)
    wire(scene, run(52, 18, (330, 265, 25), (110, -40, 0)), 8, SETUP, 0.14)
    foiled(scene, run(-18, 42, (150, 455, 40), (150, -130, 0)))
    wire(scene, run(30, 38, (265, 400, 80), (120, -100, 20)), 16, GROUND, 0.15)
    foiled(scene, run(40, 50, (350, 485, 20), (80, -110, 0)))
    wire(scene, run(12, 56, (455, 440, 55), (20, -90, 0)), 9, SIDE, 0.13)
    return scene.image(fade=110)


def usb2():
    scene = Scene(1000, 520)
    cable = Cable(scene)
    run = cable.run
    wire(scene, run(-30, -35, (165, 120, 0), (170, -90, 0)), 21, POWER, 0.15)
    pair(scene, run(-5, 0, (80, 300, 60), (230, -90, 20)), D_PLUS, D_MINUS, 13, split=28, turns=1 / 130)
    wire(scene, run(32, 8, (285, 205, 30), (150, -40, 0)), 11, SETUP, 0.14)
    wire(scene, run(10, 45, (240, 440, 70), (170, -130, 0)), 21, GROUND, 0.15)
    return scene.image(fade=110)


def power_only():
    scene = Scene(1000, 520)
    cable = Cable(scene, shielded=False)
    run = cable.run
    wire(scene, run(-38, -30, (170, 130, 10), (180, -100, 0)), 27, POWER, 0.15)
    wire(scene, run(8, 4, (215, 300, 60), (170, -70, 20)), 13, SETUP, 0.14)
    wire(scene, run(30, 42, (260, 440, 50), (160, -140, 0)), 27, GROUND, 0.15)
    return scene.image(fade=110)


def full_coax():
    """A full-featured cable with its fast wires built as micro coax: two to each of the four pairs."""
    scene = Scene(1000, 520)
    cable = Cable(scene)
    run = cable.run
    wire(scene, run(-20, -52, (300, 52, -30), (120, -20, -20)), 8, SIDE, 0.12)
    coax(scene, run(25, -42, (215, 90, 0), (170, -60, 0)), 22, FAST_A)
    coax(scene, run(-30, -38, (150, 160, 20), (200, -60, 0)), 22, FAST_B)
    wire(scene, run(48, -14, (350, 135, 10), (90, 10, 0)), 16, POWER, 0.17)
    coax(scene, run(-50, -4, (105, 232, 40), (200, -30, 0)), 22, FAST_A)
    pair(scene, run(4, -4, (120, 318, 90), (180, -60, 20)), D_PLUS, D_MINUS, 8, split=17, turns=1 / 85)
    coax(scene, run(-40, 30, (135, 390, 60), (190, -90, 0)), 22, FAST_B)
    wire(scene, run(52, 14, (370, 245, 60), (90, -30, 0)), 7, SETUP, 0.13)
    coax(scene, run(-6, 40, (215, 455, 80), (150, -120, 0)), 22, FAST_A)
    wire(scene, run(28, 26, (335, 345, 100), (110, -60, 0)), 16, GROUND, 0.17)
    coax(scene, run(30, 46, (330, 488, 50), (90, -110, 0)), 22, FAST_B)
    wire(scene, run(52, 40, (420, 395, 40), (60, -50, 0)), 7, SETUP, 0.13)
    coax(scene, run(14, 58, (460, 460, 40), (20, -80, 0)), 22, FAST_A)
    coax(scene, run(50, 30, (500, 385, 20), (20, -60, 0)), 22, FAST_B)
    wire(scene, run(10, -54, (420, 70, -20), (60, -10, 0)), 8, SIDE, 0.14)
    return scene.image(fade=110)


def construction(kind):
    """One pair of wires, built twisted or shielded, or two micro coax wires, close up."""
    scene = Scene(420, 210)
    middle = bezier((470, 45, -60), (340, 40, -10), (270, 140, 20), (40, 130, 40))
    if kind == "twisted":
        for k, colour in enumerate((FAST_A, FAST_B)):
            wound = helix(middle, ([0, 0.7, 1], [23, 24, 40]), 1 / 135, k * np.pi + 0.3, until=0.8)
            wire(scene, wound, 21, colour, 0.14)
    elif kind == "shielded":
        def step(to, radius, colour, look):
            scene.tube(part(middle, 0, to), radius, colour, look)
        step(0.24, 62, JACKET, "jacket")
        step(0.44, 54, BRAID, "braid")
        step(0.56, 48, FOIL, "foil")
        for k, colour in enumerate((FAST_A, FAST_B)):
            wound = helix(part(middle, 0.5, 1), ([0, 1], [23, 36]), 1 / 190, k * np.pi + 0.6, until=0.72)
            wire(scene, wound, 20, colour, 0.22)
    else:  # micro coax: each wire is a small cable of its own
        for k, offset in enumerate((-46, 46)):
            path = middle + np.array([offset * 0.2, offset, k * 8])
            path = path + np.outer(np.linspace(0, 1, len(path)) ** 2, [0, offset * 0.4, 0])
            coax(scene, path, 36, (FAST_A, FAST_B)[k])
    return scene.image()


def main():
    target = Path("src/UsbHelper.App/Assets/cables")
    target.mkdir(parents=True, exist_ok=True)
    pictures = {
        "power-only": power_only, "usb2": usb2, "full-featured": full_featured, "full-coax": full_coax,
        "twisted": lambda: construction("twisted"), "shielded": lambda: construction("shielded"),
        "micro-coax": lambda: construction("coax"),
    }
    for name, draw in pictures.items():
        draw().save(target / f"{name}.png", optimize=True)
        print(name)


if __name__ == "__main__":
    main()
