#!/usr/bin/env python3
"""Renders the cable and plug pictures of the USB standards page (../pictures/).

Our own 3D models, path traced with Blender's Python module: jacket, braid woven from single wires, coax with a
wound shield, insulation and twisted copper strands. The colours are the page's legend, not real wire colours.
Run from the root of the database branch, with Python 3.11:
pip install bpy==5.0.1 numpy pillow && python standards/source/cable-render.py
Options: --only NAME, --draft (small and fast).
"""
import math
import random
import sys
from pathlib import Path

import bpy  # first: it brings bmesh and mathutils with it
import bmesh
import numpy as np
from bpy_extras.object_utils import world_to_camera_view
from mathutils import Matrix, Vector
from PIL import Image

OUT = Path(__file__).resolve().parent.parent / "pictures"
TAU = 2 * math.pi


def linear(code):
    def channel(value):
        value /= 255
        return value / 12.92 if value <= 0.04045 else ((value + 0.055) / 1.055) ** 2.4
    return tuple(channel(int(code[i:i + 2], 16)) for i in (1, 3, 5)) + (1,)


def material(name, colour, metal=0.0, rough=0.4, bump=0.0, scale=60.0, coat=0.0):
    found = bpy.data.materials.get(name)
    if found:
        return found
    made = bpy.data.materials.new(name)
    made.use_nodes = True
    nodes, links = made.node_tree.nodes, made.node_tree.links
    shader = nodes["Principled BSDF"]
    shader.inputs["Base Color"].default_value = linear(colour) if isinstance(colour, str) else colour
    shader.inputs["Metallic"].default_value = metal
    shader.inputs["Roughness"].default_value = rough
    shader.inputs["Coat Weight"].default_value = coat
    if bump:
        noise = nodes.new("ShaderNodeTexNoise")
        noise.inputs["Scale"].default_value = scale
        noise.inputs["Detail"].default_value = 3
        place = nodes.new("ShaderNodeNewGeometry")
        height = nodes.new("ShaderNodeBump")
        height.inputs["Strength"].default_value = bump
        height.inputs["Distance"].default_value = 0.02
        links.new(place.outputs["Position"], noise.inputs["Vector"])
        links.new(noise.outputs["Fac"], height.inputs["Height"])
        links.new(height.outputs["Normal"], shader.inputs["Normal"])
    return made


def copper():
    return material("copper", (0.93, 0.47, 0.22, 1), 1.0, 0.27)


def shield_copper():
    return material("shield", (0.83, 0.56, 0.26, 1), 1.0, 0.3)


def tin():
    return material("tin", (0.66, 0.68, 0.70, 1), 1.0, 0.3)


def plastic(code, rough=0.3):
    return material(f"plastic{code}{rough}", code, 0.0, rough, 0.04, 90, 0.25)


def strands(paths, radius, skin, resolution=4):
    """Round wires along the given paths, their ends closed, as one object."""
    curve = bpy.data.curves.new("wire", "CURVE")
    curve.dimensions = "3D"
    curve.bevel_depth = radius
    curve.bevel_resolution = resolution
    curve.use_fill_caps = True
    for path in paths:
        spline = curve.splines.new("POLY")
        spline.points.add(len(path) - 1)
        for point, place in zip(spline.points, path):
            point.co = (*place, 1)
    curve.materials.append(skin)
    made = bpy.data.objects.new("wire", curve)
    bpy.context.collection.objects.link(made)
    return made


def shell(x0, x1, outer, inner, skin, bevel=0.0, segments=160):
    """A hollow cylinder along x: the jacket and the wrappings under it."""
    mesh = bmesh.new()
    rings = []
    for x, r in ((x0, inner), (x0, outer), (x1, outer), (x1, inner)):
        rings.append([mesh.verts.new((x, r * math.cos(a * TAU / segments), r * math.sin(a * TAU / segments))) for a in range(segments)])
    for i in range(4):
        first, second = rings[i], rings[(i + 1) % 4]
        for a in range(segments):
            mesh.faces.new((first[a], first[(a + 1) % segments], second[(a + 1) % segments], second[a]))
    bmesh.ops.recalc_face_normals(mesh, faces=mesh.faces)
    data = bpy.data.meshes.new("shell")
    mesh.to_mesh(data)
    mesh.free()
    data.materials.append(skin)
    for face in data.polygons:
        face.use_smooth = True
    data.set_sharp_from_angle(angle=math.radians(40))
    made = bpy.data.objects.new("shell", data)
    bpy.context.collection.objects.link(made)
    if bevel:
        soften = made.modifiers.new("bevel", "BEVEL")
        soften.width = bevel
        soften.segments = 5
        soften.limit_method = "ANGLE"
    return made


def braid(x0, x1, radius, wire, skin, carriers=14, each=5, pitch=2.3, seed=3):
    """Flat bundles of single wires wound both ways, passing over and under each other, frayed a little at the end."""
    random.seed(seed)
    paths = []
    steps = 90
    for way in (1, -1):
        for c in range(carriers):
            for k in range(each):
                start = TAU * c / carriers + k * wire * 2.05 / radius
                stop = x0 + random.uniform(-0.035, 0.035)
                path = []
                for i in range(steps + 1):
                    x = stop + (x1 - stop) * i / steps
                    angle = start + way * TAU * x / pitch
                    weave = math.sin(carriers * TAU * x / pitch + (c % 2) * math.pi) * way
                    r = radius + weave * wire * 1.1
                    path.append((x, r * math.cos(angle), r * math.sin(angle)))
                paths.append(path)
    strands(paths, wire, skin, 2)


class Wire:
    """One conductor leaving the cable: where it sits in the bundle, how far it sticks out and how it spreads."""

    def __init__(self, y, z, tip, splay=0.06, bend=(0.0, 0.0), start=2.0, leave=0.9):
        self.y, self.z, self.tip, self.splay, self.bend, self.start, self.leave = y, z, tip, splay, bend, start, leave

    def centre(self, x):
        out = max(0.0, self.leave - x)
        grow = 1 + self.splay * out * out
        return Vector((x, self.y * grow + self.bend[0] * out * out, self.z * grow + self.bend[1] * out * out))

    def path(self, x0, x1, steps=60):
        return [self.centre(x0 + (x1 - x0) * i / steps) for i in range(steps + 1)]

    def helix(self, x0, x1, radius, phase, pitch, steps=110):
        points = []
        for i in range(steps + 1):
            x = x0 + (x1 - x0) * i / steps
            c = self.centre(x)
            along = (self.centre(x - 0.01) - self.centre(x + 0.01)).normalized()
            side = along.cross(Vector((0, 0, 1))).normalized()
            up = side.cross(along)
            angle = phase + TAU * x / pitch
            points.append(c + (side * math.cos(angle) + up * math.sin(angle)) * radius)
        return points


