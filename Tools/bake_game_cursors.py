#!/usr/bin/env python3
"""Bakes the in-round cursors (the hands, the placing cross) from their SVGs into 32x32 PNGs the OS can draw.

The game cursor is a real OS cursor (Cursor.SetCursor), which needs a CPU-readable Texture2D, not the UI Toolkit
VectorImage the SVG importer makes. Windows cursors are 32x32 and Unity stretches any other size to that, so the
canvas stays 32x32 (the Kenney SVGs have a 32x32 viewBox) and the glyph is drawn smaller inside it, scaled about the
centre, which is the cursor's hotspot. GLYPH_SCALE sets how big: 1 fills the canvas, 0.5 is half the size.

    python Tools/bake_game_cursors.py [name ...]

With no names it bakes every cursor in CURSORS; with names it bakes only those (so one new cursor does not rewrite the
others' PNGs).

Reads  Assets/Art/Icons/External/Kenney_CursorPack/Vector/Outline/<name>.svg (only the SVGs CURSORS names are kept
       there; a new cursor's SVG is copied in from Kenney's Cursor Pack, kenney.nl, CC0, Vector/Outline)
Writes Assets/Art/Icons/Cursors/<name>.png (the .png.meta files are committed; this never touches them)

Only the subset of SVG these files use is supported: filled <path> elements with absolute M, L, Q and Z commands,
solid fills, painted in document order, even-odd within a path. Anything else fails loudly rather than drawing wrong.
"""
import re
import sys
from pathlib import Path
from xml.etree import ElementTree

import numpy as np
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parent.parent
SOURCE_DIR = ROOT / "Assets/Art/Icons/External/Kenney_CursorPack/Vector/Outline"
OUTPUT_DIR = ROOT / "Assets/Art/Icons/Cursors"
CURSORS = ["hand_thin_open", "hand_thin_closed", "hand_thin_point", "hand_small_point_n", "tool_wrench", "resize_d_cross_diagonal"]

SIZE = 32          # the OS cursor size
GLYPH_SCALE = 0.5  # how big the glyph is drawn inside it, about the centre (the hotspot)
SUPERSAMPLE = 16   # samples per pixel side
HALF = SIZE / 2    # the centre of the canvas and of the SVG's viewBox
CURVE_STEPS = 16

TOKEN = re.compile(r"[A-Za-z]|-?\d*\.?\d+(?:[eE]-?\d+)?")


def flatten_path(d):
    """Subpaths (lists of (x, y)) of an absolute M/L/Q/Z path."""
    tokens = TOKEN.findall(d)
    subpaths, current, i, command, pos = [], None, 0, None, (0.0, 0.0)

    def numbers(count):
        nonlocal i
        if i + count > len(tokens) or any(t.isalpha() for t in tokens[i:i + count]):
            raise ValueError(f"path '{command}' is missing coordinates")
        values = [float(t) for t in tokens[i:i + count]]
        i += count
        return values

    while i < len(tokens):
        if tokens[i].isalpha():
            command = tokens[i]
            i += 1
            if command in "Zz":
                if current:
                    subpaths.append(current)
                current = None
                continue
            if command not in "MLQ":
                raise ValueError(f"unsupported path command '{command}'")
        elif command is None:
            raise ValueError("path data starts without a command")

        if command == "M":
            if current:
                subpaths.append(current)
            pos = tuple(numbers(2))
            current = [pos]
            command = "L"  # further pairs after a move are lines
        elif command == "L":
            pos = tuple(numbers(2))
            current.append(pos)
        elif command == "Q":
            x1, y1, x2, y2 = numbers(4)
            x0, y0 = pos
            for step in range(1, CURVE_STEPS + 1):
                t = step / CURVE_STEPS
                u = 1 - t
                current.append((u * u * x0 + 2 * u * t * x1 + t * t * x2, u * u * y0 + 2 * u * t * y1 + t * t * y2))
            pos = (x2, y2)
    if current:
        subpaths.append(current)
    return subpaths


def fill_mask(subpaths):
    """Even-odd coverage of the subpaths on the supersampled grid."""
    side = SIZE * SUPERSAMPLE
    mask = np.zeros((side, side), dtype=bool)
    for points in subpaths:
        layer = Image.new("1", (side, side), 0)
        scaled = [((x - HALF) * GLYPH_SCALE + HALF, (y - HALF) * GLYPH_SCALE + HALF) for x, y in points]
        ImageDraw.Draw(layer).polygon([(x * SUPERSAMPLE, y * SUPERSAMPLE) for x, y in scaled], fill=1)
        mask ^= np.array(layer, dtype=bool)
    return mask


def parse_colour(fill):
    if not re.fullmatch(r"#[0-9a-fA-F]{6}", fill or ""):
        raise ValueError(f"unsupported fill '{fill}' (only #rrggbb)")
    return np.array([int(fill[i:i + 2], 16) for i in (1, 3, 5)], dtype=np.float64)


def rasterise(svg_path):
    root = ElementTree.parse(svg_path).getroot()
    side = SIZE * SUPERSAMPLE
    colour = np.zeros((side, side, 3), dtype=np.float64)
    covered = np.zeros((side, side), dtype=bool)

    paths = [e for e in root.iter() if e.tag.endswith("}path") or e.tag == "path"]
    if not paths:
        raise ValueError(f"{svg_path.name}: no <path> elements")
    for element in paths:
        if element.get("stroke", "none") != "none":
            raise ValueError(f"{svg_path.name}: stroked paths are not supported")
        mask = fill_mask(flatten_path(element.get("d", "")))
        colour[mask] = parse_colour(element.get("fill"))
        covered |= mask

    blocks = SUPERSAMPLE * SUPERSAMPLE
    alpha = covered.reshape(SIZE, SUPERSAMPLE, SIZE, SUPERSAMPLE).sum(axis=(1, 3)) / blocks
    premult = (colour * covered[..., None]).reshape(SIZE, SUPERSAMPLE, SIZE, SUPERSAMPLE, 3).sum(axis=(1, 3)) / blocks
    rgb = np.divide(premult, alpha[..., None], out=np.zeros_like(premult), where=alpha[..., None] > 0)
    out = np.dstack([rgb, alpha * 255.0])
    return Image.fromarray(np.clip(np.rint(out), 0, 255).astype(np.uint8), "RGBA")


def main():
    OUTPUT_DIR.mkdir(parents=True, exist_ok=True)
    names = sys.argv[1:] or CURSORS
    unknown = [name for name in names if name not in CURSORS]
    if unknown:
        print(f"not in CURSORS: {', '.join(unknown)}", file=sys.stderr)
        return 1
    for name in names:
        source = SOURCE_DIR / f"{name}.svg"
        if not source.exists():
            print(f"missing {source}", file=sys.stderr)
            return 1
        image = rasterise(source)
        target = OUTPUT_DIR / f"{name}.png"
        image.save(target)
        print(f"{source.relative_to(ROOT)} -> {target.relative_to(ROOT)} ({SIZE}x{SIZE})")
    return 0


if __name__ == "__main__":
    sys.exit(main())
