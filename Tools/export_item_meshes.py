"""Blender: blender -b -t 1 --python Tools/export_item_meshes.py -- <SS3D-Art root> [name ...]

Exports item meshes from a local SS3D-Art checkout into Assets/Art. Each entry keeps only
the named objects, so a source's studio planes, alternate designs (toy guns, silencers) and siblings
in the same .blend are left out. Every kept object is baked into world space, shifted so the main
object's bounds centre is the origin, and unparented: Unity sees one child per mesh, all sharing the
main object's space. Shape keys are flattened to the mix the source shows. Objects listed under
`join` are merged into the main mesh. Palette UVs and material slots are untouched.

Unity-side recipes read these FBXs: SS3D -> Combat -> Run Content Prefab Recipes (guns, stun baton)
SS3D -> Health -> Run Medical Item Recipes (gauze, defibrillator) and SS3D -> Inventory -> Run Content
Prefab Recipes (pinpointer, banana, banana peel, mop, bucket), SS3D -> Substances -> Run Content Prefab Recipes
(beakers, reagent bottle, drinking glass, cocktail shaker, dropper, syringe), SS3D -> NPC -> Run Cleanbot Recipes (proximity sensor, robot arm) and
SS3D -> Assembly -> Run Content Prefab Recipes (RPED).
"""
import random
import sys
from math import atan2, cos, pi, radians, sin
from pathlib import Path
import bmesh
import bpy
from mathutils import Euler, Matrix, Vector
from mathutils.bvhtree import BVHTree