def disc(wire, x, radius, skin):
    """Closes the cut face of a layer."""
    strands([[wire.centre(x + 0.02), wire.centre(x + 0.012)]], radius, skin, 8)


def core(wire, x0, x1, radius, pitch=0.75, rings=2, skin=None):
    """Copper strands twisted together and cut off square: 7 of them, or 19."""
    one = radius / (2 * rings + 1)
    paths = [wire.path(x0, x1)]
    for ring in range(1, rings + 1):
        for k in range(6 * ring):
            paths.append(wire.helix(x0, x1, one * 2.0 * ring, TAU * k / (6 * ring), pitch))
    strands(paths, one * 1.02, skin or copper(), 3)


def coax(wire, colour, radius, graphene_shield=False, short=1.0):
    """Micro coax, stepped back layer by layer: coloured jacket, shield, insulation, twisted copper.

    short shrinks the lengths of the steps, for the coax inside a plug head.
    """
    tip = wire.tip
    jacket, shield, inside = tip + 1.15 * short, tip + 0.56 * short, tip + 0.25 * short
    if graphene_shield:
        shield = inside + 0.06 * short  # only a rim of the insulation shows, to keep shield and copper apart
    strands([wire.path(wire.start, jacket)], radius, plastic(colour), 8)
    if graphene_shield:
        # A thin skin on the insulation: graphene is thinner than a metal shield.
        strands([wire.path(jacket + 0.02, shield)], radius * 0.735, graphene_skin(), 6)
        honeycomb(wire, shield, jacket, radius * 0.745, 9, 0.016)
    else:
        count = 22
        fine = radius * 0.1
        strands([wire.path(jacket + 0.02, shield)], radius * 0.83, shield_copper(), 6)
        strands([wire.helix(jacket + 0.02, shield - 0.012 * (k % 3), radius * 0.84, TAU * k / count, 1.15 * short) for k in range(count)], fine, shield_copper(), 2)
    strands([wire.path(shield + 0.05, inside)], radius * 0.7, plastic("#17191D", 0.34), 8)
    core(wire, inside + 0.05, tip, radius * 0.53)


def insulated(wire, colour, radius, bare=0.3, rings=2):
    strands([wire.path(wire.start, wire.tip + bare)], radius, plastic(colour), 8)
    core(wire, wire.tip + bare + 0.05, wire.tip, radius * 0.66, 0.9, rings)


def twisted(wire, colours, radius, bare=0.24, pitch=1.25, untwist=0.55):
    """Two insulated wires wound around each other, parted at their ends."""
    for k, colour in enumerate(colours):
        def centre(x, k=k):
            middle = wire.centre(x)
            done = max(0.0, wire.tip + untwist - x)
            angle = TAU * max(x, wire.tip + untwist) / pitch + k * math.pi
            r = radius * (1.02 + 1.5 * done * done / untwist)
            return middle + Vector((0, math.cos(angle) * r, math.sin(angle) * r))
        lead = Wire(0, 0, wire.tip + 0.02 * k)
        lead.centre = centre
        insulated(lead_start(lead, wire.start), colour, radius, bare, 1)


def lead_start(lead, start):
    lead.start = start
    return lead


# The guide's shared parts: the jacket's colour and the wire colours; every USB-C plug is plug() below.
# The wire colours are the page's legend: ground, power, the USB 2.0 pair, and amber for CC and VCONN.
GROUND_WIRE, POWER_WIRE, SETUP_WIRE, DATA_WIRES = "#3A3F47", "#E5484D", "#D98A0B", ("#0062CC", "#4D9BF0")


def jacket_skin(radius=1.0, name="jacket"):
    """The matte jacket, its grain the same whatever the cable is drawn at."""
    return material(name, "#2B2E34", 0.0, 0.42, 0.16, 38 / radius)


def jacket(cut=1.5, outer=1.0, wrap=True, shield=True, far=14.0):
    """The cable itself, coming from the right: the outer jacket, then the wrap and the braid sticking out of it."""
    shell(cut, far, outer, outer * 0.83, jacket_skin(), 0.055)
    if wrap:
        shell(cut - 0.22, cut + 0.5, outer * 0.825, outer * 0.77, material("wrap", "#E9E9E4", 0.0, 0.62, 0.55, 26), 0.012)
    if shield:
        braid(cut - 0.66, cut + 0.3, outer * 0.752, 0.0155, tin(), 16, 6, 2.0)
        shell(cut - 0.25, cut + 0.4, outer * 0.71, outer * 0.69, material("foil", (0.55, 0.57, 0.6, 1), 1.0, 0.33, 0.35, 20))
    shell(cut + 0.55, far, outer * 0.82, 0.0, material("inside", "#101114", 0.0, 0.8))


def ring(angle, distance):
    return distance * math.cos(math.radians(angle)), distance * math.sin(math.radians(angle))


def full_coax(graphene_shields=False):
    """A full-featured cable with its fast wires as micro coax. With graphene_shields the same wires lie in the same
    places and only the shields differ: graphene on every coax, around every pair and around them all."""
    jacket(shield=not graphene_shields)
    if graphene_shields:
        shell(0.75, 2.0, 0.752, 0.744, graphene_skin())  # where the metal braid would be, far thinner
        honeycomb(Wire(0, 0, 0), 0.75, 1.5, 0.754, 42, 0.012)
    teal, light = "#0E7C66", "#2FAE8F"
    tips = [-0.75, -0.3, -1.2, -0.55, -0.15, -1.0, -0.4, -0.9]
    wires = []
    for i, tip in enumerate(tips):
        y, z = ring(i * 45 + 18, 0.53)
        wires.append(Wire(y, z, tip, 0.07, start=2.1, leave=1.1))
        coax(wires[-1], teal if i % 2 == 0 else light, 0.2, graphene_shields)
    if graphene_shields:
        for one, two in zip(wires[::2], wires[1::2]):
            pair_shield(one, two, (one.tip + two.tip) / 2 + 1.12, 2.1, 0.212)
    y, z = ring(150, 0.2)
    insulated(Wire(y, z, -1.55, 0.1), "#E5484D", 0.14)
    y, z = ring(200, 0.28)
    insulated(Wire(y, z, -1.75, 0.16, (-0.05, -0.02)), "#3A3F47", 0.14)
    y, z = ring(232, 0.2)
    twisted(Wire(y, z, -1.35, 0.05, (-0.02, -0.02)), ("#0062CC", "#4D9BF0"), 0.062)
    y, z = ring(62, 0.2)
    insulated(Wire(y, z, -1.25, 0.2, (0.02, 0.05)), "#D98A0B", 0.075, 0.24, 1)
    for angle, tip in ((115, -1.55), (262, -1.7)):
        y, z = ring(angle, 0.3)
        insulated(Wire(y, z, tip, 0.2), "#8E4EC6", 0.065, 0.22, 1)


