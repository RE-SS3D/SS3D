#if UNITY_EDITOR
using System.Collections.Generic;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Canisters;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Audio;
using SS3D.Systems.Combat;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture;
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using SS3D.UI.MachineInterface;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Atmospherics.Editor
{
    /// <summary>
    /// Tier B recipe (no MenuItem; run <see cref="Run"/> through execute_code): builds the gas canisters and large gas
    /// tanks of gas-canisters.plan.md from <c>Canisters.fbx</c> / <c>LargeCanisters.fbx</c>
    /// (exported from SS3D-Art's Canisters.blend / LargeCanisters.blend), their tile assets in the Map Editor's Machines › Atmos families, the hiss and
    /// burst sounds, and the examine names. Rerunning rebuilds every prefab in place.
    /// </summary>
    public static class GasCanisterPrefabSetup
    {
        private const string BasePrefab = "Assets/Content/WorldObjects/Structures/Pipes/Atmospherics/Devices/AtmosInjector.prefab";
        private const string PrefabFolder = "Assets/Content/WorldObjects/Furniture/Machines/Atmospherics/Canisters/";
        private const string CanisterTileFolder = "Assets/Content/Data/TileMap/Resources/Furniture/Machines/Atmos/CanisterVariants/";
        private const string TankTileFolder = "Assets/Content/Data/TileMap/Resources/Furniture/Machines/Atmos/LargeTankVariants/";
        private const string ExamineFolder = "Assets/Content/Data/Examine/String/Furniture/Machines/Atmospherics/Canisters/";
        private const string BaseExamine = "Assets/Content/Data/Examine/String/Structures/Pipes/AtmosInjector.asset";
        private const string CanisterModel = "Assets/Art/Models/Furniture/Machines/Atmospherics/Canisters.fbx";
        private const string TankModel = "Assets/Art/Models/Furniture/Machines/Atmospherics/LargeCanisters.fbx";
        private const string PaletteMaterial = "Assets/Content/WorldObjects/World/Materials/Palette.mat";
        private const string EmissionMaterial = "Assets/Content/WorldObjects/World/Materials/PaletteEmission.mat";
        private const string OpenIcon = "Assets/Art/Graphics/UI/Interactions/InteractionIcons/ValveOpen.png";
        private const string ClosedIcon = "Assets/Art/Graphics/UI/Interactions/InteractionIcons/ValveClose.png";
        private const string SoundFolder = "Assets/Art/Sound/World/Atmospherics/SS14/";
        private const string StrainSoundFolder = "Assets/Art/Sound/World/Atmospherics/TG/";
        private const string NozzleName = "ValveNozzle";
        private const string CollarName = "PortCollar";

        /// <summary>/tg/: a canister bursts on about the twelfth rifle round (owner call, 2026-12-08).</summary>
        public const int RifleRoundsToBurst = 12;

        /// <summary>
        /// Integrity that the <see cref="RifleRoundsToBurst"/>th M4 round breaks, after the casing's steel resistance;
        /// half a round of margin so the count holds against float rounding.
        /// </summary>
        public static readonly float CanisterIntegrity = StructuralIntegrityRules.ResolveLandedForce(StructuralIntegrityRules.Steel,
            RangedWeaponProfile.BulletRifleForce, StructuralDamageSource.Ranged, StructuralDamageKind.Piercing) * (RifleRoundsToBurst - 0.5f);

        /// <summary>
        /// /tg/ large tank: 800 integrity bursting at 20%, against the canister's 300 at 40%, so 640/180 of the
        /// canister's wear (about 41 rifle rounds).
        /// </summary>
        public static readonly float TankIntegrity = CanisterIntegrity * (800f * (1f - 0.2f)) / (300f * (1f - 0.4f));

        // Station air: AtmosConstants.StationOxygenMoles : StationNitrogenMoles.
        private static readonly float[] Air = { AtmosConstants.StationOxygenMoles, AtmosConstants.StationNitrogenMoles, 0f, 0f };
        private static readonly float[] Oxygen = { 1f, 0f, 0f, 0f };
        private static readonly float[] Nitrogen = { 0f, 1f, 0f, 0f };
        private static readonly float[] CarbonDioxide = { 0f, 0f, 1f, 0f };
        private static readonly float[] Plasma = { 0f, 0f, 0f, 1f };
        private static readonly float[] Empty = { 0f, 0f, 0f, 0f };

        private readonly struct Variant
        {
            public readonly string Name;
            public readonly string DisplayName;
            public readonly string Description;
            public readonly float[] Shares;
            public readonly bool Large;

            public Variant(string name, string displayName, string description, float[] shares, bool large = false)
            {
                Name = name;
                DisplayName = displayName;
                Description = description;
                Shares = shares;
                Large = large;
            }
        }

        private static readonly Variant[] Variants =
        {
            new("CanisterAir", "air canister", "Pre-mixed air.", Air),
            new("CanisterOxygen", "oxygen canister", "Oxygen. Necessary for human life.", Oxygen),
            new("CanisterNitrogen", "nitrogen canister", "Nitrogen gas. Reportedly useful for something.", Nitrogen),
            new("CanisterCarbonDioxide", "carbon dioxide canister", "Carbon dioxide. What the fuck is carbon dioxide?", CarbonDioxide),
            new("CanisterPlasma", "plasma canister", "Plasma gas. The reason YOU are here. Highly toxic.", Plasma),
            new("CanisterGeneric", "gas canister", "A canister for the storage of gas. This one is empty.", Empty),
            new("LargeTankAir", "large air tank", "A big pressurised tank of station air.", Air, large: true),
            new("LargeTankOxygen", "large oxygen tank", "A big pressurised tank of oxygen.", Oxygen, large: true),
            new("LargeTankPlasma", "large plasma tank", "A big pressurised tank of plasma. Don't shoot it.", Plasma, large: true),
        };

        public static void Run()
        {
            ImportedItemPrefab.RegisterSound(SoundFolder + "GasHiss.ogg");
            ImportedItemPrefab.RegisterSound(SoundFolder + "CanisterBurst.ogg");
            RegisterStrainSounds();
            AudioImporter hiss = (AudioImporter)AssetImporter.GetAtPath(SoundFolder + "GasHiss.ogg");
            hiss.loadInBackground = true;
            hiss.SaveAndReimport();

            EnsureFolder(PrefabFolder);
            EnsureFolder(ExamineFolder);
            var names = new List<(string Key, string Value)>();
            foreach (Variant variant in Variants)
            {
                string prefab = Build(variant, out string examinePath);
                TileObjectSo tile = AtmosInlineDeviceSetup.RegisterTileObject(variant.Name, prefab, TileLayer.FurnitureBase,
                    variant.Large ? TankTileFolder : CanisterTileFolder);
                tile.structuralDamageEnabled = false;
                tile.indestructible = false;
                tile.airtight = false;
                tile.blocksVision = false;
                tile.freeRotation = !variant.Large;
                EditorUtility.SetDirty(tile);
                names.Add((ExamineCanonicalKeyGenerator.GetNameKey(examinePath, null), variant.DisplayName));
                names.Add((ExamineCanonicalKeyGenerator.GetDescriptionKey(examinePath), variant.Description));
            }

            WriteExamineStrings(names);

            // The map editor palette is baked into an asset; a drift test compares it to the tile assets.
            var catalog = DB.LoadAssetAtPath<SS3D.Systems.Tile.MapEditor.MapEditorCatalogSo>(
                SS3D.Systems.Tile.MapEditor.MapEditorCatalogGeneration.CatalogPath);
            catalog.Entries = SS3D.Systems.Tile.MapEditor.MapEditorCatalogGeneration.BuildEntries();
            EditorUtility.SetDirty(catalog);
            DB.SaveAssets();
            Debug.Log($"[GasCanisterPrefabSetup] Built {Variants.Length} canisters and tanks.");
        }

        /// <summary>The groans and pops of a casing over its limit (<see cref="CanisterAudioTrackIds"/>).</summary>
        public static void RegisterStrainSounds()
        {
            for (int i = 1; i <= 3; i++)
            {
                ImportedItemPrefab.RegisterSound($"{StrainSoundFolder}CasingGroan{i}.ogg");
                ImportedItemPrefab.RegisterSound($"{StrainSoundFolder}CasingPop{i}.ogg");
            }
        }

        private static string Build(Variant variant, out string examinePath)
        {
            Mesh mesh = LoadMesh(variant.Large ? TankModel : CanisterModel, variant.Name);
            string path = PrefabFolder + variant.Name + ".prefab";
            examinePath = ExamineFolder + variant.Name + ".asset";
            if (DB.LoadMainAssetAtPath(examinePath) == null)
                DB.CopyAsset(BaseExamine, examinePath);

            // The copy still names the injector: point it at this variant's own text (WriteExamineStrings).
            var examine = DB.LoadAssetAtPath<ExamineData>(examinePath);
            examine.Name.SetReference(ExamineCanonicalKeyGenerator.ExamineTableName, ExamineCanonicalKeyGenerator.GetNameKey(examinePath, null));
            examine.Description.SetReference(ExamineCanonicalKeyGenerator.ExamineTableName, ExamineCanonicalKeyGenerator.GetDescriptionKey(examinePath));
            EditorUtility.SetDirty(examine);

            GameObject root = PrefabUtility.LoadPrefabContents(BasePrefab);
            try
            {
                root.name = variant.Name;
                Object.DestroyImmediate(root.GetComponent<AtmosInjectorController>());
                Object.DestroyImmediate(root.GetComponent<StructuralIntegrityExaminable>());
                Object.DestroyImmediate(root.GetComponent<StructuralIntegrityPresenter>());

                root.GetComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = root.GetComponent<MeshRenderer>();
                var palette = DB.LoadAssetAtPath<Material>(PaletteMaterial);
                var emission = DB.LoadAssetAtPath<Material>(EmissionMaterial);
                renderer.sharedMaterials = mesh.subMeshCount > 1 ? new[] { palette, emission } : new[] { palette };
                var collider = root.GetComponent<MeshCollider>();
                collider.sharedMesh = mesh;
                collider.convex = true;

                var examinable = new SerializedObject(root.AddComponent<SimpleExaminable>());
                examinable.FindProperty("key").objectReferenceValue = DB.LoadMainAssetAtPath(examinePath);
                examinable.ApplyModifiedPropertiesWithoutUndo();

                var device = new SerializedObject(root.AddComponent<BreakableDevice>());
                device.FindProperty("_maxIntegrity").floatValue = variant.Large ? TankIntegrity : CanisterIntegrity;
                device.FindProperty("_ownerDescribesDamage").boolValue = true;
                // /tg/ canister_break() doesn't spark; a plasma canister shot open would light itself.
                device.FindProperty("_sparksOnBreak").boolValue = false;
                device.FindProperty("_throwsHardware").boolValue = false;
                SerializedProperty emissive = device.FindProperty("_emissiveRenderers");
                emissive.arraySize = 1;
                emissive.GetArrayElementAtIndex(0).objectReferenceValue = renderer;
                device.ApplyModifiedPropertiesWithoutUndo();

                Transform nozzle = AddNozzle(root, mesh);
                var canister = new SerializedObject(root.AddComponent<GasCanister>());
                canister.FindProperty("_volume").floatValue = variant.Large ? AtmosConstants.CellVolume : 2f;
                canister.FindProperty("_fillPressureKpa").floatValue = variant.Large
                    ? CanisterStress.TankLimitKpa * 0.5f // /tg/ tank max_pressure × fill_to_pressure's 0.5 safety margin
                    : CanisterRelease.AtmosphereKpa * 45f; // /tg/ 90 atm × filled 0.5
                SerializedProperty shares = canister.FindProperty("_fillShares");
                shares.arraySize = AtmosConstants.DefaultGasCount;
                for (int i = 0; i < AtmosConstants.DefaultGasCount; i++)
                    shares.GetArrayElementAtIndex(i).floatValue = variant.Shares[i];
                canister.FindProperty("_leakRate").floatValue = variant.Large ? CanisterRelease.TankLeakRate : CanisterRelease.CanisterLeakRate;
                canister.FindProperty("_failureIntegrity").floatValue =
                    variant.Large ? CanisterRelease.TankFailureIntegrity : CanisterRelease.CanisterFailureIntegrity;
                canister.FindProperty("_pressureLimitKpa").floatValue =
                    variant.Large ? CanisterStress.TankLimitKpa : CanisterStress.CanisterLimitKpa;
                canister.FindProperty("_valveNozzle").objectReferenceValue = nozzle;
                canister.FindProperty("_valveOpenIcon").objectReferenceValue = DB.LoadAssetAtPath<Sprite>(OpenIcon);
                canister.FindProperty("_valveClosedIcon").objectReferenceValue = DB.LoadAssetAtPath<Sprite>(ClosedIcon);
                canister.ApplyModifiedPropertiesWithoutUndo();

                root.AddComponent<CanisterLeakVfx>();
                root.AddComponent<CanisterDamageLink>();
                var panel = new SerializedObject(root.AddComponent<CanisterInterfaceController>());
                panel.FindProperty("_modelLabel").stringValue = variant.Large ? "LGT-250 · large gas tank" : "PGC-90 · portable gas canister";
                panel.FindProperty("_deviceTitle").stringValue = variant.Large ? "LGT-250" : "PGC-90";
                panel.FindProperty("_deviceKind").stringValue = variant.Large ? "Large Gas Tank" : "Gas Canister";
                panel.ApplyModifiedPropertiesWithoutUndo();
                var loop = new SerializedObject(root.AddComponent<AmbientLoopSource>());
                loop.FindProperty("_kind").enumValueIndex = (int)AmbientLoopKind.GasLeak;
                loop.ApplyModifiedPropertiesWithoutUndo();

                // /tg/ canisters start unanchored; the large tanks are stationary.
                if (!variant.Large)
                {
                    FurnitureDragPrefabSetup.Apply(root);
                    // A wrench fastens it to a connector port under it (atmospherics.md §6).
                    root.AddComponent<CanisterPortFastener>();
                    AddPortCollar(root);
                }

                var placed = new SerializedObject(root.GetComponent<PlacedTileObject>());
                placed.FindProperty("_asset").objectReferenceValue = null;
                placed.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            return path;
        }

        /// <summary>The artist's <c>Port</c> collar round the foot, hidden until <see cref="CanisterPortFastener"/> raises it.</summary>
        public static void AddPortCollar(GameObject root)
        {
            Transform old = root.transform.Find(CollarName);
            if (old != null)
                Object.DestroyImmediate(old.gameObject);

            var collar = new GameObject(CollarName, typeof(MeshFilter), typeof(MeshRenderer));
            collar.transform.SetParent(root.transform, false);
            collar.layer = root.layer;
            foreach (Object part in DB.LoadAllAssetsAtPath(CanisterModel))
            {
                if (part is Mesh mesh && mesh.name == "Port")
                    collar.GetComponent<MeshFilter>().sharedMesh = mesh;
            }

            var body = root.GetComponent<MeshRenderer>();
            var renderer = collar.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = DB.LoadAssetAtPath<Material>(PaletteMaterial);
            renderer.renderingLayerMask = body.renderingLayerMask;
            renderer.lightProbeUsage = body.lightProbeUsage;
            renderer.reflectionProbeUsage = body.reflectionProbeUsage;
            collar.SetActive(false);

            var fastener = new SerializedObject(root.GetComponent<CanisterPortFastener>());
            fastener.FindProperty("_collar").objectReferenceValue = collar.transform;
            fastener.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// The valve is the bump on the upper body: of twelve 30° slices of the top 30%, the one that reaches furthest past
        /// the others. The nozzle sits on it, pointing straight out. A body with no bump (the large tanks) releases from
        /// the middle of its top, pointing up.
        /// </summary>
        private static Transform AddNozzle(GameObject root, Mesh mesh)
        {
            const int Slices = 12;
            float top = mesh.bounds.max.y;
            float[] reach = new float[Slices];
            float[] height = new float[Slices];
            foreach (Vector3 v in mesh.vertices)
            {
                if (v.y < top * 0.7f)
                    continue;

                float angle = Mathf.Repeat(Mathf.Atan2(v.z, v.x) * Mathf.Rad2Deg, 360f);
                int slice = Mathf.Min(Slices - 1, (int)(angle / (360f / Slices)));
                float radius = new Vector2(v.x, v.z).magnitude;
                if (radius > reach[slice])
                {
                    reach[slice] = radius;
                    height[slice] = v.y;
                }
            }

            float[] sorted = (float[])reach.Clone();
            System.Array.Sort(sorted);
            float median = sorted[Slices / 2];
            int best = 0;
            for (int i = 1; i < Slices; i++)
            {
                if (reach[i] > reach[best])
                    best = i;
            }

            var nozzle = new GameObject(NozzleName).transform;
            nozzle.SetParent(root.transform, false);
            if (reach[best] - median < 0.02f)
            {
                nozzle.localPosition = new Vector3(0f, top, 0f);
                nozzle.localRotation = Quaternion.LookRotation(Vector3.up, Vector3.forward);
                return nozzle;
            }

            // Average the bump's slice with a neighbour that bulges as far, so a valve on a slice edge sits centred.
            float angleDeg = (best + 0.5f) * (360f / Slices);
            int left = (best + Slices - 1) % Slices;
            int right = (best + 1) % Slices;
            int pair = reach[left] > reach[right] ? left : right;
            if (reach[pair] - median > (reach[best] - median) * 0.6f)
                angleDeg = Mathf.LerpAngle(angleDeg, (pair + 0.5f) * (360f / Slices), 0.5f);

            Vector3 outward = new Vector3(Mathf.Cos(angleDeg * Mathf.Deg2Rad), 0f, Mathf.Sin(angleDeg * Mathf.Deg2Rad));
            nozzle.localPosition = (outward * reach[best]) + (Vector3.up * height[best]);
            nozzle.localRotation = Quaternion.LookRotation(outward);
            return nozzle;
        }

        private static void WriteExamineStrings(List<(string Key, string Value)> names)
        {
            StringTableCollection collection = LocalizationEditorSettings.GetStringTableCollection(ExamineCanonicalKeyGenerator.ExamineTableName);
            if (collection == null || collection.GetTable(new LocaleIdentifier("en")) is not StringTable english)
            {
                Debug.LogError("[GasCanisterPrefabSetup] No English Examine table.");
                return;
            }

            foreach ((string key, string value) in names)
            {
                StringTableEntry entry = english.GetEntry(key);
                if (entry == null)
                    english.AddEntry(key, value);
                else
                    entry.Value = value;
            }

            EditorUtility.SetDirty(english);
            EditorUtility.SetDirty(english.SharedData);
        }

        private static Mesh LoadMesh(string model, string name)
        {
            foreach (Object asset in DB.LoadAllAssetsAtPath(model))
            {
                if (asset is Mesh mesh && mesh.name == name)
                    return mesh;
            }

            throw new System.ArgumentException($"{model} has no mesh named {name}; re-export it from SS3D-Art");
        }

        private static void EnsureFolder(string folder)
        {
            folder = folder.TrimEnd('/');
            if (DB.IsValidFolder(folder))
                return;

            int slash = folder.LastIndexOf('/');
            EnsureFolder(folder.Substring(0, slash));
            DB.CreateFolder(folder.Substring(0, slash), folder.Substring(slash + 1));
        }
    }
}
#endif