# name: (source .blend under Assets/Models, main object, extra objects kept as their own mesh, objects joined into main)
ITEMS = {
    'Flamethrower': ('Items/Weapons/Ranged/Energy/Flamethrower', 'Flamethrower', [], []),
    'C20R': ('Items/Weapons/Ranged/Physical/Rifles/C20R', 'C20R', ['C20RMagazine'], []),
    'Stechkin': ('Items/Weapons/Ranged/Physical/Handguns/Stechkin', 'Stechkin', ['StechkinMagazine'], ['StechkinSlide']),
    'SecurityPistol': ('Items/Weapons/Ranged/Physical/Handguns/SecurityPistol', 'SecurityPistol', ['SecurityPistolMagazine'], []),
    'StunBaton': ('Items/Weapons/Melee/Blunt/StunBaton', 'StunBaton', [], []),
    'Handcuffs': ('Items/Functional/Tools/Security/Handcuffs', 'handcuffs1', ['handcuffsSegmentL', 'HandcuffsSegmentR'], []),
    'Gauze': ('Items/Consumable/Chemical/Medications/Bandages', 'Gauze', [], []),
    'PortableDefibrillator': ('Items/Functional/Tools/Medical/PortableDefibrillator', 'PortableDefibrillator', [],
                              ['PortableDefibrillatorPaddle']),
    'Pinpointer': ('Items/Functional/Tools/Generic/Locator', 'Locator', [], []),
    'RapidPartExchangeDevice': ('Items/Functional/Tools/Science/RapidPartExchangeDeviceRPED', 'RPEDBody', [],
                                ['RPEDArm1A', 'RPEDArm1B', 'RPEDArm1C', 'RPEDArm2A', 'RPEDArm2B', 'RPEDArm2C', 'RPEDArm3A',
                                 'RPEDArm3B', 'RPEDArm3C', 'RPEDClaw1', 'RPEDClaw2', 'RPEDClaw3', 'RPEDMagnet', 'RPEDSuction']),
    'PenBlack': ('Items/Functional/Generic/BooksPapersPens/Pens', 'PenBlack', [], []),
    'PenBlue': ('Items/Functional/Generic/BooksPapersPens/Pens', 'PenBlue', [], []),
    'PenRed': ('Items/Functional/Generic/BooksPapersPens/Pens', 'PenRed', [], []),
    'PaperBall': ('Items/Functional/Generic/BooksPapersPens/PaperCrafts', 'PaperBall', [], []),
    'PaperAirplane': ('Items/Functional/Generic/BooksPapersPens/PaperCrafts', 'PaperAirplane', [], []),
    'PaperBin': ('Items/Functional/Generic/BooksPapersPens/Paper', 'PaperBin', [], []),
    'Stamp': ('Items/Functional/Generic/Stamps', 'Stamp', [], []),
    'StampAccepted': ('Items/Functional/Generic/Stamps', 'StampAccepted', [], []),
    'StampDenied': ('Items/Functional/Generic/Stamps', 'StampDenied', [], []),
    'StampCaptain': ('Items/Functional/Generic/Stamps', 'StampCaptain', [], []),
    'StampCE': ('Items/Functional/Generic/Stamps', 'StampCE', [], []),
    'StampCentcom': ('Items/Functional/Generic/Stamps', 'StampCentcom', [], []),
    'StampClown': ('Items/Functional/Generic/Stamps', 'StampClown', [], []),
    'StampCMO': ('Items/Functional/Generic/Stamps', 'StampCMO', [], []),
    'StampHOP': ('Items/Functional/Generic/Stamps', 'StampHOP', [], []),
    'StampHOS': ('Items/Functional/Generic/Stamps', 'StampHOS', [], []),
    'StampMime': ('Items/Functional/Generic/Stamps', 'StampMime', [], []),
    'StampQM': ('Items/Functional/Generic/Stamps', 'StampQM', [], []),
    'StampRD': ('Items/Functional/Generic/Stamps', 'StampRD', [], []),
    'StampSyndicate': ('Items/Functional/Generic/Stamps', 'StampSyndicate', [], []),
    'StampWarden': ('Items/Functional/Generic/Stamps', 'StampWarden', [], []),
    'Banana': ('Items/Consumable/Food/General/Fruit/BananaOld', 'BananaOld', [], []),
    'BananaPeel': ('Items/Consumable/Food/General/Fruit/BananaOld', 'BananaPeelOld', [], []),
    'FireExtinguisher': ('Structures/WallMounts/FireExtinguisherCabinet', 'FireExtinguisher', [], []),
    'SurvivalBox': ('Items/Functional/Storage/Objects/CardboardBoxes', 'CardboardBox', [], []),
    # A parcel per size, one sticker for them all (the game keeps it one size), and the shreds a torn-open one leaves.
    'ParcelSmall': ('Items/Functional/Storage/Objects/Packages', 'ParcelSmall', [], []),
    # The case small cargo orders come in, lid shut.
    'SecureCase': ('Items/Functional/Storage/Objects/Briefcases', 'SecureCase', [], ['SecureCaseLid', 'SecureCaseLight']),
    'Parcel': ('Items/Functional/Storage/Objects/Packages', 'Parcel', ['ParcelLabel'], []),
    'ParcelBulky': ('Items/Functional/Storage/Objects/Packages', 'ParcelBulky', [], []),
    'ParcelHuge': ('Items/Functional/Storage/Objects/Packages', 'ParcelHuge', [], []),
    'UniversalScanner': ('Items/Functional/Tools/Supply/UniversalScanner', 'UniversalScanner', [], []),
    'PackageWrapper': ('Items/Functional/Storage/Objects/Packages', 'PackageWrapper', [], []),
    'WrappingShreds1': ('Items/Functional/Storage/Objects/Packages', 'WrappingShreds1', [], []),
    'WrappingShreds2': ('Items/Functional/Storage/Objects/Packages', 'WrappingShreds2', [], []),
    'WrappingShreds3': ('Items/Functional/Storage/Objects/Packages', 'WrappingShreds3', [], []),
    'Mop': ('Items/Functional/Tools/Custodial/Mop', 'Mop', [], ['MopFlaps']),
    'WetFloorSign': ('Items/Functional/Tools/Custodial/WetFloorSign', 'WetFloorSign', [], []),
    'CleanerGrenade': ('Items/Weapons/Explosive/Grenades', 'ChemicalGrenade', [],
                       ['ChemicalGrenadeParts', 'ChemicalGrenadePin']),
    'Bucket': ('Items/Functional/Storage/Substances/Bucket', 'Bucket', [], ['BucketHandle']),
    'SpaceCleaner': ('Items/Functional/Storage/Substances/SpaceCleaner', 'SpaceCleaner', ['SpaceCleanerLiquid'], []),
    'Beaker': ('Items/Functional/Storage/Substances/Beakers', 'Beaker', [], []),
    'BeakerLarge': ('Items/Functional/Storage/Substances/Beakers', 'BeakerLarge', [], []),
    'DrinkingGlass': ('Items/Functional/Storage/Substances/DrinkingGlass', 'DrinkingGlass', [], []),
    'CocktailShaker': ('Items/Functional/Storage/Substances/CocktailShaker', 'CocktailShaker', [], ['CocktailShakerTop', 'CocktailShakerCap']),
    'ReagentBottle': ('Items/Functional/Storage/Substances/ReagentBottle', 'ReagentBottle', [], ['ReagentBottleLid']),
    'Pill': ('Items/Consumable/Chemical/Medications/Pills', 'Pill1A', [], []),
    'PillBottle': ('Items/Consumable/Chemical/Medications/Pills', 'PillBottleOrange', [], ['PillBottleTopOrange']),
    # Two machines, exported as an item is: their prefabs stand the centred mesh on its feet.
    'ChemicalHeater': ('Furniture/Machines/Medical/ChemicalHeaterV2', 'ChemicalHeater', [], ['ChemicalHeaterDoor']),
    'ChemMaster': ('Furniture/Machines/Medical/ChemMaster3000', 'ChemMaster3000', [], []),
    'Photocopier': ('Furniture/Machines/Generic/Photocopier', 'Photocopier', [], ['PhotocopierCover', 'PhotocopierDrawer']),
    # The graduated one of the blend's three, stood up as the other vessels are.
    'Dropper': ('Items/Functional/Tools/Medical/Dropper', 'DropperV2', [], []),
    'Syringe': ('Items/Functional/Tools/Medical/Syringe', 'Syringe', [], []),
    'EpinephrineMedipen': ('Items/Consumable/Chemical/Medications/AutoinjectorPen', 'Medipen', [], []),
    'EpinephrineMedipenSpent': ('Items/Consumable/Chemical/Medications/AutoinjectorPen', 'Medipen_Used', [], []),
    'GeigerCounter': ('Items/Functional/Tools/Engineering/GeigerCounter', 'GeigerCounter', [], []),
    # The source object's name ends in a space.
    'TRayScanner': ('Items/Functional/Tools/Engineering/TRayScanner', 'TRayScanner ', [], []),
    'GasAnalyzer': ('Items/Functional/Tools/Engineering/AtmosphericAnalyzer', 'AtmosphericAnalyzer', [], []),
    'AshPile': ('Items/Cosmetic/Debris/AshPile', 'AshPile', [], []),
    'ProximitySensor': ('Items/Functional/Tools/Science/ProximitySensor', 'ProximitySensor', [], []),
    # The Cleanbot's arm: SS3D-Art has no loose robot arm yet, so the engineering borg's right arm and hand stand in.
    'RobotArm': ('Entities/Sillicon/Cyborgs/EngineeringCyborg', 'EngineerBorgArmR', [], ['EngineerBorgHandR']),
    'TrashBag': ('Items/Functional/Tools/Custodial/Trashbag', 'Trashbag', [], []),
    'HandLabeler': ('Items/Functional/Generic/HandLabeler', 'HandLabeler', [], []),
    'ToiletPaper': ('Items/Functional/Tools/Custodial/ToiletPaper', 'ToiletPaper', [], []),
    # A tape roll's bare core: the cardboard tube a used-up package wrapper leaves.
    'CardboardTube': ('Items/Functional/Tools/Generic/Tape', 'TapeLargeRoll', [], []),
    # Smoking: the lit twins are only read for their ash and glowing tip, which the game slides down the burning one.
    'Cigar': ('Items/Consumable/Chemical/Drugs/Smokes', 'Cigar', [], []),
    'CigarLit': ('Items/Consumable/Chemical/Drugs/Smokes', 'CigarLit', [], []),
    'CigarButt': ('Items/Consumable/Chemical/Drugs/Smokes', 'CigarButt', [], []),
    'Cigarette': ('Items/Consumable/Chemical/Drugs/Smokes', 'Cigarette', [], []),
    'CigaretteLit': ('Items/Consumable/Chemical/Drugs/Smokes', 'CigaretteLit', [], []),
    'CigaretteButt': ('Items/Consumable/Chemical/Drugs/Smokes', 'CigaretteButt', [], []),
    'CigarettePack': ('Items/Consumable/Chemical/Drugs/Smokes', 'CigarettePackCigPacketBody', ['CigarettePackCigPacketLid'], []),
    'ZippoLighter': ('Items/Functional/Generic/ZippoLighter', 'Zippo', ['ZippoTop'], []),
    'RapidPipingDeviceRPD': ('Items/Functional/Tools/Engineering/RapidPipingDeviceRPD', 'RapidPipingDeviceRPD', [], []),
    'CaffeLatte': ('Items/Consumable/Food/Drinks/CaffeLatte', 'CaffeLatte', [], []),
    'DukePurpleTea': ('Items/Consumable/Food/Drinks/DukePurpleTea', 'DukePurpleTea', [], []),
    'HotCocoa': ('Items/Consumable/Food/Drinks/HotCocoa', 'HotCocoa', [], []),
    'RobustCoffee': ('Items/Consumable/Food/Drinks/RobustCoffee', 'RobustCoffee', [], []),
    'Alcohol': ('Items/Consumable/Food/Drinks/Alcohol/Alcohol', None, [], []),
}