def full_featured():
    """A full-featured cable with shielded twisted pairs."""
    jacket()
    for angle, tip in ((40, -0.45), (135, -0.95), (222, -0.3), (318, -0.75)):
        y, z = ring(angle, 0.47)
        pair = Wire(y, z, tip, 0.06, start=2.1)
        strands([pair.path(2.1, tip + 1.2)], 0.215, material("pairfoil", (0.72, 0.74, 0.77, 1), 1.0, 0.34, 0.3, 30), 8)
        strands([pair.path(tip + 1.22, tip + 1.08)], 0.19, material("drainwrap", "#E9E9E4", 0.0, 0.6, 0.4, 30), 8)
        twisted(Wire(y, z, tip, 0.06, start=tip + 1.25), ("#0E7C66", "#2FAE8F"), 0.11, 0.25, 1.4, 0.5)
    insulated(Wire(*ring(90, 0.52), -0.9, 0.06), "#E5484D", 0.15)
    insulated(Wire(*ring(272, 0.52), -0.75, 0.06), "#22252A", 0.15)
    twisted(Wire(*ring(180, 0.2), -1.35, 0.06, (-0.02, -0.02)), ("#0062CC", "#4D9BF0"), 0.078, 0.24, 1.3)
    insulated(Wire(*ring(0, 0.45), -0.6, 0.12), "#D98A0B", 0.08, 0.24, 1)
    for angle, tip in ((180, -0.3), (0, -0.85)):
        insulated(Wire(*ring(angle, 0.62), tip, 0.2), "#8E4EC6", 0.062, 0.22, 1)


def usb2():
    jacket()
    insulated(Wire(*ring(80, 0.43), -1.0, 0.1), "#E5484D", 0.21)
    insulated(Wire(*ring(280, 0.43), -0.75, 0.1), "#22252A", 0.21)
    twisted(Wire(*ring(185, 0.3), -1.35, 0.06, (-0.02, 0)), ("#0062CC", "#4D9BF0"), 0.14, 0.3, 2.1, 0.8)
    insulated(Wire(*ring(5, 0.4), -1.25, 0.12), "#D98A0B", 0.11)
    strands([Wire(0, 0, 0).path(2.0, 0.45)], 0.13, plastic("#17191D", 0.5), 8)


def honeycomb(wire, x0, x1, radius, cells=14, line=0.022):
    """The graphene lattice, drawn large: thin hexagons around a shield, so it can be told from foil."""
    around = TAU * radius / cells
    side = around / math.sqrt(3)
    skin = material("lattice", (0.17, 0.19, 0.22, 1), 0.3, 0.55)

    def place(x, turn):
        angle = turn / radius
        return wire.centre(x) + Vector((0, math.cos(angle) * radius, math.sin(angle) * radius))

    paths = []
    for row in range(int((x1 - x0) / (side * 1.5)) + 1):
        x = x0 + row * side * 1.5
        for c in range(cells):
            turn = (c + row % 2 / 2) * around
            corners = [(x, turn - around / 2), (x + side / 2, turn), (x, turn + around / 2)]
            corners = [(x - side, turn - around / 2)] + corners
            for (xa, ta), (xb, tb) in zip(corners, corners[1:]):
                if min(xa, xb) >= x0 - 1e-6 and max(xa, xb) <= x1:
                    paths.append([place(xa + (xb - xa) * i / 4, ta + (tb - ta) * i / 4) for i in range(5)])
    strands(paths, radius * line, skin, 2)


def pair_shield(one, two, x0, x1, radius, steps=40, around=28):
    """A graphene shield around two wires lying side by side: a flat oval that follows them both, with its lattice."""
    def place(x, turn):
        """A point of the oval: turn is the distance round it."""
        a, b = one.centre(x), two.centre(x)
        along = b - a
        gap = along.length
        side = along / gap
        out = Vector((1, 0, 0)).cross(side)  # across the pair
        half = math.pi * radius
        turn %= 2 * (gap + half)
        if turn < gap:
            return a + side * turn - out * radius
        turn -= gap
        if turn < half:
            angle = turn / radius
            return b + (-out * math.cos(angle) + side * math.sin(angle)) * radius
        turn -= half
        if turn < gap:
            return b - side * turn + out * radius
        angle = (turn - gap) / radius
        return a + (out * math.cos(angle) - side * math.sin(angle)) * radius

    def length(x):
        return 2 * ((two.centre(x) - one.centre(x)).length + math.pi * radius)

    mesh = bmesh.new()
    count = around * 3
    rings = []
    for i in range(steps + 1):
        x = x0 + (x1 - x0) * i / steps
        rings.append([mesh.verts.new(place(x, length(x) * k / count)) for k in range(count)])
    for first, second in zip(rings, rings[1:]):
        for k in range(count):
            mesh.faces.new((first[k], first[(k + 1) % count], second[(k + 1) % count], second[k]))
    mesh_object(mesh, "pairshield", graphene_skin())

    cell = length(x0) / around
    hexagons = cell / math.sqrt(3)
    lattice = material("lattice", (0.17, 0.19, 0.22, 1), 0.3, 0.55)
    paths = []
    for row in range(int((min(x1, 1.6) - x0) / (hexagons * 1.5)) + 1):
        x = x0 + row * hexagons * 1.5
        for c in range(around):
            turn = (c + row % 2 / 2) * cell
            corners = [(x - hexagons, turn - cell / 2), (x, turn - cell / 2), (x + hexagons / 2, turn), (x, turn + cell / 2)]
            for (xa, ta), (xb, tb) in zip(corners, corners[1:]):
                if min(xa, xb) >= x0 - 1e-6:
                    paths.append([place(xa + (xb - xa) * i / 4, ta + (tb - ta) * i / 4) for i in range(5)])
    # Lifted just off the oval, so the lines are not half sunk into it.
    strands(paths, radius * 0.014, lattice, 2)


def graphene_skin():
    return material("graphene", (0.028, 0.031, 0.037, 1), 0.2, 0.68)


