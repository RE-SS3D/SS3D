"""Builds the rough steel wall damage pieces and exports them for Unity.

    blender -b --factory-startup --python Tools/build_steel_damage_pieces.py -- <out.fbx>

A piece lies on a flat wall face: u runs along the wall, v up, `out` away from it, with the origin at the middle of the
face. Each covers the face from near the foot to near the top, so a hit wall reads as damaged all over. It is built at
three widths, one for each width of face in the wall kit, and the game picks by face width. Colours come
from the grey row of Palette05, one swatch per face, like the rest of the station art. Sizes are metres. Stand-in art:
hand-made pieces can replace these meshes.
"""
import math
import random
import sys

import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

# Half the width of each build: the 1 m faces, the 0.6 m ones of corners and ends, and the 0.4 m angled ones.
WIDE, MEDIUM, NARROW = 0.46, 0.285, 0.19
# Palette05 grey row (top row of the 16x16 texture), by column.
BLACK, SHADE, WALL, LIGHT, BARE, BRIGHT = 0, 2, 3, 4, 5, 6


def uv_of(swatch):
    return ((swatch + 0.5) / 16, 1 - 0.5 / 16)


class Piece:
    def __init__(self):
        self.faces = []  # (points as (u, v, out), swatch)

    def face(self, points, swatch, back=False):
        """Winds the face to look away from the wall (or into it, for the underside of a flap)."""
        a, b, c = (Vector(p) for p in points[:3])
        facing = (b - a).cross(c - a)
        # In (u, v, out) space a face wound towards +out has a positive third component.
        if (facing.z < 0) != back:
            points = list(reversed(points))
        self.faces.append((points, swatch))

    def surface(self):
        """Height of the piece at (u, v), so later details can sit on it."""
        verts, polys = [], []
        for points, _ in self.faces:
            polys.append(range(len(verts), len(verts) + len(points)))
            verts.extend(Vector(p) for p in points)
        tree = BVHTree.FromPolygons(verts, [list(p) for p in polys])

        def height(u, v):
            hit = tree.ray_cast(Vector((u, v, 1)), Vector((0, 0, -1)))[0]
            return hit.z if hit else 0.0

        return height

    def mesh(self, name):
        verts, polys, swatches = [], [], []
        for points, swatch in self.faces:
            polys.append(list(range(len(verts), len(verts) + len(points))))
            # Blender is Z up and the export turns -Y into Unity's +Z (away from the wall).
            verts.extend((u, -out, v) for u, v, out in points)
            swatches.append(swatch)
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(verts, [], polys)
        layer = mesh.uv_layers.new(name="UVMap")
        for polygon, swatch in zip(mesh.polygons, swatches):
            for loop in polygon.loop_indices:
                layer.data[loop].uv = uv_of(swatch)
        mesh.update()
        return mesh


def tone(angle, inward):
    """A slope facing up is painted a step lighter, one facing down a step darker."""
    up = math.sin(angle) * (-1 if inward else 1)
    return LIGHT if up > 0.45 else SHADE if up < -0.45 else WALL


def dent(piece, rng, centre_u, centre_v, radius_u, radius_v, lip):
    """A faceted crater: flush edge, an uneven raised lip, then facets falling to an off-centre low point."""
    count = 9
    angles = [(i + rng.uniform(-0.3, 0.3)) * math.tau / count for i in range(count)]
    reach = [rng.uniform(0.82, 1.0) for _ in range(count)]

    def ring(scale, out, spread):
        return [(centre_u + math.cos(a) * radius_u * r * scale, centre_v + math.sin(a) * radius_v * r * scale,
                 out * rng.uniform(1 - spread, 1 + spread)) for a, r in zip(angles, reach)]

    edge = ring(1.0, 0.001, 0)
    crest = ring(0.8, lip, 0.45)
    floor = ring(0.46, lip * 0.25, 0.3)
    centre = (centre_u - radius_u * 0.12, centre_v + radius_v * 0.08, 0.002)
    for i in range(count):
        j = (i + 1) % count
        angle = (angles[i] + angles[j] + (math.tau if j == 0 else 0)) / 2
        for quad_a, quad_b, inward in ((edge, crest, False), (crest, floor, True)):
            swatch = tone(angle, inward)
            piece.face([quad_a[i], quad_a[j], quad_b[j]], swatch)
            piece.face([quad_a[i], quad_b[j], quad_b[i]], swatch)
        piece.face([floor[i], floor[j], centre], tone(angle + rng.uniform(-0.5, 0.5), True))