# Food: one FBX a source file, under the source's own name. Each mesh is centred on its own middle and named for its item,
# with the objects that make it up.
FOOD = {
    'Fruit/Apples': {'Apple': ['Apple']},
    'Fruit/Cherries': {'Cherry': ['Cherry']},
    'Fruit/LemonLimeOrange': {'Lemon': ['Lemon'], 'Lime': ['Lime'], 'Orange': ['Orange']},
    'Fruit/Pumpkin': {'Pumpkin': ['Pumpkin']},
    'Grain/Baguette': {'Baguette': ['Baguette']},
    'Grain/Bread': {'BreadLoaf': ['BreadLoaf'], 'BreadSlice': ['BreadSlice']},
    'Grain/Dough': {'DoughRound': ['DoughRound'], 'DoughFlat': ['DoughFlat']},
    'Grain/Tortilla': {'Tortilla': ['Tortilla']},
    'Dessert/Cookies': {'ChocolateChipCookie': ['ChocolateChipCookie']},
    'Meat/Drumsticks': {name: [name] for name in (
        'BoneloafRaw', 'BoneloafCooked', 'BoneloafBone', 'DrumstickRaw', 'DrumstickCooked', 'DrumstickBone')},
    'Meat/Eggs': {'Egg': ['Egg']},
    # The source misspells the cooked one.
    'Meat/MeatPatty': {'BurgerPattyRaw': ['BurgerPattyRaw'], 'BurgerPattyCooked': ['BurgerPattCooked']},
    'Meat/Steaks': {name: [name + part for part in ('1', '2', '3', 'Bone')] for name in ('SteakRaw', 'SteakCooked')},
    'Snacks/4NoRaisins': {'4NoRaisins': ['4NoRaisins']},
    'Snacks/Chips': {'Chips': ['Chips']},
    'Snacks/ChocolateBar': {'ChocolateBar': ['ChocolateBar']},
    'Snacks/Popcorn': {'Popcorn': ['PopcornBucket']},
    'Snacks/SpaceFries': {'SpaceFries': ['SpaceFryBucket']},
    'Snacks/SpaceTwinkie': {'SpaceTwinkie': ['SpaceTwinkie']},
    'Vegetables/Potatos': {'Potato': ['Potato']},
}
ITEMS.update({path.split('/')[1]: ('Items/Consumable/Food/General/' + path, None, [], []) for path in FOOD})

