"""Blender: blender -b -t 1 --factory-startup <SS3D-Art>/Assets/Models/Structures/Pipes/DisposalPipes.blend \
    --python Tools/export_disposal_pipes.py

Exports every disposal pipe mesh and marking into Assets/Art/Models/Structures/Pipes/DisposalPipes.fbx. Unity names
each mesh after its object and keeps its id from that name, so renaming an object in the source breaks what uses it.
Geometry stays relative to each object's own origin; where an object sits in the source's grid doesn't matter.
"""
from pathlib import Path
import bpy

destination = Path(__file__).resolve().parent.parent / 'Assets/Art/Models/Structures/Pipes/DisposalPipes.fbx'
kept = [obj for obj in bpy.data.objects
        # "DisposalPipeT.002" is a stray collar left inside the construction pipe.
        if obj.type == 'MESH' and obj.name.startswith('DisposalPipe') and '.' not in obj.name]

bpy.ops.object.select_all(action='DESELECT')
for obj in kept:
    obj.hide_set(False)
    obj.select_set(True)
bpy.context.view_layer.objects.active = kept[0]
bpy.ops.export_scene.fbx(filepath=str(destination), use_selection=True, object_types={'MESH'},
    axis_forward='-Z', axis_up='Y', apply_unit_scale=True, bake_space_transform=True,
    use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False, path_mode='STRIP')
print('EXPORTED', len(kept), sorted(obj.name for obj in kept))