def power_only():
    jacket(wrap=False, shield=False)
    shell(1.2, 2.2, 0.82, 0.55, material("filler", "#C9C9C2", 0.0, 0.7, 0.8, 30), 0.02)
    insulated(Wire(*ring(95, 0.36), -1.1, 0.14), "#E5484D", 0.27)
    insulated(Wire(*ring(258, 0.36), -0.75, 0.14), "#22252A", 0.27)
    insulated(Wire(*ring(0, 0.3), -1.5, 0.14), "#D98A0B", 0.13)


def pair_twisted():
    twisted(Wire(0, 0, -1.8, 0.0, start=6.0), ("#0062CC", "#4D9BF0"), 0.24, 0.45, 2.9, 1.0)


def pair_shielded():
    shell(1.55, 9, 0.66, 0.55, material("jacket", "#2B2E34", 0.0, 0.42, 0.16, 38), 0.04)
    braid(0.85, 2.0, 0.52, 0.0125, tin(), 12, 5, 1.6)
    strands([Wire(0, 0, 0).path(2.4, 0.45)], 0.47, material("pairfoil", (0.72, 0.74, 0.77, 1), 1.0, 0.34, 0.3, 30), 10)
    twisted(Wire(0, 0, -1.75, 0.0, start=0.5), ("#0E7C66", "#2FAE8F"), 0.22, 0.42, 2.4, 0.9)


def pair_coax():
    coax(Wire(0.05, 0.38, -1.45, 0.02, start=7.0), "#0E7C66", 0.33)
    coax(Wire(-0.05, -0.38, -0.95, 0.02, start=7.0), "#2FAE8F", 0.33)


def block(x0, x1, y0, y1, z0, z1, skin, bevel=0.02):
    """A box with soft edges."""
    mesh = bmesh.new()
    bmesh.ops.create_cube(mesh, size=1)
    for v in mesh.verts:
        v.co = Vector((x0 + (v.co.x + 0.5) * (x1 - x0), y0 + (v.co.y + 0.5) * (y1 - y0), z0 + (v.co.z + 0.5) * (z1 - z0)))
    data = bpy.data.meshes.new("block")
    mesh.to_mesh(data)
    mesh.free()
    data.materials.append(skin)
    made = bpy.data.objects.new("block", data)
    bpy.context.collection.objects.link(made)
    if bevel:
        soften = made.modifiers.new("bevel", "BEVEL")
        soften.width = min(bevel, 0.45 * min(x1 - x0, y1 - y0, z1 - z0))
        soften.segments = 5
    return made


def nose(x0, x1, width, height, wall, skin):
    """The metal shell of a USB-C plug: a seamless oblong tube."""
    def outline(w, h, steps=24):
        r, flat = h / 2, (w - h) / 2
        points = [(flat + r * math.cos(a), r * math.sin(a)) for a in (-math.pi / 2 + math.pi * i / steps for i in range(steps + 1))]
        return points + [(-y, -z) for y, z in points]

    mesh = bmesh.new()
    rings = []
    for x, w, h in ((x0, width - wall, height - wall), (x0, width, height), (x1, width, height), (x1, width - wall * 2, height - wall * 2)):
        rings.append([mesh.verts.new((x, y, z)) for y, z in outline(w, h)])
    n = len(rings[0])
    for i in range(4):
        first, second = rings[i], rings[(i + 1) % 4]
        for a in range(n):
            mesh.faces.new((first[a], first[(a + 1) % n], second[(a + 1) % n], second[a]))
    bmesh.ops.recalc_face_normals(mesh, faces=mesh.faces)
    data = bpy.data.meshes.new("nose")
    mesh.to_mesh(data)
    mesh.free()
    data.materials.append(skin)
    for face in data.polygons:
        face.use_smooth = True
    data.set_sharp_from_angle(angle=math.radians(40))
    made = bpy.data.objects.new("nose", data)
    bpy.context.collection.objects.link(made)


def gold():
    return material("gold", (0.95, 0.66, 0.24, 1), 1.0, 0.26)


def chip(x, side):
    """The e-marker: a small black package with its legs on all four sides. No markings."""
    half = side / 2
    block(x - half, x + half, -half, half, 0.035, 0.14, material("chip", "#17181C", 0.0, 0.32, 0.05, 140), 0.012)
    count = 6
    for k in range(count):
        at = -half * 0.72 + k * side * 0.72 / (count - 1)
        leg = side * 0.034
        for edge in (-1, 1):
            block(x + at - leg, x + at + leg, edge * half - 0.01 + edge * 0.02, edge * half + 0.01 + edge * 0.045, 0.02, 0.05, tin(), 0.006)
            block(x + edge * half - 0.01 + edge * 0.02, x + edge * half + 0.01 + edge * 0.045, at - leg, at + leg, 0.02, 0.05, tin(), 0.006)
    strands([[Vector((x - half * 0.6, half * 0.6, 0.139)), Vector((x - half * 0.6, half * 0.6, 0.142))]], side * 0.045, material("dot", "#8C9096", 0.0, 0.5), 6)


def mesh_object(mesh, name, skin, sharp=35):
    bmesh.ops.recalc_face_normals(mesh, faces=mesh.faces)
    data = bpy.data.meshes.new(name)
    mesh.to_mesh(data)
    mesh.free()
    data.materials.append(skin)
    for face in data.polygons:
        face.use_smooth = True
    data.set_sharp_from_angle(angle=math.radians(sharp))
    made = bpy.data.objects.new(name, data)
    bpy.context.collection.objects.link(made)
    return made


def loft(stations, skin, name="loft", segments=96):
    """A solid moulded along x: each station is (x, half width, half height, squareness), its section a superellipse."""
    mesh = bmesh.new()
    rings = []
    for x, w, h, n in stations:
        ring_points = []
        for i in range(segments):
            angle = TAU * i / segments
            c, d = math.cos(angle), math.sin(angle)
            ring_points.append(mesh.verts.new((x, w * math.copysign(abs(c) ** (2 / n), c), h * math.copysign(abs(d) ** (2 / n), d))))
        rings.append(ring_points)
    for first, second in zip(rings, rings[1:]):
        for i in range(segments):
            mesh.faces.new((first[i], first[(i + 1) % segments], second[(i + 1) % segments], second[i]))
    mesh.faces.new(list(reversed(rings[0])))
    mesh.faces.new(rings[-1])
    return mesh_object(mesh, name, skin)