# Cups modelled full, by the palette cells (32 to a side, from the bottom left) their liquid is painted from. The liquid is
# left out, since the game draws what a cup holds (LiquidSurface), and what floats on it becomes a mesh of its own. The cup
# keeps its axis at the origin, where the game's liquid stands, whichever side its handle is on. 'inside_out': the walls under
# the liquid were never seen and face the wrong way.
FILLED_CUPS = {
    'CaffeLatte': {'liquid': {(4, 27)}, 'floats': ('CaffeLatteFoam', {(17, 26)}), 'inside_out': True},
    'DukePurpleTea': {'liquid': {(4, 21)}, 'floats': None},
    'HotCocoa': {'liquid': {(2, 29)}, 'floats': ('HotCocoaMarshmallows', {(14, 30), (15, 30), (14, 31), (15, 31)})},
}

# One FBX of many bottles, each with the broken one that stands BROKEN_BESIDE metres in front of it in the source. A bottle is
# centred on its own middle and stands this tall in metres, the real one at 1.5 times (substances.md, Vessel sizes); its
# broken one keeps its place and scale beside it, so the two swap without a jump.
BOTTLES = {
    'Alcohol': {
        'ChateauDeBatonPremiumCognac': 0.39,
        'OriginalFrenchWine': 0.45,
        'DoublebeardBeardedSpecialWine': 0.45,
        'Tequilla': 0.33,
        'TanguskaTripleDistilled': 0.45,
        'RobertRobustsCoffeeLiqueur': 0.39,
        'MagmAle': 0.345,
        'SpaceBeer': 0.345,
    },
}
BROKEN_BESIDE = 0.5

