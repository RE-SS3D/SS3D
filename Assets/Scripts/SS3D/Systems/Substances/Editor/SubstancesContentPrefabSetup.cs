#if UNITY_EDITOR
using System.Collections.Generic;
using SS3D.Systems.Liquids;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Substances.Editor
{
    /// <summary>
    /// Rewires mug/soda/tank/beaker/glass/shaker prefabs onto volume-first <see cref="SubstanceContainer"/> + examine provider, then sets how each
    /// vessel pours by hand (liquid-transfer plan, owner e/f): what it takes in and gives out, whether it starts sealed, its
    /// drink and its pour amounts. The bucket and the water tank are built by their own recipes; only their flags are set here.
    /// </summary>
    public static class SubstancesContentPrefabSetup
    {
        private readonly struct Target
        {
            public readonly string PrefabPath;
            public readonly float CapacityMl;
            public readonly string ReagentId;
            public readonly float InitialVolumeMl;

            /// <summary>Open enough to be poured out on the floor (<see cref="PourOutExtension"/>).</summary>
            public readonly bool PoursOut;

            public Target(string prefabPath, float capacityMl, string reagentId, float initialVolumeMl, bool poursOut = false)
            {
                PoursOut = poursOut;
                PrefabPath = prefabPath;
                CapacityMl = capacityMl;
                ReagentId = reagentId;
                InitialVolumeMl = initialVolumeMl;
            }
        }

        /// <summary>How a vessel pours by hand: the flags <see cref="SubstanceContainer"/> authors.</summary>
        private readonly struct Vessel
        {
            public readonly string PrefabPath;
            public readonly bool Refillable;
            public readonly bool Drainable;

            /// <summary>Open from the start; a sealed one is opened once, for good, and doesn't boil off till then (Decision 71).</summary>
            public readonly bool StartsOpen;

            public readonly float DrinkGulpMl;
            public readonly int[] StepsMl;
            public readonly int DefaultStepIndex;

            /// <summary>Gets a <see cref="LiquidSurface"/> on its open top.</summary>
            public readonly bool ShowsSurface;

            /// <summary>Loses any surface it has: it's closed, so what's in it isn't seen. Neither flag leaves it to its own recipe.</summary>
            public readonly bool HidesSurface;

            public Vessel(string prefabPath, bool refillable, bool drainable, bool startsOpen, int[] stepsMl, int defaultStepIndex = 0,
                float drinkGulpMl = 0f, bool showsSurface = false, bool hidesSurface = false)
            {
                PrefabPath = prefabPath;
                Refillable = refillable;
                Drainable = drainable;
                StartsOpen = startsOpen;
                StepsMl = stepsMl;
                DefaultStepIndex = defaultStepIndex;
                DrinkGulpMl = drinkGulpMl;
                ShowsSurface = showsSurface;
                HidesSurface = hidesSurface;
            }
        }

        private const string Mug = "Assets/Content/WorldObjects/Items/Functional/Storage/Substances/Mug.prefab";
        private const string SodaCan = "Assets/Content/WorldObjects/Items/Consumable/Food/Drinks/Soda/SodaCanGeneric.prefab";
        private const string ColaCan = "Assets/Content/WorldObjects/Items/Consumable/Food/Drinks/Soda/SodaCanCola.prefab";
        private const string BeepsSodaCan = "Assets/Content/WorldObjects/Items/Consumable/Food/Drinks/Soda/SodaCanBeepsSoda.prefab";
        private const string BeepyLimeCan = "Assets/Content/WorldObjects/Items/Consumable/Food/Drinks/Soda/SodaCanBeepyLime.prefab";
        private const string LaughterCan = "Assets/Content/WorldObjects/Items/Consumable/Food/Drinks/Soda/SodaCanCannedLaughter.prefab";
        private const string PurpleTeaCan = "Assets/Content/WorldObjects/Items/Consumable/Food/Drinks/Soda/SodaCanDukePurpleTea.prefab";
        private const string TonicCan = "Assets/Content/WorldObjects/Items/Consumable/Food/Drinks/Soda/SodaCanTonic.prefab";
        private const string CannedAir = "Assets/Content/WorldObjects/Items/Consumable/Food/Drinks/Soda/SodaCanCannedAir.prefab";
        private const string FuelTank = "Assets/Content/WorldObjects/Furniture/Machines/Generic/Tanks/FuelTank.prefab";
        private const string WaterTank = "Assets/Content/WorldObjects/Furniture/Machines/Generic/Tanks/WaterTank.prefab";
        private const string Bucket = "Assets/Content/WorldObjects/Items/Functional/Storage/Substances/Bucket.prefab";
        private const string Beaker = "Assets/Content/WorldObjects/Items/Functional/Storage/Substances/Beaker.prefab";
        private const string LargeBeaker = "Assets/Content/WorldObjects/Items/Functional/Storage/Substances/BeakerLarge.prefab";
        private const string DrinkingGlass = "Assets/Content/WorldObjects/Items/Functional/Storage/Substances/DrinkingGlass.prefab";
        private const string Shaker = "Assets/Content/WorldObjects/Items/Functional/Storage/Substances/CocktailShaker.prefab";
        private const string Dropper = "Assets/Content/WorldObjects/Items/Functional/Tools/Medical/Dropper.prefab";
        private const string Syringe = "Assets/Content/WorldObjects/Items/Functional/Tools/Medical/Syringe.prefab";
        private const string WaterJug = "Assets/Content/WorldObjects/Items/Functional/Storage/Substances/WaterJug.prefab";
        private const string SurfaceArt = "Assets/Content/Systems/Substances/LiquidSurface";
        private const string StaticLiquidMaterial = "Assets/Content/Systems/Substances/SubstanceMaterial.mat";

        // A gulp, mL: /tg/'s gulp_size is 5 of its units in a 50-unit glass, ten to a glass; a 250 mL glass drinks in ten, a mug in twelve.
        private const float GulpMl = 25f;

        // What each holds is what the real thing does; its model is the real thing at 1.5 times (substances.md, Vessel sizes;
        // owner, 2026-12-19). The bucket and tanks are gameplay sizes.
        private static readonly Target[] Targets =
        {
            new(Mug, 300f, null, 0f, true),
            // The base can first: its variants inherit how it pours, and each names its own drink.
            new(SodaCan, 330f, "soda_water", 330f, true),
            new(ColaCan, 330f, "space_cola", 330f, true),
            new(BeepsSodaCan, 330f, "beeps_soda", 330f, true),
            new(BeepyLimeCan, 330f, "lemon_lime", 330f, true),
            new(LaughterCan, 330f, "laughter", 330f, true),
            new(PurpleTeaCan, 330f, "tea", 330f, true),
            new(TonicCan, 330f, "tonic_water", 330f, true),
            new(CannedAir, 330f, "oxygen", 330f),
            new(FuelTank, 5000f, "welding_fuel", 5000f),
            new(Beaker, 50f, null, 0f, true),
            new(LargeBeaker, 250f, null, 0f, true),
            new(DrinkingGlass, 250f, null, 0f, true),
            new(Shaker, 500f, null, 0f, true),
            new(Dropper, 5f, null, 0f),
            new(Syringe, 15f, null, 0f),
            // The cooler's jug: a real 5 US gallon bottle (18.9 L), filled with water when it spawns.
            new(WaterJug, 18900f, "water", 18900f, true),
        };

        // Owner (e), 2026-12-16: mug 10–100 default full; bucket 250/500/1000/5000 default full; a can one 25 step. A tank only
        // gives out: Fill from it, never Pour into it. Beakers keep /tg/'s 50 and 100 units at 1 mL a unit and its default of 10; the
        // glass and shaker are real sizes (owner a) and pour a fifth of a glass by default, as /tg/'s 10 of 50.
        private static readonly Vessel[] Vessels =
        {
            new(Mug, true, true, true, new[] { 25, 50, 100, 300 }, 3, drinkGulpMl: GulpMl, showsSurface: true),
            new(SodaCan, true, true, false, new[] { 25 }, drinkGulpMl: GulpMl),
            new(CannedAir, true, true, false, new[] { 25 }),
            new(Bucket, true, true, true, new[] { 250, 500, 1000, 5000 }, 3),
            new(FuelTank, false, true, true, new[] { 25 }),
            new(WaterTank, false, true, true, new[] { 25 }),
            new(Beaker, true, true, true, new[] { 5, 10, 15, 20, 25, 30, 50 }, 1, showsSurface: true),
            new(LargeBeaker, true, true, true, new[] { 5, 10, 15, 20, 25, 30, 50, 100, 250 }, 1, showsSurface: true),
            new(DrinkingGlass, true, true, true, new[] { 10, 25, 50, 100, 250 }, 2, drinkGulpMl: GulpMl, showsSurface: true),
            // Closed but for a narrow spout: what's in it isn't seen (owner, 2026-12-19).
            new(Shaker, true, true, true, new[] { 10, 25, 50, 100, 250 }, 2, drinkGulpMl: GulpMl, hidesSurface: true),
            // /tg/'s dropper.dm: 5 units, 1 to 5 at a time, 5 by default; not a cup. Its tube is too narrow for a surface disc.
            new(Dropper, true, true, true, new[] { 1, 2, 3, 4, 5 }, 4, hidesSurface: true),
            // /tg/'s syringes.dm: 15 units, 5, 10 or 15 at a time, 5 by default.
            new(Syringe, true, true, true, new[] { 5, 10, 15 }, 0, hidesSurface: true),
            // Poured from like a bucket, and no one drinks from the bottle in hand; the cooler serves it. Its surface is fitted to
            // the jug's body by WaterCoolerPrefabSetup, after this.
            // Its liquid is the art's own mesh, fitted by WaterCoolerPrefabSetup, not the shared disc.
            new(WaterJug, true, true, true, new[] { 100, 250, 1000, 5000, 18900 }, 1),
        };

        public static int SetupAll()
        {
            int updated = 0;
            for (int i = 0; i < Targets.Length; i++)
            {
                if (Setup(Targets[i]))
                {
                    updated++;
                }
            }

            for (int i = 0; i < Vessels.Length; i++)
            {
                if (SetupVessel(Vessels[i]))
                {
                    updated++;
                }
            }

            return updated;
        }

        /// <summary>
        /// Sets one prefab's capacity and how it pours, as <see cref="SetupAll"/> does for every vessel: for a recipe that builds
        /// a prefab and then needs it set up (the water cooler's jug). False when the prefab has no entry here.
        /// </summary>
        public static bool SetupPrefab(string prefabPath)
        {
            bool done = false;
            foreach (Target target in Targets)
            {
                if (target.PrefabPath == prefabPath)
                {
                    done |= Setup(target);
                }
            }

            foreach (Vessel vessel in Vessels)
            {
                if (vessel.PrefabPath == prefabPath)
                {
                    done |= SetupVessel(vessel);
                }
            }

            return done;
        }

        private static bool SetupVessel(Vessel vessel)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(vessel.PrefabPath) == null)
            {
                Debug.LogWarning($"[SubstancesContentPrefabSetup] No prefab at {vessel.PrefabPath}");
                return false;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(vessel.PrefabPath);
            try
            {
                SubstanceContainer container = root.GetComponentInChildren<SubstanceContainer>(true);
                if (container == null)
                {
                    Debug.LogWarning($"[SubstancesContentPrefabSetup] No SubstanceContainer on {vessel.PrefabPath}");
                    return false;
                }

                SerializedObject data = new(container);
                data.FindProperty("_refillable").boolValue = vessel.Refillable;
                data.FindProperty("_drainable").boolValue = vessel.Drainable;
                data.FindProperty("_startsOpen").boolValue = vessel.StartsOpen;
                data.FindProperty("_drinkGulpMl").floatValue = vessel.DrinkGulpMl;
                data.FindProperty("_defaultStepIndex").intValue = vessel.DefaultStepIndex;
                SerializedProperty steps = data.FindProperty("_transferStepsMl");
                steps.arraySize = vessel.StepsMl.Length;
                for (int i = 0; i < vessel.StepsMl.Length; i++)
                {
                    steps.GetArrayElementAtIndex(i).intValue = vessel.StepsMl[i];
                }

                data.ApplyModifiedPropertiesWithoutUndo();

                if (vessel.ShowsSurface)
                {
                    EnsureSurface(root, container);
                }
                else if (vessel.HidesSurface)
                {
                    RemoveSurface(root);
                }

                PrefabUtility.SaveAsPrefabAsset(root, vessel.PrefabPath);
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>
        /// The top of what's in it, as the bucket has (JanitorPrefabSetup): the shared disc, standing from just over the foot of
        /// the vessel's mesh to just under its rim, a little inside its walls.
        /// </summary>
        private static void EnsureSurface(GameObject root, SubstanceContainer container)
        {
            Mesh disc = AssetDatabase.LoadAssetAtPath<Mesh>(SurfaceArt + ".asset");
            Material material = AssetDatabase.LoadAssetAtPath<Material>(SurfaceArt + ".mat");
            const string surfaceName = "LiquidSurface";
            MeshFilter body = System.Array.Find(root.GetComponentsInChildren<MeshFilter>(true), filter => filter.name != surfaceName);
            if (disc == null || material == null || body == null || body.sharedMesh == null)
            {
                Debug.LogWarning($"[SubstancesContentPrefabSetup] No surface art or mesh for {root.name}");
                return;
            }

            Transform surface = root.transform.Find(surfaceName);
            if (surface == null)
            {
                surface = new GameObject(surfaceName, typeof(MeshFilter), typeof(MeshRenderer)).transform;
                surface.SetParent(root.transform, false);
            }

            surface.gameObject.layer = root.layer;
            RemoveStaticLiquid(root);
            surface.GetComponent<MeshFilter>().sharedMesh = disc;
            MeshRenderer renderer = surface.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            surface.gameObject.SetActive(false);

            // The body's bounds in the root's space, through its own transform.
            Bounds local = body.sharedMesh.bounds;
            Matrix4x4 toRoot = root.transform.worldToLocalMatrix * body.transform.localToWorldMatrix;
            Vector3 min = toRoot.MultiplyPoint3x4(local.min);
            Vector3 max = toRoot.MultiplyPoint3x4(local.max);
            float foot = Mathf.Min(min.y, max.y);
            float rim = Mathf.Max(min.y, max.y);
            float wall = Mathf.Min(Mathf.Abs(max.x - min.x), Mathf.Abs(max.z - min.z)) * 0.5f;
            float depth = rim - foot;

            LiquidSurface liquid = root.GetComponent<LiquidSurface>();
            if (liquid == null)
            {
                liquid = root.AddComponent<LiquidSurface>();
            }

            SerializedObject data = new(liquid);
            data.FindProperty("_container").objectReferenceValue = container;
            data.FindProperty("_surface").objectReferenceValue = renderer;
            data.FindProperty("_height").vector2Value = new Vector2(foot + (depth * 0.1f), rim - (depth * 0.1f));
            data.FindProperty("_radius").vector2Value = new Vector2(wall * 0.75f, wall * 0.85f);
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        // A vessel that doesn't show what's in it has no surface to show.
        private static void RemoveSurface(GameObject root)
        {
            if (root.TryGetComponent(out LiquidSurface liquid))
            {
                Object.DestroyImmediate(liquid, true);
            }

            Transform surface = root.transform.Find("LiquidSurface");
            if (surface != null)
            {
                Object.DestroyImmediate(surface.gameObject, true);
            }
        }

        // The mug's art came with a full cup of liquid always drawn (SubstanceMaterial), which nothing fills or empties; at the
        // rim, it covered the surface under it (owner, 2026-12-19: a mug showed nothing of what was in it).
        private static void RemoveStaticLiquid(GameObject root)
        {
            Material still = AssetDatabase.LoadAssetAtPath<Material>(StaticLiquidMaterial);
            foreach (MeshRenderer renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (still != null && renderer.sharedMaterial == still)
                {
                    Object.DestroyImmediate(renderer.gameObject, true);
                }
            }
        }

        private static bool Setup(Target target)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(target.PrefabPath);
            try
            {
                SubstanceContainer container = root.GetComponent<SubstanceContainer>();
                if (container == null)
                {
                    container = root.GetComponentInChildren<SubstanceContainer>(true);
                }

                if (container == null)
                {
                    container = root.AddComponent<SubstanceContainer>();
                }

                var serialized = new SerializedObject(container);
                serialized.FindProperty("_defaultVolumeMl").floatValue = target.CapacityMl;
                SerializedProperty initial = serialized.FindProperty("_initialMixture");
                if (string.IsNullOrEmpty(target.ReagentId) || target.InitialVolumeMl <= 0f)
                {
                    initial.arraySize = 0;
                }
                else
                {
                    initial.arraySize = 1;
                    SerializedProperty entry = initial.GetArrayElementAtIndex(0);
                    entry.FindPropertyRelative("ReagentId").stringValue = target.ReagentId;
                    entry.FindPropertyRelative("VolumeMl").floatValue = target.InitialVolumeMl;
                }

                serialized.ApplyModifiedPropertiesWithoutUndo();

                SubstanceContainerExaminable examinable = container.GetComponent<SubstanceContainerExaminable>();
                if (examinable == null)
                {
                    examinable = container.gameObject.AddComponent<SubstanceContainerExaminable>();
                }

                var examinableSerialized = new SerializedObject(examinable);
                examinableSerialized.FindProperty("_container").objectReferenceValue = container;
                examinableSerialized.ApplyModifiedPropertiesWithoutUndo();

                if (target.PoursOut && container.GetComponent<PourOutExtension>() == null)
                {
                    container.gameObject.AddComponent<PourOutExtension>();
                }

                PrefabUtility.SaveAsPrefabAsset(root, target.PrefabPath);
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
#endif