def rounded(x0, x1, w, h, n, soft=0.07):
    """Stations of a body from x0 to x1 whose two ends are rounded off."""
    edge = [(0.0, 1 - soft / w), (0.15, 1 - soft * 0.45 / w), (0.45, 1 - soft * 0.13 / w), (1.0, 1.0)]
    front = [(x0 + soft * t, w * k, h * (1 - (1 - k) * w / h), n) for t, k in edge]
    back = [(x1 - soft * t, w * k, h * (1 - (1 - k) * w / h), n) for t, k in reversed(edge)]
    return front + back


# The contacts a full-featured plug has, 12 on one side and 10 on the other (USB Type-C spec: no B6 and B7).
PLUG_A = tuple(range(1, 13))
PLUG_B = tuple(n for n in PLUG_A if n not in (6, 7))
# A USB 2.0 plug needs only 7 and 5 of them (Table 3-11).
USB2_A = (1, 4, 5, 6, 7, 9, 12)
USB2_B = (1, 4, 5, 9, 12)


def usb_c(metal, dark, full):
    """The metal end of a USB-C plug, as it really looks: a slim seamless oval with rounded ends and no holes."""
    nose(-1.82, -0.98, 0.96, 0.34, 0.035, metal)
    # The lip at the tip is rounded, and the end never has square latch holes (those belong to USB-A).
    lip = []
    w, h = 0.96 - 0.035, 0.34 - 0.035
    r, flat = h / 2, (w - h) / 2
    for i in range(49):
        a = -math.pi / 2 + math.pi * i / 48
        lip.append(Vector((-1.82, flat + r * math.cos(a), r * math.sin(a))))
    lip += [Vector((p.x, -p.y, -p.z)) for p in lip]
    strands([lip + lip[:1]], 0.021, metal, 6)
    block(-1.06, -0.98, -0.3, 0.3, -0.12, 0.12, dark, 0.05)  # the back of the mouth
    for level, contacts in ((1, PLUG_A if full else USB2_A), (-1, PLUG_B if full else USB2_B)):
        for n in contacts:
            y = level * (-0.275 + (n - 1) * 0.05)  # B1 sits under A12, so the B side counts the other way
            block(-1.78, -1.1, y - 0.012, y + 0.012, level * 0.128 - 0.007, level * 0.128 + 0.007, gold(), 0.003)


def clear():
    """Clear plastic: nearly all see-through face on, more of the studio reflected where it turns away."""
    found = bpy.data.materials.get("clear")
    if found:
        return found
    made = bpy.data.materials.new("clear")
    made.use_nodes = True
    nodes, links = made.node_tree.nodes, made.node_tree.links
    nodes.remove(nodes["Principled BSDF"])
    through, shine, mix = nodes.new("ShaderNodeBsdfTransparent"), nodes.new("ShaderNodeBsdfPrincipled"), nodes.new("ShaderNodeMixShader")
    shine.inputs["Base Color"].default_value = linear("#C9D6E4")
    shine.inputs["Roughness"].default_value = 0.06
    facing, curve = nodes.new("ShaderNodeLayerWeight"), nodes.new("ShaderNodeMapRange")
    facing.inputs["Blend"].default_value = 0.35
    curve.inputs["From Min"].default_value, curve.inputs["From Max"].default_value = 0.05, 1.0
    curve.inputs["To Min"].default_value, curve.inputs["To Max"].default_value = 0.025, 0.65
    links.new(facing.outputs["Facing"], curve.inputs["Value"])
    links.new(curve.outputs["Result"], mix.inputs["Fac"])
    links.new(through.outputs["BSDF"], mix.inputs[1])
    links.new(shine.outputs["BSDF"], mix.inputs[2])
    links.new(mix.outputs["Shader"], nodes["Material Output"].inputs["Surface"])
    return made


def aluminium():
    return material("aluminium", "#9AA1AB", 0.9, 0.3, 0.01, 300)


# What a full-featured micro coax cable brings into a plug head, on each side of the board, from -y to +y, split as
# the USB Type-C spec's paddle card is (Figure 3-21): two fast pairs a side, as two coax each; CC, D+, D- and SBU1 on
# top; VCONN and SBU2 underneath. The plug bridges its power and ground contacts, so one wire of each is enough. CC and
# VCONN have one colour; VCONN is there only when it runs through.
FAST_COAX = ("#0E7C66", "#2FAE8F")
SIDEBAND = "#8E4EC6"
VCONN = SETUP_WIRE


def head_wires(vconn, full):
    """(top, bottom): each wire as (colour, is coax). Not full: a USB 2.0 cable, which may go without a chip."""
    if not full:
        singles = (POWER_WIRE, SETUP_WIRE, DATA_WIRES[0], DATA_WIRES[1])
        return [(c, False) for c in singles], [(GROUND_WIRE, False)]
    pair = [(colour, True) for colour in FAST_COAX]
    top = pair + [(c, False) for c in (POWER_WIRE, SETUP_WIRE, DATA_WIRES[0], DATA_WIRES[1], SIDEBAND)] + pair
    bottom = pair + [(c, False) for c in ((SIDEBAND, VCONN, GROUND_WIRE) if vconn else (SIDEBAND, GROUND_WIRE))] + pair
    return top, bottom


def pad_y(k, pads):
    return -0.44 + k * 0.88 / (pads - 1) if pads > 1 else 0.0


# The board's middle: what is drawn for its top side is mirrored through here for the underside.
BOARD_MID = -0.03


def under(point):
    return Vector((point.x, point.y, 2 * BOARD_MID - point.z))


def board_of_parts(marked, pads, under_pads):
    """The small board inside the head, its solder pads, the e-marker and the parts around it."""
    board = material("board", "#0C4F36", 0.0, 0.3, 0.02, 200, 0.4)
    trace = material("trace", "#1C7A55", 0.35, 0.32)
    block(-0.96, 1.3, -0.52, 0.52, -0.075, 0.015, board, 0.012)
    for k in range(under_pads):
        y = pad_y(k, under_pads)
        block(1.02, 1.26, y - 0.022, y + 0.022, 2 * BOARD_MID - 0.03, 2 * BOARD_MID - 0.012, gold(), 0.004)
    for k in range(pads):
        y = pad_y(k, pads)
        block(1.02, 1.26, y - 0.022, y + 0.022, 0.012, 0.03, gold(), 0.004)
        strands([[Vector((1.03, y, 0.016)), Vector((0.86, y, 0.016)), Vector((0.74, y * 0.62, 0.016)), Vector((0.36, y * 0.62, 0.016))]], 0.008, trace, 2)
    for k in range(9):
        y = -0.4 + k * 0.1
        strands([[Vector((-0.92, y, 0.016)), Vector((-0.66, y, 0.016)), Vector((-0.52, y * 0.55, 0.016)), Vector((-0.22, y * 0.55, 0.016))]], 0.007, trace, 2)
        block(-0.93, -0.83, y - 0.028, y + 0.028, 0.012, 0.028, gold(), 0.004)
    if marked:
        chip(0.08, 0.5)
    else:
        for k in range(6):
            block(-0.06, 0.22, -0.15 + k * 0.06, -0.122 + k * 0.06, 0.012, 0.022, gold(), 0.003)
    for x, y in ((-0.68, -0.37), (-0.68, 0.34), (-0.7, -0.01), (-0.36, 0.42), (0.5, -0.42), (0.5, 0.41), (0.82, -0.4), (0.82, 0.4)):
        block(x - 0.062, x + 0.062, y - 0.034, y + 0.034, 0.015, 0.068, material("part", "#7A5C3C", 0.0, 0.35), 0.01)
        for end in (-1, 1):
            block(x + end * 0.062 - 0.018, x + end * 0.062 + 0.018, y - 0.038, y + 0.038, 0.013, 0.073, tin(), 0.01)


