"""Blender: blender -b <kit.blend> --python Tools/export_dual_grid_walls.py

Exports the dual-grid wall quarters that Tools/split_wall_quarters.py made (its 'Dual Grid Quarters' kit row:
the frame of every quarter and, for glass, its pane, plus the glass panel's floor and the grille's whole-tile pieces)
to Assets/Art/Models/Structures/Walls/DualGridWalls.fbx, one mesh per piece named after it without the DG_ prefix
(Steel_Q_EdgeE, Glass_Q_EdgeE_Pane, GlassPanel_Floor, Grille_Tile_L, ...). Each mesh keeps its pivot at the tile
centre; a quarter lies in the tile's north-east quadrant. The axes are baked so Unity reads +X east, +Z north and +Y
up, like SteelWalls.fbx.

The shuttle window's end at a door is cut here from the whole 'Shuttle Window End' as last saved, so edit that piece,
save and export; the blend's own cut copies follow at the next split. The shuttle wall's outer side is cut the same way
from 'Shuttle Wall Outside I' (ShuttleWall_Q_*_Outside), corners included; the blend holds no cut copies of it.

Unity side: DualGridWallPrefabRecipe (SS3D -> Construction -> Run Content Prefab Recipes) loads these by name into the
DualGridWallKit assets (SS3D.Systems.Tile.Connections.DualGrid).
"""
import sys
from pathlib import Path

import bpy

KIT_COLLECTION = 'Dual Grid Quarters'
PREFIX = 'DG_'

root = Path(__file__).resolve().parents[1]
destination = root / 'Assets/Art/Models/Structures/Walls/DualGridWalls.fbx'

sys.dont_write_bytecode = True
sys.path.insert(0, str(root / 'Tools'))
import split_wall_quarters as split  # noqa: E402

for kit_name, spec in split.KITS.items():
    if 'door_cap' not in spec:
        continue
    for quarter, bm in split.door_caps(spec).items():
        fresh = split.finish_mesh(bm, split.TEMP + quarter, [bpy.data.materials.get(split.FRAME_MATERIAL)])
        name = f'{PREFIX}{kit_name}_{quarter}'
        old = bpy.data.meshes[name]
        old.user_remap(fresh)
        bpy.data.meshes.remove(old)
        fresh.name = name

kit = bpy.data.collections[KIT_COLLECTION]
meshes = []
for obj in kit.objects:
    for part in [obj] + list(obj.children):
        if part.type == 'MESH' and part.data.name.startswith(PREFIX) and part.data not in meshes:
            meshes.append(part.data)

for kit_name, spec in split.KITS.items():
    if 'outside' not in spec:
        continue
    if spec['outside']['edge'] not in bpy.data.objects:
        raise RuntimeError(f"The blend has no '{spec['outside']['edge']}': reload the latest one from SS3D-Art")
    for quarter, bm in split.outside_quarters(spec).items():
        meshes.append(split.finish_mesh(bm, f'{PREFIX}{kit_name}_{quarter}', [bpy.data.materials.get(split.FRAME_MATERIAL)]))

scene = bpy.data.scenes.new('DualGridExport')
for mesh in meshes:
    obj = bpy.data.objects.new(mesh.name[len(PREFIX):], mesh)
    scene.collection.objects.link(obj)

window = bpy.context.window
window.scene = scene
bpy.ops.object.select_all(action='DESELECT')
for obj in scene.objects:
    obj.select_set(True)
bpy.ops.export_scene.fbx(
    filepath=str(destination), use_selection=True, object_types={'MESH'},
    axis_forward='Z', axis_up='Y', apply_scale_options='FBX_SCALE_UNITS', bake_space_transform=True,
    use_mesh_modifiers=False, mesh_smooth_type='OFF', use_tspace=False, add_leaf_bones=False,
    bake_anim=False, path_mode='STRIP')
print('EXPORTED', len(meshes), 'meshes to', destination.relative_to(root))