# Exported once per state, each the main object with that shape-key mix under its own name: a trash bag's fill, the
# /tg/ icon's steps, and a wet floor sign folded up as it hangs on the janitorial cart. The top (a bag's knot) stays where
# the main state's is, so a held bag doesn't jump as it fills.
STATES = {
    'TrashBag': {
        'TrashBagEmpty': {'Empty': 1, 'Flat Bottom': 1},
        'TrashBag': {'Flat Bottom': 1},
        'TrashBagHalf': {'Full': 0.5, 'Flat Bottom': 1},
        'TrashBagFull': {'Full': 1, 'Flat Bottom': 1},
    },
    'WetFloorSign': {
        'WetFloorSign': {},
        'WetFloorSignFolded': {'Close': 1},
    },
}

# Objects turned about their own X axis before baking, in degrees: the bucket's handle stands up, where a hand takes it,
# and the borg's hanging arm lies flat.
TURNED = {'BucketHandle': -90, 'EngineerBorgArmR': -33, 'DropperV2': 90, 'Syringe': 90}

# What a carton's lid turns on and its eggs stand on, kept as objects of their own at their places in it.
CARTON = {'Eggs': ('EggCartonBottom', 'EggCartonTop', [f'EggSlot{i}' for i in range(1, 13)])}
# Always the same handful of popcorn and fries, so a second export changes nothing.
FILL_SEED = 13
POPCORN = 25
FRIES = (5, 4)
# Food that shows how much of it is left, and its bites. Each gets a mesh for after every bite but the last, "<item>Bite<n>",
# about the whole one's middle. A steak loses its parts in order and leaves its bone, a
# mesh of its own; popcorn and fries leave their bucket, where it was.
BITES = {'Popcorn': 8, 'SpaceFries': 4, 'SteakRaw': 3, 'SteakCooked': 3}
# Another look of an item, beside it in the source: centred where that one is, so the two swap without a jump.
LOOK_OF = {'EpinephrineMedipenSpent': 'Medipen'}
# Items made this much smaller than their source.
SCALED = {'ChocolateBar': 0.85}

args = sys.argv[sys.argv.index('--') + 1:]
source = Path(args[0])
wanted = args[1:] or list(ITEMS)
root = Path(__file__).resolve().parents[1]


def flatten(obj):
    """Applies the shape-key mix the source shows (a loaded magazine, a closed slide); Unity would import
    a mesh with shape keys as a skinned mesh."""
    if obj.data.shape_keys:
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.shape_key_remove(all=True, apply_mix=True)


def states(main, name):
    """A baked copy of main for each of the item's states, the main state first; main itself is left out."""
    copies = []
    for state, mix in sorted(STATES[name].items(), key=lambda item: item[0] != name):
        copy = main.copy()
        copy.data = main.data.copy()
        bpy.context.scene.collection.objects.link(copy)
        for key in copy.data.shape_keys.key_blocks[1:]:
            key.value = mix.get(key.name, 0)
        flatten(copy)
        copy.name = state + '_state'
        copies.append((state, copy))
    return copies


def top_of(obj):
    return max((obj.matrix_world @ v.co).z for v in obj.data.vertices)


def export(relative, name, kept, types=frozenset({'MESH'})):
    bpy.ops.object.select_all(action='DESELECT')
    for obj in kept:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = kept[0]
    destination = root / 'Assets/Art/Models' / (str(Path(relative).parent / name) + '.fbx')
    destination.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.export_scene.fbx(filepath=str(destination), use_selection=True, object_types=set(types),
        axis_forward='-Z', axis_up='Y', apply_unit_scale=True, bake_space_transform=True,
        use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False, path_mode='STRIP')
    print('EXPORTED', destination.relative_to(root))


