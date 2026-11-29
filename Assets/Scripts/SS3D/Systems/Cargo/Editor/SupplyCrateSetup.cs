#if UNITY_EDITOR
using FishNet.Object;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Audio;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.Inventory.Items;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Cargo.Editor
{
    /// <summary>
    /// Tier-B recipe for the supply crate item (cargo.md §5), run by <see cref="CargoContentPrefabRecipes"/>. The
    /// meshes come from <c>Tools/export_cargo.py</c> (<c>Crates.fbx</c>: the plain and the secure small crate). The
    /// prefab is a copy of the wirecutters item, re-skinned and given a <see cref="SupplyCrate"/>, a
    /// <see cref="Draggable"/> (too heavy to lift, so it is dragged like the Syndicate bomb) and a 6 x 4 storage
    /// that sits behind the crate's lid. Registered as an item (Items database, map editor item) so
    /// <c>ItemSubSystem.SpawnItemAtRest(id)</c> works. Idempotent.
    /// </summary>
    public static class SupplyCrateSetup
    {
        public const string Name = "SupplyCrate";
        public const string PrefabPath = "Assets/Content/WorldObjects/Items/Functional/Storage/Objects/Crates/SupplyCrate.prefab";

        private const string Template = "Assets/Content/WorldObjects/Items/Functional/Tools/Engineering/Wirecutters.prefab";
        private const string Art = "Assets/Art/Models/Furniture/Storage/";
        private const string Model = Art + "Crates.fbx";
        private const string MapItemFolder = "Assets/Content/Data/TileMap/Resources/Items/Functional/Storage";
        private const string ExaminePath = "Assets/Content/Data/Examine/String/Items/Functional/Storage/SupplyCrate.asset";

        // Keep these in step with ItemSizeWeightTable ("Functional/Storage/Objects/Crates/SupplyCrate").
        private const float Weight = 60f;
        private const float OpenLidDegrees = 110f;

        public static ObjectAssetReference SetupAll()
        {
            DB.ImportAsset(Model, ImportAssetOptions.ForceSynchronousImport);
            Material[] materials = null;
            Mesh body = Bake("CrateSmall", false, out _, ref materials);
            Mesh secureBody = Bake("CrateSecuritySmall", false, out _, ref materials);
            Mesh lid = Bake("CrateSmallLid", true, out Vector3 lidOffset, ref materials);
            Mesh secureLid = Bake("CrateSecuritySmallLid", true, out _, ref materials);
            Mesh latch = Bake("CrateSmallLock", true, out Vector3 latchOffset, ref materials);
            Mesh idLock = Bake("CrateSecuritySmallLock", true, out Vector3 idLockOffset, ref materials);

            ObjectAssetReference reference = CargoRecipeKit.RegisterPrefab(Template, PrefabPath, Name);
            GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                root.name = Name;
                // Keeps the template's grip transform; drops every other child, so a rerun rebuilds Lid, Latch, IdLock and Storage.
                ImportedItemPrefab.ReplaceVisual(root, body, materials, "Attachment");

                Bounds bounds = body.bounds;
                bounds.Encapsulate(new Bounds(lidOffset + lid.bounds.center, lid.bounds.size));
                BoxCollider box = root.GetComponent<BoxCollider>();
                box.center = bounds.center;
                box.size = bounds.size;
                Transform grip = ImportedItemPrefab.EnsureChild(root, "Attachment");
                grip.localPosition = bounds.center;
                grip.localRotation = Quaternion.identity;

                Transform lidChild = ImportedItemPrefab.EnsureMeshChild(root, "Lid", lid, materials, lidOffset);
                ImportedItemPrefab.EnsureMeshChild(root, "Latch", latch, materials, latchOffset);
                Transform idLockChild = ImportedItemPrefab.EnsureMeshChild(root, "IdLock", idLock, materials, idLockOffset);
                idLockChild.gameObject.SetActive(false);

                AttachedContainer storage = BuildStorage(root);
                ImportedItemPrefab.SetItem(root, reference, "Supply crate", Weight, grip, Vector3.zero, false, null);
                ConfigureItem(root);
                ConfigureCrate(root, storage, lidChild, lid, secureBody, secureLid, latchOffset, lidOffset);

                if (!root.TryGetComponent(out AuthLogDeviceBehaviour log))
                {
                    log = root.AddComponent<AuthLogDeviceBehaviour>();
                }

                SerializedObject logSo = new(log);
                logSo.FindProperty("_deviceId").stringValue = Name;
                logSo.ApplyModifiedPropertiesWithoutUndo();

                SerializedObject noisy = new(root.GetComponent<NoisyCollision>());
                noisy.FindProperty("_material").enumValueIndex = (int)ItemCollisionMaterial.HeavyMetal;
                noisy.ApplyModifiedPropertiesWithoutUndo();

                ImportedItemPrefab.WireExamine(root, "items.storage.supply_crate", ExaminePath, "Supply crate",
                    "A crate of supplies from the off-station supplier, with a packing slip that lists what is inside. "
                    + "It is too heavy to lift, so push or drag it where it is wanted. A plain crate is pried open with a "
                    + "crowbar; one with a keypad lock opens for an ID with the right access. Once it is open, its contents "
                    + "can be taken out or put back.");

                StorageContainerPrefabSetup.RebuildNetworkBehaviours(root.GetComponent<NetworkObject>());
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            ImportedItemPrefab.Register(reference, PrefabPath, Name, MapItemFolder);
            DB.SaveAssets();
            return reference;
        }

        private static Mesh Bake(string name, bool centre, out Vector3 offset, ref Material[] materials)
        {
            Mesh mesh = ImportedItemPrefab.BakeMesh(Model, name, Art + name + "Mesh.asset", centre, out offset,
                out Material[] source);

            // Every crate part has one Palette05 slot.
            materials ??= ImportedItemPrefab.PaletteMaterials(source);
            return mesh;
        }

        /// <summary>
        /// A 6 x 4 grid that takes anything up to Huge, so every pack fits (the biggest has 12 items), behind the
        /// crate's <see cref="IStorageAccessGate"/>: not openable itself, so its Store and View interactions
        /// show whenever the lid is up.
        /// </summary>
        private static AttachedContainer BuildStorage(GameObject root)
        {
            GameObject storageObject = new("Storage");
            storageObject.transform.SetParent(root.transform, false);
            AttachedContainer storage = storageObject.AddComponent<AttachedContainer>();
            SerializedObject so = new(storage);
            so.FindProperty("_automaticContainerSetUp").boolValue = true;
            so.FindProperty("_hasUi").boolValue = true;
            so.FindProperty("_displayAsSlotInUI").boolValue = false;
            so.FindProperty("_isInteractive").boolValue = true;
            so.FindProperty("_isOpenable").boolValue = false;
            so.FindProperty("_onlyStoreWhenOpen").boolValue = false;
            so.FindProperty("_openWhenContainerViewed").boolValue = false;
            so.FindProperty("_hasCustomInteraction").boolValue = false;
            so.FindProperty("_attachItems").boolValue = true;
            so.FindProperty("_hideItems").boolValue = true;
            so.FindProperty("_maxDistance").floatValue = 5f;
            so.FindProperty("_size").vector2IntValue = new Vector2Int(6, 4);
            so.FindProperty("_type").intValue = (int)ContainerType.None;
            so.FindProperty("_startFilter").objectReferenceValue = null;
            so.FindProperty("_maxSizeClass").enumValueIndex = (int)SizeClass.Huge;
            so.FindProperty("_maxWeight").floatValue = 200f;
            so.ApplyModifiedPropertiesWithoutUndo();

            if (!root.TryGetComponent(out ContainerInteractive interactive))
            {
                interactive = root.AddComponent<ContainerInteractive>();
            }

            SerializedObject storageSo = new(storage);
            storageSo.FindProperty("ContainerInteractive").objectReferenceValue = interactive;
            storageSo.ApplyModifiedPropertiesWithoutUndo();
            SerializedObject interactiveSo = new(interactive);
            interactiveSo.FindProperty("attachedContainer").objectReferenceValue = storage;
            interactiveSo.ApplyModifiedPropertiesWithoutUndo();
            return storage;
        }

        /// <summary>Huge and too heavy to lift; dragged like the Syndicate bomb.</summary>
        private static void ConfigureItem(GameObject root)
        {
            SerializedObject item = new(root.GetComponent<Item>());
            item.FindProperty("_sizeClass").enumValueIndex = (int)SizeClass.Huge;
            item.FindProperty("_tooHeavyToLift").boolValue = true;
            item.ApplyModifiedPropertiesWithoutUndo();
            root.GetComponent<Rigidbody>().mass = Weight;
            if (!root.TryGetComponent(out Draggable _))
            {
                root.AddComponent<Draggable>();
            }
        }

        /// <summary>
        /// Wires <see cref="SupplyCrate"/> to its parts and works out the open lid pose. The lid hinges along its edge
        /// away from the lock plate (the crate's front), swinging up and back about 110 degrees.
        /// </summary>
        private static void ConfigureCrate(GameObject root, AttachedContainer storage, Transform lidChild, Mesh lid,
            Mesh secureBody, Mesh secureLid, Vector3 latchOffset, Vector3 lidOffset)
        {
            float backSide = latchOffset.z >= 0f ? -1f : 1f;
            Vector3 size = lid.bounds.size;
            Vector3 hinge = lidOffset + new Vector3(0f, -size.y / 2f, backSide * size.z / 2f);
            Quaternion open = Quaternion.Euler(OpenLidDegrees * backSide, 0f, 0f);
            Vector3 openPosition = hinge + (open * (lidOffset - hinge));

            if (!root.TryGetComponent(out SupplyCrate crate))
            {
                crate = root.AddComponent<SupplyCrate>();
            }

            SerializedObject so = new(crate);
            so.FindProperty("_storage").objectReferenceValue = storage;
            so.FindProperty("_body").objectReferenceValue = root.GetComponent<MeshFilter>();
            so.FindProperty("_lid").objectReferenceValue = lidChild;
            so.FindProperty("_lidMesh").objectReferenceValue = lidChild.GetComponent<MeshFilter>();
            so.FindProperty("_secureBodyMesh").objectReferenceValue = secureBody;
            so.FindProperty("_secureLidMesh").objectReferenceValue = secureLid;
            so.FindProperty("_latch").objectReferenceValue = root.transform.Find("Latch").gameObject;
            so.FindProperty("_idLock").objectReferenceValue = root.transform.Find("IdLock").gameObject;
            so.FindProperty("_lidOpenPosition").vector3Value = openPosition;
            so.FindProperty("_lidOpenEuler").vector3Value = new Vector3(OpenLidDegrees * backSide, 0f, 0f);
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
#endif