def sliver(piece, height, start, end, width, swatch, lift=0.0025):
    """A thin pointed strip lying on whatever is under it: a scratch or a hairline crack."""
    start, end = Vector(start), Vector(end)
    side = Vector((-(end - start).y, (end - start).x)).normalized() * width / 2
    steps = max(5, math.ceil((end - start).length / 0.035))
    spine = [start.lerp(end, i / steps) for i in range(steps + 1)]
    for i in range(steps):
        a, b = spine[i], spine[i + 1]
        wa, wb = side * math.sin(math.pi * i / steps), side * math.sin(math.pi * (i + 1) / steps)
        for points in ([a + wa, a - wa, b - wb], [a + wa, b - wb, b + wb]):
            if (points[1] - points[0]).length > 1e-5 and (points[2] - points[0]).length > 1e-5 \
                    and (points[2] - points[1]).length > 1e-5:
                piece.face([(p.x, p.y, height(p.x, p.y) + lift) for p in points], swatch)


def chip(piece, rng, height, centre, radius):
    """A flake of paint gone, showing bare steel."""
    count = 6
    points = []
    for i in range(count):
        angle = i * math.tau / count
        reach = radius * rng.uniform(0.4, 1.0)
        u, v = centre[0] + math.cos(angle) * reach, centre[1] + math.sin(angle) * reach * 0.7
        points.append((u, v, height(u, v) + 0.002))
    middle = (centre[0], centre[1], height(*centre) + 0.002)
    for i in range(count):
        piece.face([points[i], points[(i + 1) % count], middle], BARE)


def gash(piece, rng, height, spine, widths):
    """A jagged black opening along `spine`; returns its middle and two edges for the flaps to hang from."""
    path, half = [], []
    for i in range(len(spine) - 1):
        a, b = Vector(spine[i]), Vector(spine[i + 1])
        normal = Vector((-(b - a).y, (b - a).x)).normalized()
        steps = max(3, math.ceil((b - a).length / 0.045))
        for step in range(steps):
            t = step / steps
            wobble = rng.uniform(-0.016, 0.016) if step else 0
            path.append(a.lerp(b, t) + normal * wobble)
            half.append((widths[i] + (widths[i + 1] - widths[i]) * t) * rng.uniform(0.75, 1.15) / 2)
    path.append(Vector(spine[-1]))
    half.append(widths[-1] / 2)

    left, right = [], []
    for i, point in enumerate(path):
        along = path[min(i + 1, len(path) - 1)] - path[max(i - 1, 0)]
        normal = Vector((-along.y, along.x)).normalized()
        left.append(point + normal * half[i])
        right.append(point - normal * half[i])

    def lifted(p):
        return (p.x, p.y, height(p.x, p.y) + 0.005)

    # Two strips with a middle row, so the opening stays on top of the lips it runs over.
    for i in range(len(path) - 1):
        for a, b in ((left, path), (path, right)):
            piece.face([lifted(a[i]), lifted(b[i]), lifted(b[i + 1])], BLACK)
            piece.face([lifted(a[i]), lifted(b[i + 1]), lifted(a[i + 1])], BLACK)
    return path, left, right


def crease(piece, rng, height, start, end, width, rise):
    """A kinked fold buckled into the plate: a sharp ridge, painted light on one slope and dark on the other."""
    start, end = Vector(start), Vector(end)
    across = Vector((-(end - start).y, (end - start).x)).normalized()
    if across.y < 0:
        across = -across
    steps = max(4, math.ceil((end - start).length / 0.06))
    spine = [start.lerp(end, i / steps) + across * (rng.uniform(-0.022, 0.022) if 0 < i < steps else 0)
             for i in range(steps + 1)]
    rows = []
    for i, point in enumerate(spine):
        t = i / steps
        # Full width along most of its run, pointed only at the ends.
        fade = min(1.0, 0.08 + 3.5 * t, 0.08 + 2 * (1 - t))
        rows.append([(p.x, p.y, height(p.x, p.y) + lift) for p, lift in
                     ((point + across * width * fade / 2, 0.0015), (point, 0.0015 + rise * fade),
                      (point - across * width * fade / 2, 0.0015))])
    for a, b in zip(rows, rows[1:]):
        for first, swatch in ((0, LIGHT), (1, SHADE)):
            piece.face([a[first], a[first + 1], b[first + 1]], swatch)
            piece.face([a[first], b[first + 1], b[first]], swatch)


