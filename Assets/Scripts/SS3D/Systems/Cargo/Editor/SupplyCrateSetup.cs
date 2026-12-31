#if UNITY_EDITOR
using System;
using FishNet.Component.Transforming;
using FishNet.Object;
using FishNet.Observing;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Furniture;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Selection;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Cargo.Editor
{
    /// <summary>
    /// Tier-B recipe for the supply crate (cargo.md §5), run by <see cref="CargoContentPrefabRecipes"/>: the
    /// one-tile crate, able to wear any <see cref="SupplyCrateStyle"/>. The meshes come from <c>Tools/export_cargo.py</c>
    /// (<c>Crates.fbx</c>: Eiko's crates, every style with its secure lid; the large models are exported too but not
    /// used yet). The crate is furniture, as a locker is: a tile object with a solid box on a kinematic body, which
    /// people and creatures walk into, and a <see cref="Draggable"/> that drags and shoves it. It takes the upper
    /// furniture layer, so it stands on a cargo pad (<see cref="SupplyCrateSpawner"/>). A fresh prefab starts as a
    /// copy of a vending machine stripped to a bare placed object. The body is drawn by a child pivoted at its base,
    /// so it can squash and stretch while the root's collider stays put. Idempotent.
    /// </summary>
    public static class SupplyCrateSetup
    {
        public const string Name = "SupplyCrate";
        public const string PrefabPath = Folder + Name + ".prefab";

        private const string Folder = "Assets/Content/WorldObjects/Furniture/Storage/Crates/";
        private const string Template = "Assets/Content/WorldObjects/Furniture/Machines/Vendors/VendorHotDrinks.prefab";
        private const string Art = "Assets/Art/Models/Furniture/Storage/";
        private const string Model = Art + "Crates.fbx";
        private const string MeshFolder = Art + "Crates/";
        public const string TileAssetPath = "Assets/Content/Data/TileMap/Resources/Furniture/Storage/Crates/" + Name + ".asset";
        private const string ExamineFolder = "Assets/Content/Data/Examine/String/Items/Functional/Storage/";

        // The fallback: a crate names its own style when examined (SupplyCrate.Describe).
        private const string Description = "A supply crate. Too heavy to pick up.";

        private const float Mass = 60f;
        private const string ModelSize = "Small";

        private sealed class Materials
        {
            public Material Palette;
            public Material GreenLit;
            public Material GreenDark;
            public Material RedLit;
            public Material RedDark;
        }

        public static ObjectAssetReference SetupAll()
        {
            DB.ImportAsset(Model, ImportAssetOptions.ForceSynchronousImport);
            if (!DB.IsValidFolder(MeshFolder.TrimEnd('/')))
            {
                DB.CreateFolder(Art.TrimEnd('/'), "Crates");
            }

            Materials materials = new()
            {
                Palette = CargoRecipeKit.PaletteMaterial(),
                GreenLit = CargoRecipeKit.FlatMaterial(MeshFolder + "CrateLightGreenLit.mat", new Color(0.25f, 1f, 0.3f), new Color(0.3f, 2.4f, 0.4f)),
                GreenDark = CargoRecipeKit.FlatMaterial(MeshFolder + "CrateLightGreenDark.mat", new Color(0.04f, 0.16f, 0.06f), null),
                RedLit = CargoRecipeKit.FlatMaterial(MeshFolder + "CrateLightRedLit.mat", new Color(1f, 0.15f, 0.1f), new Color(2.4f, 0.2f, 0.12f)),
                RedDark = CargoRecipeKit.FlatMaterial(MeshFolder + "CrateLightRedDark.mat", new Color(0.18f, 0.03f, 0.03f), null),
            };

            SupplyCrateLook[] looks = BakeLooks(ModelSize);
            SupplyCrateLook plain = Array.Find(looks, l => l.Style == SupplyCrateStyle.Plain);
            Material[] bodyMaterials = { materials.Palette };

            ObjectAssetReference reference = CargoRecipeKit.RegisterPrefab(Template, PrefabPath, Name);
            GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                root.name = Name;
                // A fresh copy keeps only what every placed object has.
                if (!root.TryGetComponent(out SupplyCrate _))
                {
                    CargoRecipeKit.StripTo(root, nameof(NetworkObject), nameof(NetworkObserver), nameof(PlacedTileObject));
                }

                // Drops every child, so a rerun rebuilds Body, Lid and Storage. The box collider stays on the root;
                // the mesh moves to the Body child.
                ImportedItemPrefab.ReplaceVisual(root, plain.Body, bodyMaterials);
                UnityEngine.Object.DestroyImmediate(root.GetComponent<MeshRenderer>());
                UnityEngine.Object.DestroyImmediate(root.GetComponent<MeshFilter>());
                Transform body = ImportedItemPrefab.EnsureMeshChild(root, "Body", plain.Body, bodyMaterials, Vector3.zero);

                Bounds bounds = plain.Body.bounds;
                bounds.Encapsulate(new Bounds(plain.LidBase + plain.Lid.bounds.center, plain.Lid.bounds.size));
                BoxCollider box = root.GetComponent<BoxCollider>();
                box.center = bounds.center;
                box.size = bounds.size;

                Transform lid = new GameObject("Lid").transform;
                lid.SetParent(body, false);
                lid.localPosition = plain.LidBase;
                lid.localRotation = Quaternion.identity;
                GameObject lidMesh = new("Mesh");
                lidMesh.transform.SetParent(lid, false);
                MeshFilter lidFilter = lidMesh.AddComponent<MeshFilter>();
                lidFilter.sharedMesh = plain.Lid;
                MeshRenderer lidRenderer = lidMesh.AddComponent<MeshRenderer>();
                lidRenderer.sharedMaterials = Fill(plain.Lid.subMeshCount, materials.Palette);
                lidRenderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                lidRenderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;

                // Eiko's packing chips, modelled in place inside the crate; SupplyCrate shows them while it is open.
                Mesh chips = Bake("PackingChips" + ModelSize, out _);
                Transform packing = new GameObject("Packing").transform;
                packing.SetParent(body, false);
                MeshFilter packingFilter = packing.gameObject.AddComponent<MeshFilter>();
                packingFilter.sharedMesh = chips;
                MeshRenderer packingRenderer = packing.gameObject.AddComponent<MeshRenderer>();
                packingRenderer.sharedMaterials = Fill(chips.subMeshCount, materials.Palette);
                packingRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                packingRenderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                packingRenderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                packing.gameObject.SetActive(false);

                AttachedContainer storage = BuildStorage(root);
                ConfigureFurniture(root, reference);
                ConfigureCrate(root, storage, body.GetComponent<MeshFilter>(), lid, lidFilter, lidRenderer, looks, materials);
                // The packing slip is taped outside, on the body's front face (SupplyCrate keeps it there per style),
                // so it can be torn off a closed or locked crate (Documents/architecture/systems/cargo.md).
                SS3D.Systems.Paper.PaperMount slipMount = PaperPrefabSetup.EnsureMount(body, "SlipMount",
                    new Vector3(plain.Body.bounds.center.x, plain.Body.bounds.center.y, plain.Body.bounds.max.z + 0.002f), Quaternion.identity);
                PaperPrefabSetup.EnsureMounts(root, new SS3D.Systems.Paper.PaperMount[] { slipMount }, "paperwork", clickTakesOff: true);

                SerializedObject crateSo = new(root.GetComponent<SupplyCrate>());
                crateSo.FindProperty("_packing").objectReferenceValue = packingFilter;
                crateSo.FindProperty("_slipMount").objectReferenceValue = slipMount;
                crateSo.FindProperty("_delivery").objectReferenceValue = Ensure<CrateDeliveryLock>(root);
                crateSo.ApplyModifiedPropertiesWithoutUndo();

                if (!root.TryGetComponent(out AuthLogDeviceBehaviour log))
                {
                    log = root.AddComponent<AuthLogDeviceBehaviour>();
                }

                SerializedObject logSo = new(log);
                logSo.FindProperty("_deviceId").stringValue = Name;
                logSo.ApplyModifiedPropertiesWithoutUndo();

                ImportedItemPrefab.WireExamine(root, "items.storage.supply_crate", ExamineFolder + Name + ".asset", "Supply Crate", Description);

                SetLayer(root.transform, LayerMask.NameToLayer("Default"));
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            ConfigureTile(CargoRecipeKit.EnsureTileObject(TileAssetPath, reference, TileLayer.FurnitureTop, 0f));
            DB.SaveAssets();
            return reference;
        }

        /// <summary>
        /// Every style's body, lid and secure lid for one model size. Lids are rebased onto their base centre (taken from
        /// the plain lid, so a style's secure lid sits exactly where its lid does), and their lock-light slots found
        /// from the source's "Emissive On" (green) and "Emissive Off" (red) materials.
        /// </summary>
        private static SupplyCrateLook[] BakeLooks(string size)
        {
            SupplyCrateStyle[] styles = (SupplyCrateStyle[])Enum.GetValues(typeof(SupplyCrateStyle));
            SupplyCrateLook[] looks = new SupplyCrateLook[styles.Length];
            for (int i = 0; i < styles.Length; i++)
            {
                string stem = $"Crate{styles[i]}{size}";
                Mesh body = Bake(stem, out _);
                Mesh lid = Bake(stem + "Lid", out Material[] lidSource);
                Bounds lidBounds = lid.bounds;
                Vector3 lidBase = new(lidBounds.center.x, lidBounds.min.y, lidBounds.center.z);
                Rebase(lid, lidBase);

                SupplyCrateLook look = new()
                {
                    Style = styles[i],
                    Body = body,
                    Lid = lid,
                    LidBase = lidBase,
                    LidLights = Lights(lidSource),
                };

                if (HasPart(stem + "LidSecure"))
                {
                    look.SecureLid = Bake(stem + "LidSecure", out Material[] secureSource);
                    Rebase(look.SecureLid, lidBase);
                    look.SecureLidLights = Lights(secureSource);
                }

                looks[i] = look;
            }

            return looks;
        }

        private static Mesh Bake(string name, out Material[] source) =>
            ImportedItemPrefab.BakeMesh(Model, name, MeshFolder + name + "Mesh.asset", false, out _, out source);

        private static bool HasPart(string name)
        {
            foreach (MeshFilter filter in DB.LoadAssetAtPath<GameObject>(Model).GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.name == name)
                {
                    return true;
                }
            }

            return false;
        }

        private static void Rebase(Mesh mesh, Vector3 pivot)
        {
            Vector3[] vertices = mesh.vertices;
            for (int i = 0; i < vertices.Length; i++)
            {
                vertices[i] -= pivot;
            }

            mesh.vertices = vertices;
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
        }

        private static Vector2Int Lights(Material[] source) =>
            new(Array.FindIndex(source, m => m != null && m.name.StartsWith("Emissive On", StringComparison.Ordinal)),
                Array.FindIndex(source, m => m != null && m.name.StartsWith("Emissive Off", StringComparison.Ordinal)));

        private static Material[] Fill(int count, Material material)
        {
            Material[] materials = new Material[Mathf.Max(1, count)];
            for (int i = 0; i < materials.Length; i++)
            {
                materials[i] = material;
            }

            return materials;
        }

        /// <summary>
        /// A 6 x 4 grid that takes anything up to Huge, so every pack fits (the biggest has 12 items), behind the crate's
        /// <see cref="IStorageAccessGate"/>: not openable itself, so its Store and View interactions show whenever the
        /// lid is off.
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
        /// <summary>A locker's body without the locker: solid, moved by drags and shoves, never by physics.</summary>
        private static void ConfigureFurniture(GameObject root, ObjectAssetReference reference)
        {
            root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            SerializedObject placed = new(root.GetComponent<PlacedTileObject>());
            placed.FindProperty("_asset").objectReferenceValue = reference;
            placed.ApplyModifiedPropertiesWithoutUndo();

            Rigidbody body = Ensure<Rigidbody>(root);
            body.isKinematic = true;
            body.mass = Mass;

            SerializedObject sync = new(Ensure<NetworkTransform>(root));
            sync.FindProperty("_clientAuthoritative").boolValue = false;
            sync.ApplyModifiedPropertiesWithoutUndo();

            Ensure<Selectable>(root);
            Ensure<Draggable>(root);
            Ensure<DragTileFollower>(root);
        }

        private static void ConfigureTile(TileObjectSo tile)
        {
            tile.freeRotation = true;
            // Nothing damaged it as an item either; a damageable one would have to spill its contents (LockerSpill).
            tile.structuralDamageEnabled = false;
            tile.indestructible = true;
            tile.airtight = false;
            tile.blocksVision = false;
            tile.blocksWalkers = true;
            EditorUtility.SetDirty(tile);
        }

        private static T Ensure<T>(GameObject root)
            where T : Component =>
            root.TryGetComponent(out T component) ? component : root.AddComponent<T>();

        private static void SetLayer(Transform node, int layer)
        {
            node.gameObject.layer = layer;
            foreach (Transform child in node)
            {
                SetLayer(child, layer);
            }
        }

        private static void ConfigureCrate(GameObject root, AttachedContainer storage, MeshFilter body, Transform lid,
            MeshFilter lidFilter, MeshRenderer lidRenderer, SupplyCrateLook[] looks, Materials materials)
        {
            if (!root.TryGetComponent(out SupplyCrate crate))
            {
                crate = root.AddComponent<SupplyCrate>();
            }

            SerializedObject so = new(crate);
            so.FindProperty("_storage").objectReferenceValue = storage;
            // The packing slip is a sheet of paper (Documents/architecture/systems/paper.md).
            so.FindProperty("_packingSlip").objectReferenceValue =
                UnityEditor.AssetDatabase.LoadAssetAtPath<SS3D.Data.AssetDatabases.ObjectAssetReference>("Assets/Content/Data/ObjectAssetReferences/Paper.asset");
            so.FindProperty("_body").objectReferenceValue = body;
            so.FindProperty("_lid").objectReferenceValue = lid;
            so.FindProperty("_lidMesh").objectReferenceValue = lidFilter;
            so.FindProperty("_lidRenderer").objectReferenceValue = lidRenderer;
            so.FindProperty("_palette").objectReferenceValue = materials.Palette;
            so.FindProperty("_greenLit").objectReferenceValue = materials.GreenLit;
            so.FindProperty("_greenDark").objectReferenceValue = materials.GreenDark;
            so.FindProperty("_redLit").objectReferenceValue = materials.RedLit;
            so.FindProperty("_redDark").objectReferenceValue = materials.RedDark;

            SerializedProperty array = so.FindProperty("_looks");
            array.arraySize = looks.Length;
            for (int i = 0; i < looks.Length; i++)
            {
                SerializedProperty element = array.GetArrayElementAtIndex(i);
                element.FindPropertyRelative(nameof(SupplyCrateLook.Style)).enumValueIndex = (int)looks[i].Style;
                element.FindPropertyRelative(nameof(SupplyCrateLook.Body)).objectReferenceValue = looks[i].Body;
                element.FindPropertyRelative(nameof(SupplyCrateLook.Lid)).objectReferenceValue = looks[i].Lid;
                element.FindPropertyRelative(nameof(SupplyCrateLook.SecureLid)).objectReferenceValue = looks[i].SecureLid;
                element.FindPropertyRelative(nameof(SupplyCrateLook.LidBase)).vector3Value = looks[i].LidBase;
                element.FindPropertyRelative(nameof(SupplyCrateLook.LidLights)).vector2IntValue = looks[i].LidLights;
                element.FindPropertyRelative(nameof(SupplyCrateLook.SecureLidLights)).vector2IntValue = looks[i].SecureLidLights;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
#endif
