#if UNITY_EDITOR
using System.Linq;
using FishNet.Object;
using SS3D.Data.AssetDatabases;
using SS3D.Editor.PrefabKit;
using SS3D.Systems.Audio;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile.MapEditor;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization.Tables;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Combat.Editor
{
    /// <summary>
    /// Repeatable import of the debug double-barrel shotgun and its shells (design combat.md §3) from the FBX that
    /// Tools/export_double_barrel_shotgun.py writes: the stock on the gun's root, the barrels as a child at the model's hinge
    /// (<see cref="BreakActionShotgun"/> turns them to break it open), a live and a fired shell drawn in each chamber, the M4's gun
    /// behaviour with its own profile, and a live and a spent shell item. The items go into the Items database, Addressables,
    /// FishNet's prefabs and the map editor's palette (the catalog is rebuilt), but into no loot table, vendor or map. Re-running
    /// keeps hand-tuned parts: the grip, the chamber shells' places, the feel on the prefab and the holds. Registered by <see cref="RangedPrefabSetup"/>.
    /// </summary>
    public static class DoubleBarrelShotgunPrefabSetup
    {
        public const string GunName = "DoubleBarrelShotgun";
        public const string ShellName = "ShotgunShell";
        public const string SpentShellName = "ShotgunShellSpent";
        public const string GunPath = Weapons + GunName + ".prefab";
        public const string ShellPath = Weapons + ShellName + ".prefab";
        public const string SpentShellPath = Weapons + SpentShellName + ".prefab";

        private const string Weapons = "Assets/Content/WorldObjects/Items/Weapons/";
        /// <summary>The bare item the shells start from.</summary>
        private const string Doodad = "Assets/Content/WorldObjects/Items/Doodad.prefab";
        private const string Model = "Assets/Art/Models/Items/Weapons/Ranged/Physical/Shotguns/DoubleBarrelShotgun.fbx";
        private const string Sounds = "Assets/Art/Sound/Items/Weapons/Firearms/TG/";
        private const string ExamineData = "Assets/Content/Data/Examine/String/Items/Weapons/";
        private const string Poses = "Assets/Content/WorldObjects/Entities/Humanoids/Human/HeldItemPoses.asset";
        private const string MapItemFolder = "Assets/Content/Data/TileMap/Resources/Items/Weapons";
        private const string BarrelsName = "DoubleBarrelShotgunBarrel";

        /// <summary>The rifle whose holds the shotgun starts from, moved to its grip (the owner tunes them in the hold editor).</summary>
        private const string HoldSource = Weapons + "M16A1.prefab";

        /// <summary>Half the distance between the two bores, in metres, measured on the model's breech face.</summary>
        private const float BoreHalfSpacing = 0.031f;

        /// <summary>How far a chambered shell's rim stands proud of the breech face, in metres.</summary>
        private const float RimProud = 0.0025f;

        /// <summary>Where the hand holds it: the stock's wrist behind the trigger guard, in the gun's frame.</summary>
        private static readonly Vector3 Wrist = new(0f, -0.02f, -0.265f);

        /// <summary>The chamber shells, first barrel (the right one, fired first) first.</summary>
        private static readonly string[] ChamberNames = { "ChamberShellRight", "ChamberShellLeft" };

        private static readonly string[] SoundClips = { "ShotgunShot", "ShotgunInsertShell", "ShotgunRack" };

        /// <summary>The hold library's lists that name an item (<see cref="HeldItemPoseLibrary"/>).</summary>
        private static readonly string[] HoldLists =
        {
            "_poses", "_oneHandedPoses", "_throwGrips", "_pointGrips", "_throwUnderGrips", "_handPoses", "_dualWield",
        };

        public static int SetupAll()
        {
            foreach (string clip in SoundClips)
            {
                ImportedItemPrefab.RegisterSound(Sounds + clip + ".ogg");
            }

            GameObject model = DB.LoadAssetAtPath<GameObject>(Model);
            if (model == null)
            {
                Debug.LogError($"[DoubleBarrelShotgunPrefabSetup] Missing {Model}; run Tools/export_double_barrel_shotgun.py");
                return 0;
            }

            MeshFilter shell = Filter(model, ShellName);
            Material[] palette = ImportedItemPrefab.PaletteMaterials(shell.GetComponent<MeshRenderer>().sharedMaterials);
            ObjectAssetReference spent = BuildShell(SpentShellPath, SpentShellName, false, Filter(model, SpentShellName).sharedMesh, palette,
                "Spent shotgun shell", "An empty shotgun shell, still warm. It smells of powder.");
            BuildShell(ShellPath, ShellName, true, shell.sharedMesh, palette, "Shotgun shell",
                "A buckshot shell for the debug double-barreled shotgun. Use it on the gun while it is broken open, or hold it in your "
                + "other hand and use the gun.");
            BuildGun(model, palette, spent);
            CopyHolds(DB.LoadAssetAtPath<GameObject>(GunPath));
            UpsertExamineKeys();
            // The map editor palette is baked into an asset; a drift test compares it to the item assets.
            MapEditorCatalogSo catalog = DB.LoadAssetAtPath<MapEditorCatalogSo>(MapEditorCatalogGeneration.CatalogPath);
            catalog.Entries = MapEditorCatalogGeneration.BuildEntries();
            EditorUtility.SetDirty(catalog);
            DB.SaveAssets();
            return 1;
        }

        private static ObjectAssetReference BuildShell(string path, string name, bool live, Mesh mesh, Material[] palette,
            string displayName, string description)
        {
            bool isNew = DB.LoadAssetAtPath<GameObject>(path) == null;
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(Doodad, path, name);
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                root.name = name;
                ImportedItemPrefab.ReplaceVisual(root, mesh, palette, "Attachment");
                Transform grip = ImportedItemPrefab.EnsureChild(root, "Attachment");
                if (isNew)
                {
                    // Held round its middle; the doodad's grip is off to one side.
                    grip.localPosition = Vector3.zero;
                    grip.localRotation = Quaternion.identity;
                }

                // Lying on its side, the round shell's long axis (Z) along the floor.
                ImportedItemPrefab.SetItem(root, reference, displayName, 0.1f, grip, Vector3.zero, false, null);
                ApplySizeAndWeight(root, path);
                // The doodad's icon framing (SS3D.Utils, by name: this assembly doesn't reference it) fits the doodad: without one,
                // the icon frames the shell's own bounds.
                Component framing = root.GetComponent("IconFraming");
                if (framing != null)
                {
                    Object.DestroyImmediate(framing);
                }

                SerializedObject shellState = new(EnsureComponent<ShotgunShell>(root));
                shellState.FindProperty("_live").boolValue = live;
                shellState.ApplyModifiedPropertiesWithoutUndo();
                SetCollisionMaterial(root, ItemCollisionMaterial.Plastic);
                ImportedItemPrefab.WireExamine(root, "items.weapons." + name.ToLowerInvariant(), ExamineData + name + ".asset",
                    displayName, description);
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            ImportedItemPrefab.Register(reference, path, name, MapItemFolder);
            RegisterNetworkPrefab(path);
            return reference;
        }

        private static void BuildGun(GameObject model, Material[] palette, ObjectAssetReference spentShell)
        {
            MeshFilter bodyFilter = Filter(model, GunName);
            MeshFilter barrelsFilter = Filter(model, BarrelsName);
            Mesh body = bodyFilter.sharedMesh;
            Mesh barrels = barrelsFilter.sharedMesh;
            Mesh shell = Filter(model, ShellName).sharedMesh;
            Mesh spentShellMesh = Filter(model, SpentShellName).sharedMesh;
            // The barrels' origin is the artist's hinge; the stock's frame is the gun's.
            Vector3 hinge = bodyFilter.transform.InverseTransformPoint(barrelsFilter.transform.position);
            Quaternion barrelsTurn = Quaternion.Inverse(bodyFilter.transform.rotation) * barrelsFilter.transform.rotation;
            if (Quaternion.Angle(barrelsTurn, Quaternion.identity) > 0.1f
                || Mathf.Abs(bodyFilter.transform.lossyScale.x - 1f) > 0.001f
                || Mathf.Abs(barrelsFilter.transform.lossyScale.x - 1f) > 0.001f)
            {
                // The prefab draws the meshes at scale 1, unturned: a turned or scaled node in the model would be lost.
                Debug.LogWarning($"[DoubleBarrelShotgunPrefabSetup] {Model}: the barrels are turned {barrelsTurn.eulerAngles} from the stock, "
                    + $"scales {bodyFilter.transform.lossyScale.x} and {barrelsFilter.transform.lossyScale.x}; the prefab expects none");
            }

            bool isNew = DB.LoadAssetAtPath<GameObject>(GunPath) == null;
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(Weapons + "M4.prefab", GunPath, GunName);
            GameObject root = PrefabUtility.LoadPrefabContents(GunPath);
            try
            {
                root.name = GunName;
                ImportedItemPrefab.ReplaceVisual(root, body, palette, "Attachment", "Muzzle", BarrelsName);
                // One box round the stock and the shut barrels.
                Bounds whole = body.bounds;
                whole.Encapsulate(new Bounds(barrels.bounds.center + hinge, barrels.bounds.size));
                BoxCollider box = root.GetComponent<BoxCollider>();
                box.center = whole.center;
                box.size = whole.size;

                Transform barrelsChild = ImportedItemPrefab.EnsureMeshChild(root, BarrelsName, barrels, palette, hinge);
                Transform[] chambers = new Transform[ChamberNames.Length];
                Renderer[] spentChambers = new Renderer[ChamberNames.Length];
                for (int barrel = 0; barrel < ChamberNames.Length; barrel++)
                {
                    // The first barrel is the right one (+X); the shell's brass end (its -Z) sits at the breech face.
                    float side = barrel == 0 ? 1f : -1f;
                    Vector3 chamber = new(barrels.bounds.center.x + (side * BoreHalfSpacing), barrels.bounds.center.y,
                        barrels.bounds.min.z + shell.bounds.extents.z - RimProud);
                    chambers[barrel] = EnsureTunedMeshChild(barrelsChild, ChamberNames[barrel], shell, palette, chamber);
                    // The fired shell, longer at its opened crimp, with its brass end where the live shell's is.
                    Vector3 brassToBrass = new(0f, 0f, spentShellMesh.bounds.extents.z - shell.bounds.extents.z);
                    spentChambers[barrel] = EnsureTunedMeshChild(chambers[barrel], "Spent", spentShellMesh, palette, brassToBrass)
                        .GetComponent<Renderer>();
                }

                Transform grip = ImportedItemPrefab.EnsureChild(root, "Attachment");
                Transform muzzle = ImportedItemPrefab.EnsureChild(root, "Muzzle");
                // Between the two bores, at the barrels' end: the model points them down Blender -Y, which the export turns into +Z.
                muzzle.localPosition = hinge + new Vector3(barrels.bounds.center.x, barrels.bounds.center.y, barrels.bounds.max.z);
                muzzle.localRotation = Quaternion.identity;
                RangedPrefabSetup.PlaceGrip(isNew, grip, Wrist, muzzle);
                // Lying on its side like the C-20r: the thin X axis ends up vertical. The icon shows the side profile.
                ImportedItemPrefab.SetItem(root, reference, "Double-barreled shotgun", 3.4f, grip, new Vector3(0f, 0f, 90f), false,
                    Vector3.zero);
                ApplySizeAndWeight(root, GunPath);
                RangedPrefabSetup.Configure(root, RangedWeaponProfile.DoubleBarrelShotgun);
                // Configure leaves the fire selector alone, and the M4 it was copied from has one.
                SerializedObject weapon = new(root.GetComponent<RangedWeaponItemExtension>());
                weapon.FindProperty("_profile.HasAutoFire").boolValue = RangedWeaponProfile.DoubleBarrelShotgun.HasAutoFire;
                weapon.ApplyModifiedPropertiesWithoutUndo();
                // Its shells stay in the barrels until it is broken open, and BreakActionShotgun shows what is in them.
                RemoveComponent<CasingEjector>(root);
                RemoveComponent<RangedWeaponRoundsReadout>(root);
                if (isNew)
                {
                    TuneFeel(root);
                }

                SerializedObject action = new(EnsureComponent<BreakActionShotgun>(root));
                action.FindProperty("_barrels").objectReferenceValue = barrelsChild;
                SerializedProperty shells = action.FindProperty("_chamberShells");
                shells.arraySize = chambers.Length;
                for (int barrel = 0; barrel < chambers.Length; barrel++)
                {
                    shells.GetArrayElementAtIndex(barrel).objectReferenceValue = chambers[barrel];
                }

                SerializedProperty spentShells = action.FindProperty("_chamberSpentShells");
                spentShells.arraySize = spentChambers.Length;
                for (int barrel = 0; barrel < spentChambers.Length; barrel++)
                {
                    spentShells.GetArrayElementAtIndex(barrel).objectReferenceValue = spentChambers[barrel];
                }

                action.FindProperty("_spentShell").objectReferenceValue = spentShell;
                action.ApplyModifiedPropertiesWithoutUndo();
                EnsureComponent<ShotgunBlast>(root);
                SetCollisionMaterial(root, ItemCollisionMaterial.Metal);
                ImportedItemPrefab.WireExamine(root, "items.weapons.doublebarrelshotgun", ExamineData + GunName + ".asset",
                    "Double-barreled shotgun",
                    "A true classic, here as a debug weapon: a shell in each barrel, one per trigger pull. Use it to break it open, "
                    + "again to load a shell from your other hand, and again to shut it.");
                PrefabUtility.SaveAsPrefabAsset(root, GunPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            ImportedItemPrefab.Register(reference, GunPath, GunName, MapItemFolder);
            RegisterNetworkPrefab(GunPath);
        }

        /// <summary>
        /// The shooter's side of the shot, written once when the prefab is made (then tuned on the prefab): a strong view kick and
        /// a short shake, three and a half times a rifle's body recoil, a brighter flash. The push back and the gib chance are
        /// <see cref="ShotgunBlast"/>'s own defaults, written as it is added.
        /// </summary>
        private static void TuneFeel(GameObject root)
        {
            SerializedObject effects = new(EnsureComponent<ShotEffects>(root));
            effects.FindProperty("_cameraKick").floatValue = 3.5f;
            effects.FindProperty("_cameraKickSeconds").floatValue = 0.16f;
            effects.FindProperty("_cameraShake").floatValue = 0.05f;
            effects.FindProperty("_cameraShakeSeconds").floatValue = 0.14f;
            effects.FindProperty("_bodyKick").floatValue = 3.5f;
            effects.FindProperty("_lightIntensity").floatValue = 6f;
            effects.FindProperty("_lightRange").floatValue = 5f;
            effects.FindProperty("_lightSeconds").floatValue = 0.06f;
            effects.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// Starts the shotgun's holds (two-handed aim, hip, throws, hand poses) as copies of the M16A1's, with the hands moved by
        /// the difference between the two guns' grips. Only while the library has none for the shotgun: the owner's own stay.
        /// </summary>
        private static void CopyHolds(GameObject gun)
        {
            HeldItemPoseLibrary library = DB.LoadAssetAtPath<HeldItemPoseLibrary>(Poses);
            GameObject source = DB.LoadAssetAtPath<GameObject>(HoldSource);
            if (library == null || source == null || gun == null)
            {
                Debug.LogWarning("[DoubleBarrelShotgunPrefabSetup] No hold library or source rifle: the shotgun keeps no copied holds");
                return;
            }

            Matrix4x4 move = InRoot(gun.GetComponent<Item>().AttachmentPoint) * InRoot(source.GetComponent<Item>().AttachmentPoint).inverse;
            SerializedObject serialized = new(library);
            bool changed = false;
            foreach (string list in HoldLists)
            {
                SerializedProperty entries = serialized.FindProperty(list);
                if (entries == null || !entries.isArray || Holds(entries, gun))
                {
                    continue;
                }

                for (int i = entries.arraySize - 1; i >= 0; i--)
                {
                    if (entries.GetArrayElementAtIndex(i).FindPropertyRelative("Item").objectReferenceValue != source)
                    {
                        continue;
                    }

                    entries.InsertArrayElementAtIndex(i);
                    SerializedProperty copy = entries.GetArrayElementAtIndex(i + 1);
                    copy.FindPropertyRelative("Item").objectReferenceValue = gun;
                    MoveGrip(copy.FindPropertyRelative("Primary"), move);
                    MoveGrip(copy.FindPropertyRelative("Secondary"), move);
                    MoveGrip(copy.FindPropertyRelative("Grip"), move);
                    // A chest- or root-anchored hold places the item: its grip stays where the rifle's was.
                    MoveGrip(copy.FindPropertyRelative("ItemPlacement"), move.inverse, false);
                    changed = true;
                }
            }

            if (changed)
            {
                serialized.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(library);
            }
        }

        private static bool Holds(SerializedProperty entries, GameObject item)
        {
            for (int i = 0; i < entries.arraySize; i++)
            {
                if (entries.GetArrayElementAtIndex(i).FindPropertyRelative("Item").objectReferenceValue == item)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// A pose (<see cref="HandGrip"/>) moved by <paramref name="move"/>: before it (a hand in the item's frame) or, when
        /// <paramref name="before"/> is false, after it (the item in the chest's frame).
        /// </summary>
        private static void MoveGrip(SerializedProperty grip, Matrix4x4 move, bool before = true)
        {
            // A hand pose's "Secondary" is a flag, not a grip.
            SerializedProperty position = grip?.FindPropertyRelative("Position");
            SerializedProperty rotation = grip?.FindPropertyRelative("Rotation");
            if (position == null || rotation == null)
            {
                return;
            }

            Matrix4x4 pose = Matrix4x4.TRS(position.vector3Value, Quaternion.Euler(rotation.vector3Value), Vector3.one);
            Matrix4x4 moved = before ? move * pose : pose * move;
            position.vector3Value = moved.GetPosition();
            rotation.vector3Value = moved.rotation.eulerAngles;
        }

        private static Matrix4x4 InRoot(Transform transform) => transform.root.worldToLocalMatrix * transform.localToWorldMatrix;

        /// <summary>The examine lines' English text (<see cref="ExamineWeaponKeys"/>); the code's fallbacks say the same.</summary>
        private static void UpsertExamineKeys()
        {
            StringTableCollection collection = LocalizationEditorSettings.GetStringTableCollection("Examine");
            if (collection == null || collection.GetTable(new UnityEngine.Localization.LocaleIdentifier("en")) is not StringTable table)
            {
                Debug.LogWarning("[DoubleBarrelShotgunPrefabSetup] No English Examine table: the shell lines use their fallbacks");
                return;
            }

            table.AddEntry(ExamineWeaponKeys.Shells, ExamineWeaponKeys.ShellsFallback);
            table.AddEntry(ExamineWeaponKeys.BrokenOpen, ExamineWeaponKeys.BrokenOpenFallback);
            EditorUtility.SetDirty(table);
            EditorUtility.SetDirty(table.SharedData);
        }

        private static MeshFilter Filter(GameObject model, string name) =>
            model.GetComponentsInChildren<MeshFilter>(true).Single(filter => filter.name == name);

        /// <summary>A child drawing <paramref name="mesh"/>, placed at <paramref name="localPosition"/> only when it is made.</summary>
        private static Transform EnsureTunedMeshChild(Transform parent, string name, Mesh mesh, Material[] materials, Vector3 localPosition)
        {
            Transform child = parent.Find(name);
            if (child == null)
            {
                child = new GameObject(name).transform;
                child.SetParent(parent, false);
                child.localPosition = localPosition;
                child.localRotation = Quaternion.identity;
            }

            if (!child.TryGetComponent(out MeshFilter filter))
            {
                filter = child.gameObject.AddComponent<MeshFilter>();
            }

            filter.sharedMesh = mesh;
            if (!child.TryGetComponent(out MeshRenderer renderer))
            {
                renderer = child.gameObject.AddComponent<MeshRenderer>();
            }

            renderer.sharedMaterials = materials;
            renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            return child;
        }

        /// <summary>Size and weight from <see cref="ItemSizeWeightTable"/>, the one place they are kept.</summary>
        private static void ApplySizeAndWeight(GameObject root, string path)
        {
            ItemSizeWeightTable.Entry entry = ItemSizeWeightTable.Entries.Single(e => e.PrefabPath == path);
            SerializedObject item = new(root.GetComponent<Item>());
            item.FindProperty("_weight").floatValue = entry.Weight;
            item.FindProperty("_sizeClass").enumValueIndex = (int)entry.Size;
            item.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>The collision sound, as <c>AudioContentPrefabRecipes</c> lists it for the item.</summary>
        private static void SetCollisionMaterial(GameObject root, ItemCollisionMaterial material)
        {
            SerializedObject noisy = new(EnsureComponent<NoisyCollision>(root));
            noisy.FindProperty("_material").enumValueIndex = (int)material;
            noisy.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Lists the prefab in FishNet's spawnable prefabs, with the asset path hash FishNet itself would give it.</summary>
        private static void RegisterNetworkPrefab(string path)
        {
            GameObject prefab = DB.LoadAssetAtPath<GameObject>(path);
            if (prefab == null || !prefab.TryGetComponent(out NetworkObject networkObject)
                || !NetworkPrefabRegistration.Register(networkObject))
            {
                Debug.LogError($"[DoubleBarrelShotgunPrefabSetup] Could not add {path} to {NetworkPrefabRegistration.DefaultPrefabObjectsPath}");
            }
        }

        private static T EnsureComponent<T>(GameObject root) where T : Component =>
            root.TryGetComponent(out T component) ? component : root.AddComponent<T>();

        private static void RemoveComponent<T>(GameObject root) where T : Component
        {
            if (root.TryGetComponent(out T component))
            {
                Object.DestroyImmediate(component);
            }
        }
    }
}
#endif