def flap(piece, height, a, b, tip_uv, tip_out):
    """Torn plate curled out of the gash: painted at the root, bare towards the tip and underneath."""
    base = [(a.x, a.y, height(a.x, a.y) + 0.004), (b.x, b.y, height(b.x, b.y) + 0.004)]
    tip = (tip_uv.x, tip_uv.y, height(tip_uv.x, tip_uv.y) + tip_out)
    middle = tuple((base[0][k] + base[1][k]) / 2 * 0.45 + tip[k] * 0.55 for k in range(3))
    middle = (middle[0], middle[1], middle[2] + tip_out * 0.15)
    for corners, swatch in (([base[0], base[1], middle], LIGHT), ([base[0], middle, tip], BRIGHT),
                            ([base[1], middle, tip], BARE)):
        piece.face(corners, swatch)
        piece.face([(u, v, out - 0.0015) for u, v, out in corners], BRIGHT, back=True)


def scratches(piece, height, at, m, scale):
    """A fan of drag marks beside an impact."""
    u, v = at
    for du, dv, length, rise, width, swatch in ((-0.17, 0.08, 0.14, 0.07, 0.013, BRIGHT), (-0.15, 0.03, 0.09, 0.045, 0.009, BARE),
                                                (0.08, -0.13, 0.13, -0.07, 0.012, BARE), (0.11, -0.09, 0.08, -0.04, 0.007, BRIGHT)):
        start = (u + du * m * scale, v + dv * scale)
        sliver(piece, height, start, (start[0] + length * m * scale, start[1] + rise * scale), width * scale, swatch)


def damaged(seed, mirror, half):
    """Buckled all over: one deep dent, smaller ones above and below, and folds running between them."""
    rng = random.Random(seed)
    piece = Piece()
    m = -1 if mirror else 1
    k = half / WIDE
    # Across the face as a share of its half width, up it in metres.
    at = lambda x, v: (x * half * m, v)
    big = min(0.37, half * 0.93)

    dent(piece, rng, *at(-0.08, -0.1), big, 0.32, 0.052)
    dent(piece, rng, *at(0.36, 0.48), min(0.23, half * 0.6), 0.19, 0.038)
    dent(piece, rng, *at(-0.46, 0.62), min(0.15, half * 0.45), 0.13, 0.028)
    dent(piece, rng, *at(0.3, -0.59), min(0.25, half * 0.65), 0.2, 0.04)
    height = piece.surface()

    for start, end, width, rise in (((-0.95, 0.3), (-0.35, 0.05), 0.07, 0.022), ((0.15, 0.05), (0.97, 0.18), 0.08, 0.026),
                                    ((-0.25, 0.14), (0.25, 0.42), 0.06, 0.02), ((-0.3, -0.3), (-0.92, -0.72), 0.075, 0.024),
                                    ((0.05, -0.32), (0.22, -0.48), 0.06, 0.02), ((0.45, 0.62), (0.85, 0.97), 0.05, 0.016)):
        crease(piece, rng, height, (start[0] * half * m, start[1]), (end[0] * half * m, end[1]), width * 0.65 * max(k, 0.7), rise)
    height = piece.surface()

    scale = max(k, 0.6)
    scratches(piece, height, at(-0.08, -0.1), m, scale * 1.3)
    scratches(piece, height, at(0.2, 0.5), -m, scale)
    for x, v, radius in ((-0.15, -0.08, 0.075), (0.2, -0.2, 0.04), (-0.4, 0.1, 0.028), (0.36, 0.5, 0.045),
                         (0.28, -0.56, 0.05), (-0.5, -0.45, 0.026), (0.1, 0.75, 0.022)):
        chip(piece, rng, height, at(x, v), radius * max(k, 0.65))
    return piece