def plug(marked, vconn=False, full=True):
    """A see-through USB-C plug head: the slim metal end at -x, the board under clear plastic, the cable's wires on it."""
    metal = material("shellmetal", (0.72, 0.73, 0.75, 1), 1.0, 0.2, 0.012, 300)
    usb_c(metal, material("inner", "#101115", 0.0, 0.5), full)
    loft(rounded(-1.06, -0.94, 0.58, 0.26, 2.8, 0.03), aluminium(), "seat")
    loft(rounded(-0.98, 2.3, 0.7, 0.37, 4.4, 0.14), clear(), "body")
    top, bottom = head_wires(vconn, full)
    board_of_parts(marked, len(top), len(bottom))
    # The underside's wires leave the collar lower and wider, so they are seen going in under the board.
    for wires, side, spread, low, high in ((top, lambda point: point, 0.42, 0.02, 0.1), (bottom, under, 0.6, 0.15, 0.22)):
        for k, (colour, is_coax) in enumerate(wires):
            y = pad_y(k, len(wires))
            lead = head_lead(y, y * spread, high if k % 2 else low, side)  # two layers where they leave the collar
            strands([[side(Vector((1.07, y, 0.034))), lead.centre(1.16)]], 0.014, tin(), 4)
            if is_coax:
                coax(lead, colour, 0.034, short=0.5)
            else:
                strands([lead.path(2.34, 1.34)], 0.027, plastic(colour), 8)
                strands([lead.path(1.34, 1.14)], 0.012, copper(), 4)


def head_lead(pad, out, lift, side):
    """One wire inside a head: from its pad at pad across the board to the collar at out, lift high there."""
    wire = Wire(0, 0, 1.14, start=2.34)

    def centre(x):
        t = min(1.0, max(0.0, (x - 1.16) / 0.86))
        t = t * t * (3 - 2 * t)
        rise = math.sin(min(1.0, max(0.0, (x - 1.14) / 0.5)) * math.pi / 2)
        return side(Vector((x, pad + (out - pad) * t, 0.045 + 0.04 * rise * (1 - t) + (lift - 0.045) * t)))

    wire.centre = centre
    return wire


def silicone(name="silicone"):
    """The soft, smooth jacket of the e-marker pictures."""
    made = material(name, "#262A31", 0.0, 0.54, 0.05, 320)
    made.node_tree.nodes["Principled BSDF"].inputs["Sheen Weight"].default_value = 0.3
    return made


def bezier(a, b, c, d, step):
    count = max(8, int(((b - a).length + (c - b).length + (d - c).length) / step))
    t = np.linspace(0, 1, count)[:, None]
    a, b, c, d = (np.array(v) for v in (a, b, c, d))
    return (1 - t) ** 3 * a + 3 * (1 - t) ** 2 * t * b + 3 * (1 - t) * t ** 2 * c + t ** 3 * d


def settled(first, first_way, last, last_way, radius, coil=3.5, turns=3, step=0.08):
    """A cable coiled loosely on a table, from one plug to the other.

    Seen from above it is one flowing line: the whole of it is smoothed along its length, so no bend starts
    suddenly. In height it rests on whatever is under it, the later turns on the earlier ones. first and last are
    where it leaves the plugs, and the ways it leaves them in (and arrives at) them.
    """
    way = Vector((1.0, 0.0, 0.0))
    around = []
    for s in np.linspace(0, turns, int(TAU * coil * turns / step)):
        a = TAU * s
        inside = min(1.0, s * 1.5, (turns - s) * 1.5)
        r = coil + inside * (0.4 * math.sin(a * 0.41 + 0.7) + 0.14 * math.sin(a * 1.6))
        around.append(Vector((r * math.sin(a) + inside * 0.45 * math.sin(a * 0.29 + 2),
                              -r * math.cos(a) + inside * 0.35 * math.sin(a * 0.53), 0)))
    first, last = Vector((first[0], first[1], 0)), Vector((last[0], last[1], 0))
    lead_in = bezier(first, first + first_way * 2.8, around[0] - way * 2.8, around[0], step)
    lead_out = bezier(around[-1], around[-1] + way * 2.8, last - last_way * 2.8, last, step)
    points = np.concatenate([lead_in[:-1], np.array(around), lead_out[1:]])[:, :2]
    along = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(points, axis=0), axis=1))])
    at = np.arange(0, along[-1], step)
    points = np.column_stack([np.interp(at, along, points[:, k]) for k in range(2)])

    def smoothed(values, sigma):
        reach = int(3 * sigma / step)
        kernel = np.exp(-0.5 * (np.arange(-reach, reach + 1) * step / sigma) ** 2)
        # Mirrored through the end points, so the ends stay where they are and keep their direction.
        padded = np.concatenate([2 * values[0] - values[reach:0:-1], values, 2 * values[-1] - values[-2:-reach - 2:-1]])
        return np.convolve(padded, kernel / kernel.sum(), "valid")

    points = np.column_stack([smoothed(points[:, k], 0.75) for k in range(2)])
    count = len(points)
    gap = np.linalg.norm(points[:, None, :] - points[None, :, :], axis=2)
    under = np.sqrt(np.clip((2 * radius) ** 2 - gap ** 2, 0, None))
    earlier = np.tri(count, count, -int(2 * radius * 2.5 / step), dtype=bool) & (gap < 2 * radius)
    height = np.full(count, radius)
    for _ in range(60):
        needed = np.where(earlier, height[None, :] + under, radius).max(axis=1)
        height = np.maximum(needed, smoothed(height, 0.45))
    return [Vector((x, y, z)) for (x, y), z in zip(points, height)]


