"""Blender: blender -b <SS3D-Art>/Assets/Models/Structures/Walls/GlassPane.blend --factory-startup --python Tools/export_glass_pane.py

Exports the glass pane's four cuts ('Tileset' collection: GlassPane and its Corner Right, Left and Both) as last saved to
Assets/Art/Models/Structures/Walls/GlassPane.fbx, one mesh per cut named after its object, without spaces. Each keeps its
pivot at the tile's centre with the pane on the north side; the glass is submesh 0, the pins submesh 1. The axes are baked
as in export_dual_grid_walls.py: Unity reads +X east, +Z north, +Y up.

Unity side: GlassPanePrefabRecipe (SS3D -> Construction -> Run Content Prefab Recipes).
"""
from pathlib import Path

import bpy

PIECES = ('GlassPane', 'GlassPane Corner Right', 'GlassPane Corner Left', 'GlassPane Corner Both')
GLASS = 'Palette05 Glass'

root = Path(__file__).resolve().parents[1]
destination = root / 'Assets/Art/Models/Structures/Walls/GlassPane.fbx'

scene = bpy.data.scenes.new('GlassPaneExport')
sources = {name: bpy.data.objects[name] for name in PIECES}
for name, source in sources.items():
    slots = [slot.material.name if slot.material else '' for slot in source.material_slots]
    if len(slots) != 2 or slots[0] != GLASS:
        raise RuntimeError(f"'{name}' needs two materials, '{GLASS}' first; it has {slots}")
    if any(abs(value) > 1e-5 for value in source.rotation_euler) or any(abs(value - 1) > 1e-5 for value in source.scale):
        raise RuntimeError(f"'{name}' has a rotation or scale: apply it first")

    # Unity names a mesh after its object, so the copy needs the source's name. The blend is never saved here.
    source.name = name + ' source'
    obj = bpy.data.objects.new(name.replace(' ', ''), source.data.copy())
    scene.collection.objects.link(obj)

bpy.context.window.scene = scene
for obj in scene.objects:
    obj.select_set(True)
bpy.ops.export_scene.fbx(
    filepath=str(destination), use_selection=True, object_types={'MESH'},
    axis_forward='Z', axis_up='Y', apply_scale_options='FBX_SCALE_UNITS', bake_space_transform=True,
    use_mesh_modifiers=False, mesh_smooth_type='OFF', use_tspace=False, add_leaf_bones=False,
    bake_anim=False, path_mode='STRIP')
print('EXPORTED', [(o.name, len(o.data.vertices)) for o in scene.objects], 'to', destination.relative_to(root))