def bake(obj, centre):
    """Writes world-space geometry relative to centre into the mesh and clears the object's transform.
    Mesh.transform turns custom normals with the vertices; rewriting positions alone left them facing the old way."""
    world = obj.matrix_world.copy()
    obj.parent = None
    obj.matrix_world.identity()
    obj.data.transform(Matrix.Translation(-centre) @ world)


def apply_modifiers(obj):
    """Join keeps only the active object's modifiers and runs them over every joined part (an Auto Smooth on the body
    re-smooths the arms), so each part's own modifiers are applied first."""
    bpy.context.view_layer.objects.active = obj
    for modifier in list(obj.modifiers):
        bpy.ops.object.modifier_apply(modifier=modifier.name)


def cell_of(mesh, polygon):
    uvs = [mesh.uv_layers.active.data[i].uv for i in polygon.loop_indices]
    return tuple(int(sum(uv[axis] for uv in uvs) / len(uvs) * 32) for axis in range(2))


def without(obj, drop):
    """Deletes the faces whose palette cell drop accepts, with the points only they used."""
    mesh = bmesh.new()
    mesh.from_mesh(obj.data)
    mesh.faces.ensure_lookup_table()
    faces = [mesh.faces[p.index] for p in obj.data.polygons if drop(cell_of(obj.data, p))]
    if not faces or len(faces) == len(mesh.faces):
        raise SystemExit(f'{obj.name}: its palette cells changed, {len(faces)} of {len(mesh.faces)} faces matched')
    bmesh.ops.delete(mesh, geom=faces, context='FACES')
    mesh.to_mesh(obj.data)
    mesh.free()


def empty_cup(main, cup):
    """Takes the modelled liquid out of main; returns what floated on it as an object of its own, if anything did."""
    floating = []
    cells = set(cup['liquid'])
    if cup['floats']:
        name, cells_floating = cup['floats']
        copy = main.copy()
        copy.data = main.data.copy()
        bpy.context.scene.collection.objects.link(copy)
        copy.name = name
        without(copy, lambda cell: cell not in cells_floating)
        cells |= cells_floating
        floating.append(copy)
    without(main, lambda cell: cell in cells)
    if cup.get('inside_out'):
        # Without its liquid the cup is one closed shell, so which way is out is plain once its split corners are welded.
        mesh = bmesh.new()
        mesh.from_mesh(main.data)
        bmesh.ops.remove_doubles(mesh, verts=mesh.verts, dist=1e-5)
        bmesh.ops.recalc_face_normals(mesh, faces=mesh.faces)
        mesh.to_mesh(main.data)
        mesh.free()
    return floating


def scatter(source, matrices):
    """A copy of one of source, picked at random, at each of matrices."""
    copies = []
    for matrix in matrices:
        copy = random.choice(source).copy()
        copy.data = copy.data.copy()
        copy.parent = None
        bpy.context.scene.collection.objects.link(copy)
        # Turned about its own middle.
        middle = sum((v.co for v in copy.data.vertices), Vector()) / len(copy.data.vertices)
        copy.data.transform(Matrix.Translation(-middle))
        copy.matrix_world = matrix
        copies.append(copy)
    return copies


def inside_of(bucket):
    """How far the bucket's inner wall is from its axis, by height and heading; above the rim, as at the rim."""
    tree = BVHTree.FromPolygons([bucket.matrix_world @ v.co for v in bucket.data.vertices],
                                [tuple(p.vertices) for p in bucket.data.polygons])

    def reach(z, heading):
        while True:
            hit = tree.ray_cast(Vector((0, 0, z)), Vector((cos(heading), sin(heading), 0)))
            if hit[0] is not None:
                return hit[3]
            z -= 0.01

    return reach