def fading(skin, start, end, along=(1, 0, 0)):
    """Makes a material dissolve between start and end, measured along a direction, so a cable can go on without an end."""
    nodes, links = skin.node_tree.nodes, skin.node_tree.links
    place, dot, curve = nodes.new("ShaderNodeNewGeometry"), nodes.new("ShaderNodeVectorMath"), nodes.new("ShaderNodeMapRange")
    dot.operation = "DOT_PRODUCT"
    dot.inputs[1].default_value = along
    curve.interpolation_type = "SMOOTHERSTEP"
    curve.inputs["From Min"].default_value, curve.inputs["From Max"].default_value = start, end
    curve.inputs["To Min"].default_value, curve.inputs["To Max"].default_value = 1.0, 0.0
    links.new(place.outputs["Position"], dot.inputs[0])
    links.new(dot.outputs["Value"], curve.inputs["Value"])
    links.new(curve.outputs["Result"], nodes["Principled BSDF"].inputs["Alpha"])
    return skin


CABLE = 0.27  # the jacket's radius beside the plug head
INTO_RELIEF = 0.7  # how far the cable reaches back into the strain relief


def emarker():
    """One plug in close-up, the e-marker on its board, its cable flowing away in one wide bend."""
    plug(True)
    start = relief(CABLE)
    lead = Vector((start, 0, 0))
    bend = bezier(lead, lead + Vector((3.4, 0, 0)), Vector((start + 4.2, 1.6, 0)), Vector((start + 7.4, 1.3, 0)), 0.08)
    on = bezier(Vector((start + 7.4, 1.3, 0)), Vector((start + 9.0, 1.15, 0)), Vector((start + 10.0, 0.3, 0)), Vector((start + 11.6, 0.0, 0)), 0.08)
    path = [lead - Vector((INTO_RELIEF, 0, 0))] + [Vector(v) for v in np.concatenate([bend, on[1:]])]
    strands([path], CABLE, fading(silicone("tail"), start + 2.8, start + 6.2), 12)


def relief(radius):
    """The collar and the short ribbed strain relief where the cable leaves the head; returns where the cable starts."""
    loft(rounded(2.28, 2.46, radius * 1.45, radius * 1.3, 2.4, 0.04), aluminium(), "collar")
    stations = []
    for k in range(121):
        t = k / 120
        rib = 0.02 * max(0.0, math.sin(t * TAU * 10)) ** 0.6 * (1 - t)
        r = radius * (1.32 - 0.29 * t) + rib  # ends just outside the cable, so the two never flicker
        stations.append((2.44 + 1.6 * t, r, r, 2.0))
    loft(stations, material("boot", "#1B1E24", 0.0, 0.5), "relief")
    return 4.0


def through_reliefs(first, first_way, last, last_way, radius):
    """The coiled cable between two plugs, centred in both strain reliefs: straight through them and a little past,
    then coming down to rest on the table. first and last are where the reliefs end, the ways point out of them."""
    inner, outer = first + first_way * 0.5, last + last_way * 0.5
    path = settled(inner, first_way, outer, -last_way, radius)
    along = np.concatenate([[0], np.cumsum([(b - a).length for a, b in zip(path, path[1:])])])
    for k, point in enumerate(path):
        for reached, end in ((along[k], first), (along[-1] - along[k], last)):
            t = min(1.0, reached / 2.2)
            point.z = max(point.z, end.z + (radius - end.z) * t * t * (3 - 2 * t))
    return [first - first_way * INTO_RELIEF] + path + [last - last_way * INTO_RELIEF]


def setup(left, right, through):
    """A whole cable coiled on a table: which plug has a chip, and whether the chip's power wire runs through.

    The jacket is whole. A cable whose VCONN wire runs through brings one more wire into each head. A full-featured cable
    always has a chip, so the one without is a USB 2.0 cable.
    """
    radius = CABLE
    ends = []
    # Where each plug's cable comes out, and the way the plug points (metal end first), as they lie on the table.
    for marked, out, points in ((left, (-4.3, -4.6), (-0.93, -0.36)), (right, (4.6, -4.9), (0.62, -0.78))):
        before = set(bpy.data.objects)
        plug(marked, through is True, left or right)  # VCONN reaches the head only if it runs through
        start = relief(radius)
        away = Vector((-points[0], -points[1], 0)).normalized()  # from the metal end towards the cable
        turn = Matrix.Rotation(math.atan2(away.y, away.x), 4, "Z")
        exit_at = Vector((out[0], out[1], 0.38))
        place = Matrix.Translation(exit_at) @ turn @ Matrix.Translation((-start, 0, 0))
        for made in set(bpy.data.objects) - before:
            made.matrix_world = place @ made.matrix_world
        ends.append((exit_at, away))

    (first, first_way), (last, away) = ends
    path = through_reliefs(first, first_way, last, away, radius)
    strands([path], radius, silicone(), 12)

    bpy.ops.mesh.primitive_plane_add(size=80)
    bpy.context.object.is_shadow_catcher = True  # the table: only the shadows the cable and plugs throw on it


PLUG_VIEW = (-0.5, -0.56, 0.66)
TOP_VIEW = (0.0, -0.64, 0.77)
SETUPS = {
    "plug-plain": lambda: setup(False, False, None),
    "plug-one": lambda: setup(True, False, True),
    "plug-each": lambda: setup(True, True, False),
    "plug-two": lambda: setup(True, True, True),
}


# name: what builds it, the picture's size, what the camera looks at and how much of the model fills the width.
PICTURES = {
    "power-only": (power_only, (1000, 640), (0.35, 0, 0.28), 5.6),
    "usb2": (usb2, (1000, 640), (0.35, 0, 0.28), 5.6),
    "full-featured": (full_featured, (1000, 640), (0.35, 0, 0.28), 5.6),
    "full-coax": (full_coax, (1000, 640), (0.35, 0, 0.28), 5.8),
    "graphene": (lambda: full_coax(True), (1000, 640), (0.35, 0, 0.28), 5.8),
    "twisted": (pair_twisted, (420, 252), (-0.3, 0, 0), 4.3),
    "shielded": (pair_shielded, (420, 252), (0.0, 0, 0), 4.6),
    "micro-coax": (pair_coax, (420, 252), (0.0, 0, 0), 4.2),
    "emarker": (emarker, (1200, 800), (2.6, 0.7, 0.2), 11.4),
    "plug-plain": (SETUPS["plug-plain"], (1400, 1000), (-0.1, -2.5, 0.2), 22.2),
    "plug-one": (SETUPS["plug-one"], (1400, 1000), (-0.1, -2.5, 0.2), 22.2),
    "plug-each": (SETUPS["plug-each"], (1400, 1000), (-0.1, -2.5, 0.2), 22.2),
    "plug-two": (SETUPS["plug-two"], (1400, 1000), (-0.1, -2.5, 0.2), 22.2),
}


