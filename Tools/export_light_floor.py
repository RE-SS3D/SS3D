"""Blender: blender -b --factory-startup -t 1 --python Tools/export_light_floor.py -- <LightFloor.blend> [<repo root>]
Exports the light floor (SS3D-Art's Assets/Models/Structures/Floors/Tiles/LightFloor.blend) to
Assets/Art/Models/Structures/Floors/Tiles/LightFloor.fbx: one `LightFloor` mesh, the frame (`Palette05`) and the glowing
panel (`Palette05 Emission`) joined so a tile is one renderer. The blend's floor, walls and arrows are its staging and stay
behind.
The panel stands 2.2 cm over the frame in the blend, enough to swallow paper and ID cards lying on it, so heights are
scaled down: the frame's rim lands on y = 0, level with the other floor tiles, and the panel at 7.6 mm, the carpet's height.
Unity side: Assets/Content/WorldObjects/Structures/Floors/Tiles/Light/TileLight.prefab draws it.
"""
import sys
from pathlib import Path

import bpy

PANEL_HEIGHT = 0.0076
PARTS = ('LightFloorFrame', 'LightFloorLight')

args = sys.argv[sys.argv.index('--') + 1:]
source = Path(args[0])
root = Path(args[1]) if len(args) > 1 else Path(__file__).resolve().parents[1]
destination = root / 'Assets/Art/Models/Structures/Floors/Tiles/LightFloor.fbx'

bpy.ops.wm.open_mainfile(filepath=str(source))
missing = [name for name in PARTS if name not in bpy.data.objects]
if missing:
    raise SystemExit(f'No {", ".join(missing)} in {source}')

bpy.context.view_layer.update()
parts = [bpy.data.objects[name] for name in PARTS]
world = {part: [part.matrix_world @ v.co for v in part.data.vertices] for part in parts}
for obj in list(bpy.data.objects):
    if obj not in parts:
        bpy.data.objects.remove(obj)

rim = min(position.z for position in world[parts[0]])
top = max(position.z for position in world[parts[1]])
scale = PANEL_HEIGHT / (top - rim)
for part in parts:
    part.data = part.data.copy()
    part.parent = None
    part.matrix_world.identity()
    for vertex, position in zip(part.data.vertices, world[part]):
        vertex.co = (position.x, position.y, (position.z - rim) * scale)

bpy.ops.object.select_all(action='DESELECT')
for part in parts:
    part.select_set(True)
bpy.context.view_layer.objects.active = parts[0]
bpy.ops.object.join()
floor = bpy.context.view_layer.objects.active
floor.name = floor.data.name = 'LightFloor'

destination.parent.mkdir(parents=True, exist_ok=True)
bpy.ops.export_scene.fbx(filepath=str(destination), use_selection=True, object_types={'MESH'},
    axis_forward='-Z', axis_up='Y', apply_unit_scale=True, bake_space_transform=True,
    use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False, path_mode='STRIP')
print('EXPORTED', destination)