def cracked(seed, mirror, half):
    """Torn open: a rip running the height of the face with branches to its sides, and a second hole above."""
    rng = random.Random(seed)
    piece = Piece()
    m = -1 if mirror else 1
    k = half / WIDE
    at = lambda x, v: (x * half * m, v)
    wide = max(k, 0.6)

    dent(piece, rng, *at(0.0, -0.08), min(0.41, half * 0.93), 0.39, 0.072)
    dent(piece, rng, *at(0.38, 0.52), min(0.24, half * 0.6), 0.2, 0.046)
    dent(piece, rng, *at(-0.34, -0.59), min(0.25, half * 0.65), 0.2, 0.044)
    height = piece.surface()
    for start, end, rise in (((-0.97, 0.18), (-0.4, 0.04), 0.03), ((0.45, -0.18), (0.97, -0.4), 0.032),
                             ((-0.3, 0.2), (-0.8, 0.7), 0.026), ((0.3, -0.3), (0.65, -0.8), 0.026)):
        crease(piece, rng, height, (start[0] * half * m, start[1]), (end[0] * half * m, end[1]), 0.055 * wide, rise)
    height = piece.surface()

    spine = [at(-0.55, 0.72), at(-0.3, 0.45), at(-0.34, 0.2), at(0.04, -0.04), at(0.06, -0.28), at(0.36, -0.47),
             at(0.46, -0.74)]
    path, left, right = gash(piece, rng, height, spine, [0.003, 0.045 * wide, 0.085 * wide, 0.17 * wide, 0.11 * wide,
                                                         0.055 * wide, 0.003])
    branches = [
        ([spine[3], at(0.38, 0.05), at(0.72, 0.03), at(0.97, 0.12)], [0.085, 0.045, 0.022, 0.001]),
        ([spine[2], at(-0.66, 0.06), at(-0.97, -0.08)], [0.05, 0.026, 0.001]),
        ([spine[4], at(-0.35, -0.42), at(-0.5, -0.68)], [0.065, 0.03, 0.001]),
        ([at(0.18, 0.5), at(0.42, 0.52), at(0.62, 0.42)], [0.002, 0.095, 0.002]),
    ]
    for points, widths in branches:
        gash(piece, rng, height, points, [w * wide for w in widths])

    for start, end in ((spine[0], at(-0.75, 0.85)), (spine[-1], at(0.4, -0.85)), (spine[1], at(0.15, 0.66)),
                       (spine[3], at(-0.5, -0.12)), (spine[5], at(0.85, -0.55)), (at(0.42, 0.52), at(0.3, 0.8)),
                       (at(0.42, 0.52), at(0.9, 0.66)), (at(0.72, 0.03), at(0.8, 0.28)), (at(-0.35, -0.42), at(-0.8, -0.4))):
        sliver(piece, height, start, end, 0.013 * wide, BLACK, lift=0.004)

    # Flaps curled out of the rip, longest where it is widest. Positions are shares of the way down it.
    for edge, share, span, tip_out, length in ((right, 0.18, 0.08, 0.07, 0.08), (left, 0.3, 0.09, 0.09, 0.1),
                                               (right, 0.38, 0.1, 0.16, 0.15), (left, 0.46, 0.1, 0.13, 0.13),
                                               (right, 0.54, 0.09, 0.1, 0.12), (left, 0.62, 0.09, 0.15, 0.13),
                                               (right, 0.7, 0.08, 0.08, 0.09), (left, 0.8, 0.08, 0.06, 0.07)):
        first = round((share - span / 2) * (len(path) - 1))
        last = max(first + 1, round((share + span / 2) * (len(path) - 1)))
        a, b = edge[first], edge[last]
        middle = (a + b) / 2
        away = (middle - path[(first + last) // 2]).normalized()
        flap(piece, height, a, b, middle + away * length * wide * rng.uniform(0.85, 1.15),
             tip_out * max(k, 0.65) * rng.uniform(0.85, 1.15))

    for x, v, radius in ((0.45, -0.12, 0.05), (-0.5, 0.3, 0.036), (0.6, 0.62, 0.03), (-0.2, -0.62, 0.042),
                         (0.2, 0.25, 0.034), (-0.65, -0.3, 0.022)):
        chip(piece, rng, height, at(x, v), radius * wide)
    return piece


def main():
    out_path = sys.argv[sys.argv.index("--") + 1]
    bpy.ops.wm.read_factory_settings(use_empty=True)
    pieces = {}
    for size, half in (("Wide", WIDE), ("Medium", MEDIUM), ("Narrow", NARROW)):
        pieces[f"SteelDent_{size}_A"] = damaged(3, False, half)
        pieces[f"SteelDent_{size}_B"] = damaged(8, True, half)
        pieces[f"SteelTear_{size}_A"] = cracked(5, False, half)
        pieces[f"SteelTear_{size}_B"] = cracked(14, True, half)
    for name, piece in pieces.items():
        mesh = piece.mesh(name)
        bpy.context.scene.collection.objects.link(bpy.data.objects.new(name, mesh))
        points = [point for face, _ in piece.faces for point in face]
        size_u, size_v = (max(p[i] for p in points) - min(p[i] for p in points) for i in (0, 1))
        print(f"{name}: faces={len(piece.faces)} width={size_u:.3f} height={size_v:.3f} depth={max(p[2] for p in points):.3f}")
    bpy.ops.export_scene.fbx(filepath=out_path, object_types={"MESH"}, apply_scale_options="FBX_SCALE_UNITS",
                             bake_space_transform=True, axis_forward="-Z", axis_up="Y", mesh_smooth_type="FACE",
                             add_leaf_bones=False, bake_anim=False)


main()
