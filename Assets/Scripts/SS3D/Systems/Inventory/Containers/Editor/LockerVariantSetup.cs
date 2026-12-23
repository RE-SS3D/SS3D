#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor;
using UnityEditor;
using UnityEditor.Localization;
using UnityEditor.AddressableAssets;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;
using Object = UnityEngine.Object;
using AssetDatabase = UnityEditor.AssetDatabase;
using ItemDatabase = SS3D.Data.AssetDatabases.AssetDatabase;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>Builds placeable cabinets from the named bodies and hinged leaves in Lockers.fbx.</summary>
    internal static class LockerVariantSetup
    {
        internal const string Prefabs = "Assets/Content/WorldObjects/Furniture/Storage/Lockers/";
        private const string Tiles = "Assets/Content/Data/TileMap/Resources/Furniture/Storage/Lockers/";
        private const string Examine = "Assets/Content/Data/Examine/String/Furniture/Storage/Lockers/";
        private const string Model = "Assets/Art/Models/Furniture/Storage/Lockers.fbx";

        private record Variant(string Name, string Label, AccessLevel Access = AccessLevel.None,
            string Body = null, string Reinforcement = null, string ReinforcedDoor = null);

        private static readonly Variant[] Variants =
        {
            new("LockerArmory", "Armory Locker", AccessLevel.Armory),
            new("LockerAtmospherics", "Atmospherics Locker", AccessLevel.Engineering),
            new("LockerBiohazard", "Biohazard Locker"),
            new("LockerBiohazardCustodial", "Custodial Biohazard Locker", AccessLevel.Service),
            new("LockerBiohazardScience", "Science Biohazard Locker", AccessLevel.Science, "LockerBiohazardScience."),
            new("LockerBiohazardSecurity", "Security Biohazard Locker", AccessLevel.Security),
            new("LockerBiohazardVirology", "Virology Biohazard Locker", AccessLevel.Medical),
            new("LockerBomb", "Bomb Disposal Locker", AccessLevel.Security),
            new("LockerCargo", "Cargo Locker", AccessLevel.Cargo),
            new("LockerCE", "Chief Engineer's Locker", AccessLevel.Engineering | AccessLevel.Command),
            new("LockerChemistry", "Chemistry Locker", AccessLevel.Medical),
            new("LockerClown", "Clown's Locker"),
            new("LockerCMO", "Chief Medical Officer's Locker", AccessLevel.Medical | AccessLevel.Command),
            // /tg/ jcloset. Lockers.fbx has no body of its own for it, so it takes the purple wardrobe's.
            new("LockerCustodial", "Custodial Closet", Body: "LockerWardrobePurple"),
            new("LockerEngineering", "Engineering Locker", AccessLevel.Engineering),
            new("LockerEngineeringElectrical", "Electrical Supplies Locker", AccessLevel.Engineering),
            new("LockerEngineeringWelding", "Welding Supplies Locker", AccessLevel.Engineering),
            new("LockerEvidence", "Evidence Locker", AccessLevel.EvidenceLockup),
            new("LockerFire", "Fire Safety Locker"),
            new("LockerGenetics", "Genetics Locker", AccessLevel.Medical),
            new("LockerHOS", "Head of Security's Locker", AccessLevel.Security | AccessLevel.Command),
            new("LockerMedical", "Medical Locker", AccessLevel.Medical),
            new("LockerMime", "Mime's Locker"),
            new("LockerMining", "Mining Locker", AccessLevel.Cargo),
            new("LockerOxygen", "Oxygen Locker"),
            new("LockerQM", "Quartermaster's Locker", AccessLevel.Cargo | AccessLevel.Command),
            new("LockerRadiation", "Radiation Safety Locker"),
            new("LockerRD", "Research Director's Locker", AccessLevel.Science | AccessLevel.Command),
            new("LockerRobotics", "Robotics Locker", AccessLevel.Science),
            new("LockerScience", "Science Locker", AccessLevel.Science),
            new("LockerSurgery", "Surgery Locker", AccessLevel.Medical),
            new("LockerSyndicate", "Syndicate Locker"),
            new("LockerTools", "Tool Locker"),
            new("LockerVirology", "Virology Locker", AccessLevel.Medical),
            new("LockerWarden", "Warden's Locker", AccessLevel.Armory),
            new("LockerWardrobeBlack", "Black Wardrobe"),
            new("LockerWardrobeBlue", "Blue Wardrobe"),
            new("LockerWardrobeGreen", "Green Wardrobe"),
            new("LockerWardrobeGrey", "Grey Wardrobe"),
            new("LockerWardrobeOrange", "Orange Wardrobe"),
            new("LockerWardrobePurple", "Purple Wardrobe"),
            new("LockerWardrobeRainbow", "Rainbow Wardrobe"),
            new("LockerWardrobeRed", "Red Wardrobe"),
            new("LockerWardrobeWhite", "White Wardrobe"),
            new("LockerWardrobeYellow", "Yellow Wardrobe"),
            new("LockerFreezer", "Freezer", Body: "Freezer"),
            new("LockerReinforced", "Reinforced Locker", AccessLevel.Crew, "Locker", "LockerLock", "LockerDoorLock.001"),
            new("LockerFreezerReinforced", "Reinforced Freezer", AccessLevel.Crew, "Freezer", "FreezerLock", "FreezerDoorLock"),
        };

        internal static IEnumerable<string> Names => Variants.Select(variant => variant.Name);

        internal static int SetupAll()
        {
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(Model);
            Transform[] parts = model.GetComponentsInChildren<Transform>(true);
            ItemDatabase items = AssetDatabase.LoadAssetAtPath<ItemDatabase>("Assets/Content/Data/Databases/Items.asset");
            StringTable strings = (StringTable)LocalizationEditorSettings.GetStringTableCollection("Examine")
                .GetTable(new LocaleIdentifier("en"));
            int changed = 0;
            foreach (Variant variant in Variants)
            {
                if (SetupVariant(variant, parts, items, strings))
                {
                    changed++;
                }
            }

            if (changed > 0)
            {
                items.GenerateDatabaseCode();
                MapEditorCatalogSo catalog = AssetDatabase.LoadAssetAtPath<MapEditorCatalogSo>(MapEditorCatalogGeneration.CatalogPath);
                catalog.Entries = MapEditorCatalogGeneration.BuildEntries();
                EditorUtility.SetDirty(catalog);
                AssetDatabase.SaveAssets();
            }

            return changed;
        }

        private static bool SetupVariant(Variant variant, Transform[] parts, ItemDatabase items, StringTable strings)
        {
            string path = Prefabs + variant.Name + ".prefab";
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Transform body = FindPart(parts, variant.Body ?? variant.Name);
            Transform leaf = body.GetComponentsInChildren<MeshFilter>(true).Single(mesh => mesh.transform != body).transform;
            bool incompleteGeometry = prefab == null
                || prefab.transform.Find("Body").GetComponent<MeshFilter>().sharedMesh != body.GetComponent<MeshFilter>().sharedMesh;
            if (incompleteGeometry)
            {
                ExamineData examine = CreateExamine(variant, strings);
                prefab = SaveCabinet(variant, parts, body, leaf, examine, path, prefab == null);
            }

            string tilePath = Tiles + variant.Name + ".asset";
            if (AssetDatabase.LoadAssetAtPath<TileObjectSo>(tilePath) != null)
            {
                return incompleteGeometry;
            }

            string guid = AssetDatabase.AssetPathToGUID(path);
            AddressableAssetSettingsDefaultObject.Settings.CreateOrMoveEntry(guid, items.AssetGroup).address = path;
            items.Assets.TryAdd(guid, prefab);
            EditorUtility.SetDirty(items);
            string referencePath = ObjectAssetReference.ObjectAssetPath + variant.Name + ".asset";
            ObjectAssetReference reference = AssetDatabase.LoadAssetAtPath<ObjectAssetReference>(referencePath);
            if (reference == null)
            {
                reference = ObjectAssetReference.Create(prefab);
            }
            TileObjectSo tile = Object.Instantiate(AssetDatabase.LoadAssetAtPath<TileObjectSo>(Tiles + "Locker.asset"));
            tile.PrefabAsset = reference;
            AssetDatabase.CreateAsset(tile, tilePath);

            return true;
        }

        private static Transform FindPart(Transform[] parts, string name) =>
            parts.Single(part => part.name == name);

        private static GameObject SaveCabinet(Variant variant, Transform[] parts, Transform body, Transform leaf,
            ExamineData examine, string path, bool isNew)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(isNew ? Prefabs + "Locker.prefab" : path);
            try
            {
                root.name = variant.Name;
                Transform cabinet = root.transform.Find("Body");
                Transform door = root.transform.Find("Door");
                CopyMesh(body, cabinet);
                CopyMesh(leaf, door);
                door.localPosition = body.InverseTransformPoint(leaf.position);
                door.localRotation = Quaternion.Inverse(body.rotation) * leaf.rotation;
                FitCollision(root, door);

                GameObject lockLight = null;
                if (variant.Reinforcement != null)
                {
                    Transform hardware = FindPart(parts, variant.Reinforcement);
                    Transform latch = FindPart(parts, variant.ReinforcedDoor);
                    lockLight = MountReinforcement(cabinet, door, hardware, latch);
                }
                else if (variant.Access != AccessLevel.None)
                {
                    GameObject security = AssetDatabase.LoadAssetAtPath<GameObject>(Prefabs + "SecurityLocker.prefab");
                    Transform reference = security.GetComponent<Locker>().LockLight.transform;
                    Transform roundLock = Object.Instantiate(reference.parent.gameObject, door).transform;
                    roundLock.name = reference.parent.name;
                    lockLight = roundLock.GetChild(reference.GetSiblingIndex()).gameObject;
                }

                using SerializedObject locker = new(root.GetComponent<Locker>());
                locker.FindProperty("Lockable._value").boolValue = variant.Access != AccessLevel.None;
                locker.FindProperty("_requiredAccessBits").ulongValue = (ulong)variant.Access;
                locker.FindProperty("LockLight").objectReferenceValue = lockLight;
                locker.ApplyModifiedPropertiesWithoutUndo();

                using SerializedObject examinable = new(root.GetComponent<StructuralIntegrityExaminable>());
                examinable.FindProperty("key").objectReferenceValue = examine;
                examinable.ApplyModifiedPropertiesWithoutUndo();
                return PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // The FBX lays the two reinforcement kits out beside the cabinets. Mount each half on the piece it moves with.
        private static GameObject MountReinforcement(Transform cabinet, Transform door, Transform hardware, Transform latch)
        {
            Transform oldLight = door.Find("LockLight");
            if (oldLight != null)
            {
                Object.DestroyImmediate(oldLight.gameObject);
            }

            AddMesh("Reinforcement", hardware, cabinet);
            Transform mountedLatch = AddMesh("Reinforcement", latch, door);
            mountedLatch.localPosition = Quaternion.Inverse(door.localRotation)
                * (hardware.InverseTransformPoint(latch.position) - door.localPosition);
            mountedLatch.localRotation = Quaternion.Inverse(door.localRotation) * Quaternion.Inverse(hardware.rotation) * latch.rotation;

            Transform indicator = latch.GetChild(0);
            Transform light = AddMesh("LockLight", indicator, mountedLatch);
            light.SetLocalPositionAndRotation(indicator.localPosition, indicator.localRotation);
            light.GetComponent<MeshRenderer>().sharedMaterial =
                AssetDatabase.LoadAssetAtPath<Material>("Assets/Content/WorldObjects/World/Materials/LockerLight.mat");
            return light.gameObject;
        }

        private static Transform AddMesh(string name, Transform source, Transform parent)
        {
            Transform target = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)).transform;
            target.SetParent(parent, false);
            CopyMesh(source, target);
            return target;
        }

        private static void CopyMesh(Transform source, Transform target)
        {
            target.GetComponent<MeshFilter>().sharedMesh = source.GetComponent<MeshFilter>().sharedMesh;
            target.GetComponent<MeshRenderer>().sharedMaterials = source.GetComponent<MeshRenderer>().sharedMaterials;
        }

        private static void FitCollision(GameObject root, Transform door)
        {
            Bounds bounds = root.transform.Find("Body").GetComponent<MeshFilter>().sharedMesh.bounds;
            Bounds leaf = door.GetComponent<MeshFilter>().sharedMesh.bounds;
            BoxCollider collider = root.GetComponent<BoxCollider>();
            bounds.Encapsulate(door.localPosition + door.localRotation * leaf.min);
            bounds.Encapsulate(door.localPosition + door.localRotation * leaf.max);
            collider.center = bounds.center;
            collider.size = bounds.size;

            using SerializedObject swing = new(root.GetComponent<LockerDoor>());
            swing.FindProperty("_doorLength").floatValue = leaf.size.x;
            swing.ApplyModifiedPropertiesWithoutUndo();
        }

        private static ExamineData CreateExamine(Variant variant, StringTable strings)
        {
            string path = Examine + variant.Name + ".asset";
            ExamineData examine = AssetDatabase.LoadAssetAtPath<ExamineData>(path);
            if (examine != null)
            {
                return examine;
            }

            const string keyPrefix = "furniture.storage.lockers.";
            string key = keyPrefix + variant.Name.ToLowerInvariant();
            strings.AddEntry(key + ".name", variant.Label);
            strings.AddEntry(key + ".desc", "A cabinet for storing equipment.");
            EditorUtility.SetDirty(strings);
            EditorUtility.SetDirty(strings.SharedData);

            examine = Object.Instantiate(AssetDatabase.LoadAssetAtPath<ExamineData>(Examine + "Locker.asset"));
            examine.Name = new LocalizedString("Examine", key + ".name");
            examine.Description = new LocalizedString("Examine", key + ".desc");
            AssetDatabase.CreateAsset(examine, path);
            return examine;
        }
    }
}
#endif