def light(name, place, power, size, colour=(1, 1, 1)):
    data = bpy.data.lights.new(name, "AREA")
    data.energy, data.size, data.color = power, size, colour
    made = bpy.data.objects.new(name, data)
    made.location = place
    made.rotation_euler = (-Vector(place)).to_track_quat("-Z", "Y").to_euler()
    bpy.context.collection.objects.link(made)


def render(name, draft):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    build, size, aim, width = PICTURES[name]
    build()
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 24 if draft else 160
    scene.cycles.use_denoising = True
    scene.cycles.max_bounces = 6
    scene.cycles.transparent_max_bounces = 96
    scene.render.film_transparent = True
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.look = "AgX - Medium High Contrast"
    scene.view_settings.exposure = 0.25
    scale = 0.6 if draft else 1.0
    scene.render.resolution_x, scene.render.resolution_y = int(size[0] * scale), int(size[1] * scale)

    # A studio: a soft grey room, a large key light from above the cut end, a rim from behind.
    world = bpy.data.worlds.new("world")
    scene.world = world
    world.use_nodes = True
    back = world.node_tree.nodes["Background"]
    back.inputs["Color"].default_value = (0.55, 0.57, 0.6, 1)
    back.inputs["Strength"].default_value = 0.42
    light("key", (-4, -3, 5), 300, 2.2, (1, 0.96, 0.91))
    light("fill", (-5, -4, -1.5), 90, 4)
    light("rim", (3, 3.5, 3.5), 300, 1.5, (0.86, 0.91, 1))
    light("strip", (1.5, -2.5, 3.5), 110, 0.6)
    if name in SETUPS:  # a wider, softer studio for the larger table-top scene
        for made in [o for o in scene.collection.objects if o.type == "LIGHT"]:
            made.location *= 2.4
            made.data.size *= 2.6
            made.data.energy *= 5.0

    camera = bpy.data.cameras.new("camera")
    camera.lens = 100
    eye = bpy.data.objects.new("camera", camera)
    scene.collection.objects.link(eye)
    scene.camera = eye
    target = Vector(aim)
    towards = Vector(TOP_VIEW if name in SETUPS else PLUG_VIEW if name == "emarker" else (-0.66, -0.68, 0.33)).normalized()  # seen from the cut end, a little from above
    distance = width * camera.lens / camera.sensor_width
    facing = towards.to_track_quat("Z", "Y").to_matrix().to_4x4()
    roll = Matrix.Rotation(math.radians(0 if name in SETUPS else -8 if name == "emarker" else -10), 4, "Z")
    eye.matrix_world = Matrix.Translation(target + towards * distance) @ facing @ roll
    camera.dof.use_dof = False

    OUT.mkdir(parents=True, exist_ok=True)
    path = (OUT / f"{name}.render.png").resolve()
    scene.render.filepath = str(path)
    bpy.ops.render.render(write_still=True)
    bpy.context.view_layer.update()
    pixels = []
    for x in (1.5, 4.0):
        seen = world_to_camera_view(scene, eye, Vector((x, 0, 0)))
        pixels.append((seen.x * scene.render.resolution_x, (1 - seen.y) * scene.render.resolution_y))
    if name in SETUPS or name == "emarker":
        save(path, trimmed(soft_edges(np.array(Image.open(path).convert("RGBA"))) if name in SETUPS else np.array(Image.open(path).convert("RGBA")), margin=20))
    else:
        fade(path, *pixels, feather=0.5)


def fade(path, near, far, feather=0.5):
    """The cable goes on: it dissolves along its own length, so no edge of the fade or of the picture can be seen.

    near and far are two points on the cable's axis as the camera sees them, in pixels. Saved as WebP, to stay small.
    """
    picture = np.array(Image.open(path).convert("RGBA"))
    alpha = picture[..., 3].astype(float)
    h, w = alpha.shape
    axis = np.array(far) - np.array(near)
    axis /= np.linalg.norm(axis)
    ys, xs = np.mgrid[0:h, 0:w]
    along = (xs - near[0]) * axis[0] + (ys - near[1]) * axis[1]
    border = np.zeros_like(alpha, dtype=bool)
    border[:6, :] = border[:, -6:] = True
    # Gone before the cable first reaches the top or the right edge; the fade is feather picture widths long.
    gone = along[border & (alpha > 8)].min()
    start = max(0.0, gone - feather * w)
    t = np.clip((along - start) / (gone - start), 0, 1)
    picture[..., 3] = np.round(alpha * (1 - t * t * t * (t * (6 * t - 15) + 10))).astype(np.uint8)
    save(path, picture)


def trimmed(picture, margin=20):
    """Without the empty rows above and below."""
    rows = np.where((picture[..., 3] > 8).any(axis=1))[0]
    return picture[max(0, rows[0] - margin):rows[-1] + margin + 1]


def soft_edges(picture, reach=70):
    """The table's faint shadow dies away before the picture's edge, so no edge of the picture can be seen."""
    h, w = picture.shape[:2]
    ys, xs = np.mgrid[0:h, 0:w]
    t = np.clip(np.minimum(np.minimum(xs, w - 1 - xs), np.minimum(ys, h - 1 - ys)) / reach, 0, 1)
    keep = np.maximum(t * t * (3 - 2 * t), (picture[..., 3] > 200) * 1.0)
    picture[..., 3] = np.round(picture[..., 3] * keep).astype(np.uint8)
    return picture


def save(path, picture):
    for name, strip in (("top", picture[0]), ("left", picture[:, 0]), ("right", picture[:, -1]), ("bottom", picture[-1])):
        if strip[..., 3].max() > 8:
            (print if "--draft" in sys.argv else sys.exit)(f"{path.name}: the cable is cut off at the {name} edge")
    Image.fromarray(picture).save(path.with_name(path.name.replace(".render.png", ".webp")), quality=88, alpha_quality=100, method=6)
    path.unlink()


def main():
    args = sys.argv[1:]
    only = args[args.index("--only") + 1].split(",") if "--only" in args else list(PICTURES)
    for name in only:
        render(name, "--draft" in args)
        print("done", name)


if __name__ == "__main__":
    main()
