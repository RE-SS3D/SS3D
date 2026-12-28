"""Blender: blender -b --factory-startup -t 1 --python Tools/export_apc.py -- <APC.blend> [<repo root>]

Exports the APC (SS3D-Art Structures/WallMounts/APC.blend) to Assets/Art/Models/Structures/WallMounts/APC.fbx, as one
mesh with a material slot for each thing that lights on its own. The blend is only read. Slots, in order:

  0 Palette05             the casing
  1 Screen                its UVs fill one frame of the screen loop (SS3D/Station Screen)
  2 LockLight             beside the screen
  3 StatusLightEquipment  the row under the screen, left to right: /tg/'s apco0, apco1, apco2
  4 StatusLightLighting
  5 StatusLightEnvironment

In the blend the three status lights share one slot, `StatusLights`, and the screen's UVs are one point on the palette;
both are worked out here, from the faces' places on the front (Blender -Y).

Unity side: APC.prefab names the slots on ApcIndicators. Unity numbers them by the first face that uses each, not in this
order: there the environment light is 4 and the lighting one 5. ApcIndicatorsTests checks where each light stands.
"""
import sys
from pathlib import Path
import bpy

args = sys.argv[sys.argv.index('--') + 1:]
source = Path(args[0])
root = Path(args[1]) if len(args) > 1 else Path(__file__).resolve().parents[1]
destination = root / 'Assets/Art/Models/Structures/WallMounts/APC.fbx'

CHANNELS = ['StatusLightEquipment', 'StatusLightLighting', 'StatusLightEnvironment']
SLOTS = ['Palette05', 'Screen', 'LockLight', *CHANNELS]

bpy.ops.wm.open_mainfile(filepath=str(source))
apc = bpy.data.objects['APC']
mesh = apc.data
names = [slot.material.name if slot.material else '' for slot in apc.material_slots]
of = {polygon.index: names[polygon.material_index] for polygon in mesh.polygons}
missing = {'Palette05', 'Screen', 'LockLight', 'StatusLights'} - set(of.values())
if missing or set(of.values()) - {'Palette05', 'Screen', 'LockLight', 'StatusLights'}:
    raise SystemExit(f'Unexpected material slots in {source}: {sorted(set(of.values()))}')


def pieces(faces):
    """The faces, as groups joined by shared vertices."""
    groups = []
    for face in faces:
        joined = set(mesh.polygons[face].vertices)
        members = [face]
        for group in [g for g in groups if g[0] & joined]:
            groups.remove(group)
            joined |= group[0]
            members += group[1]
        groups.append((joined, members))
    return [members for _, members in groups]


def middle(faces):
    return sum(mesh.polygons[face].center.x for face in faces) / len(faces)


lights = sorted(pieces([face for face, name in of.items() if name == 'StatusLights']), key=middle)
if len(lights) != len(CHANNELS):
    raise SystemExit(f'Expected {len(CHANNELS)} status lights, found {len(lights)}')
for name, faces in zip(CHANNELS, lights):
    of.update({face: name for face in faces})

# The screen, seen from the front: +X is right and +Z is up.
screen = [mesh.polygons[face] for face, name in of.items() if name == 'Screen']
corners = [mesh.vertices[vertex].co for polygon in screen for vertex in polygon.vertices]
left, right = min(c.x for c in corners), max(c.x for c in corners)
bottom, top = min(c.z for c in corners), max(c.z for c in corners)
uvs = mesh.uv_layers.active.data
for polygon in screen:
    for loop in polygon.loop_indices:
        at = mesh.vertices[mesh.loops[loop].vertex_index].co
        uvs[loop].uv = ((at.x - left) / (right - left), (at.z - bottom) / (top - bottom))

mesh.materials.clear()
for name in SLOTS:
    mesh.materials.append(bpy.data.materials.get(name) or bpy.data.materials.new(name))
for face, name in of.items():
    mesh.polygons[face].material_index = SLOTS.index(name)

bpy.ops.object.select_all(action='DESELECT')
apc.hide_set(False)
apc.select_set(True)
bpy.context.view_layer.objects.active = apc
bpy.ops.export_scene.fbx(filepath=str(destination), use_selection=True, object_types={'MESH'},
    axis_forward='-Z', axis_up='Y', apply_unit_scale=True, bake_space_transform=True,
    use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False, path_mode='STRIP')
print('EXPORTED', destination, f'screen {right - left:.3f} x {top - bottom:.3f} m')