def settle(spots, floor):
    """Sinks popcorn to floor in its bucket, pieces pushed apart and in from the walls, until it lies still."""
    reach, size = inside_of(bpy.data.objects['PopcornBucket']), 0.027
    for _ in range(400):
        for spot in spots:
            spot.z = max(floor, spot.z - 0.002)
        for i, spot in enumerate(spots):
            for other in spots[:i]:
                apart = spot - other
                if 0 < apart.length < 1.8 * size:
                    push = apart.normalized() * (1.8 * size - apart.length) / 2
                    spot += push
                    other -= push
            flat = spot.xy
            if flat.length > 0:
                most = reach(spot.z, atan2(flat.y, flat.x)) - size
                if flat.length > most:
                    spot.xy = flat.normalized() * most


def popcorn():
    """Popcorn heaped in the bucket's mouth."""
    floor = 0.195
    spots = [Vector((random.uniform(-0.06, 0.06), random.uniform(-0.05, 0.05), floor + 0.15 * i / POPCORN)) for i in range(POPCORN)]
    settle(spots, floor)
    turns = [Euler([random.uniform(0, 2 * pi) for _ in range(3)]).to_matrix().to_4x4() for _ in spots]
    return scatter([bpy.data.objects[f'Popcorn{i}'] for i in (1, 2, 3)], [Matrix.Translation(s) @ t for s, t in zip(spots, turns)])


def fries():
    """Fries stood in the bucket, a little apart at the foot and leaning out with its walls."""
    fry = bpy.data.objects['SpaceFry']
    half = fry.dimensions.z / 2
    matrices = []
    for column in range(FRIES[0]):
        for row in range(FRIES[1]):
            foot = Vector(((column + 0.5) / FRIES[0] * 2 - 1, (row + 0.5) / FRIES[1] * 2 - 1))
            foot += Vector((random.uniform(-0.05, 0.05), random.uniform(-0.05, 0.05)))
            z = random.uniform(0.035, 0.085)
            low = Vector((foot.x * 0.062, foot.y * 0.054, z))
            lean = Vector((foot.x * 0.030 + random.uniform(-0.008, 0.008), foot.y * 0.026 + random.uniform(-0.008, 0.008), 2 * half))
            turn = lean.to_track_quat('Z', 'Y').to_matrix().to_4x4() @ Matrix.Rotation(random.uniform(0, 2 * pi), 4, 'Z')
            matrices.append(Matrix.Translation(low + lean / 2) @ turn)
    return scatter([fry], matrices)


FILLS = {'Popcorn': popcorn, 'SpaceFries': fries}


def middle_of(objects):
    points = [obj.matrix_world @ v.co for obj in objects for v in obj.data.vertices]
    return Vector([(min(p[i] for p in points) + max(p[i] for p in points)) / 2 for i in range(3)])


def duplicate(objects):
    copies = [obj.copy() for obj in objects]
    for copy in copies:
        bpy.context.scene.collection.objects.link(copy)
    return copies


def sunk(pieces):
    """What is left of the popcorn, lower in the bucket the less there is, but never out of sight."""
    floor = 0.195 - 0.085 * (1 - len(pieces) / POPCORN)
    settle([piece.location for piece in pieces], floor)
    return pieces


def bitten(item, parts, filling):
    """The objects left after each bite but the last, by mesh name, and after the last: a bucket or a bone."""
    left = {}
    order = list(filling)
    random.Random(FILL_SEED).shuffle(order)
    for bite in range(1, BITES[item]):
        if filling:
            pieces = duplicate(order[:round(len(order) * (1 - bite / BITES[item]))])
            left[f'{item}Bite{bite}'] = duplicate(parts) + (sunk(pieces) if item == 'Popcorn' else pieces)
        else:
            left[f'{item}Bite{bite}'] = duplicate(parts[bite:])
    left[item + ('Bucket' if filling else 'Bone')] = duplicate(parts[-1:])
    return left


def merge(objects, name, centre=None):
    """Joins objects into one mesh called name, centred on its own middle unless given another."""
    centre = centre or middle_of(objects)
    for obj in objects:
        obj.data = obj.data.copy()
        flatten(obj)
        bake(obj, centre)
        apply_modifiers(obj)
    bpy.ops.object.select_all(action='DESELECT')
    for obj in objects:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    if len(objects) > 1:
        bpy.ops.object.join()
    objects[0].name = objects[0].data.name = name
    return objects[0]


def carton(name):
    """The carton, shut, about its own middle: the lid on its hinge and an empty where each egg stands."""
    bottom, top, slots = CARTON[name]
    bottom, top, slots = bpy.data.objects[bottom], bpy.data.objects[top], [bpy.data.objects[slot] for slot in slots]
    centre = middle_of([bottom, top])
    places = [(obj, obj.matrix_world.translation - centre) for obj in [top] + slots]
    bake(top, top.matrix_world.translation.copy())
    bake(bottom, centre)
    for obj, place in places:
        obj.parent = None
        obj.matrix_world = Matrix.Translation(place)
    return [bottom, top] + slots


for name in wanted:
    relative, main_name, extras, joins = ITEMS[name]
    bpy.ops.wm.open_mainfile(filepath=str(source / 'Assets/Models' / (relative + '.blend')))
    if name in BOTTLES:
        kept = []
        for bottle, height in BOTTLES[name].items():
            whole, broken = bpy.data.objects[bottle], bpy.data.objects[bottle + 'Broken']
            points = [whole.matrix_world @ v.co for v in whole.data.vertices]
            low, high = (Vector([pick(p[i] for p in points) for i in range(3)]) for pick in (min, max))
            for obj, centre in ((whole, (low + high) / 2), (broken, (low + high) / 2 - Vector((0, BROKEN_BESIDE, 0)))):
                obj.data = obj.data.copy()
                bake(obj, centre)
                obj.data.transform(Matrix.Scale(height / (high - low).z, 4))
                kept.append(obj)
        export(relative, name, kept)
        continue
    food = next((meshes for path, meshes in FOOD.items() if path.split('/')[1] == name), None)
    if food:
        random.seed(FILL_SEED)
        kept = []
        for item, parts in food.items():
            objects = [bpy.data.objects[part] for part in parts]
            filling = FILLS[item]() if item in FILLS else []
            left = bitten(item, objects, filling) if item in BITES else {}
            bpy.context.view_layer.update()
            centre = middle_of(objects + filling)
            kept.append(merge(objects + filling, item))
            if item in SCALED:
                kept[-1].data.transform(Matrix.Scale(SCALED[item], 4))
            for state, remains in left.items():
                kept.append(merge(remains, state, None if state.endswith('Bone') else centre))
        if name in CARTON:
            kept += carton(name)
        export(relative, name, kept, {'MESH', 'EMPTY'} if name in CARTON else {'MESH'})
        continue
    main = bpy.data.objects[main_name]
    if name in STATES:
        copies = states(main, name)
        bpy.context.view_layer.update()
        points = [copies[0][1].matrix_world @ v.co for v in copies[0][1].data.vertices]
        centre = Vector([(min(p[i] for p in points) + max(p[i] for p in points)) / 2 for i in range(3)])
        top = top_of(copies[0][1])
        main.name = main_name + '_source'
        for state, copy in copies:
            bake(copy, centre + Vector((0, 0, top_of(copy) - top)))
            copy.name = state
        export(relative, name, [copy for _, copy in copies])
        continue
    # Mesh data shared with an unexported object (a toy gun) must not be rewritten under it.
    for obj in [main] + [bpy.data.objects[n] for n in extras + joins]:
        obj.data = obj.data.copy()
        flatten(obj)
        if obj.name in TURNED:
            obj.rotation_euler.x += radians(TURNED[obj.name])
            bpy.context.view_layer.update()
    points = [main.matrix_world @ v.co for v in main.data.vertices]
    centre = Vector([(min(p[i] for p in points) + max(p[i] for p in points)) / 2 for i in range(3)])
    if name in LOOK_OF:
        first = bpy.data.objects[LOOK_OF[name]]
        centre = middle_of([first]) + main.matrix_world.translation - first.matrix_world.translation
    kept = [main] + [bpy.data.objects[n] for n in extras]
    if name in FILLED_CUPS:
        centre.x = centre.y = 0
        kept += empty_cup(main, FILLED_CUPS[name])
    joined = [bpy.data.objects[n] for n in joins]
    for obj in kept + joined:
        bake(obj, centre)
    bpy.ops.object.select_all(action='DESELECT')
    if joined:
        for obj in [main] + joined:
            apply_modifiers(obj)
        bpy.ops.object.select_all(action='DESELECT')
        for obj in [main] + joined:
            obj.select_set(True)
        bpy.context.view_layer.objects.active = main
        bpy.ops.object.join()
    export(relative, name, kept)
