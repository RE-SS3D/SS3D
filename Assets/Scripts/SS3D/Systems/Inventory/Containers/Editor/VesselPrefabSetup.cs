#if UNITY_EDITOR
using System.Linq;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using SS3D.Systems.Substances.Editor;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Repeatable build of the lab and bar vessels (liquid-transfer plan, <c>vessels</c>): beaker, large beaker, drinking glass
    /// and cocktail shaker, from SS3D-Art through Tools/export_item_meshes.py. Each starts as a copy of the mug, the open container
    /// there already was, and gets its mesh, name, examine text, hold and registration here. How it pours (capacity, steps, drink,
    /// the liquid's surface) is <c>SubstancesContentPrefabSetup</c>'s, which runs after this. A rebuild keeps the poses and grips
    /// set in the animation viewer. Runs from <see cref="InventoryContentPrefabRecipes"/>, before the size/weight recipe.
    /// </summary>
    public static class VesselPrefabSetup
    {
        public const string BeakerPath = Folder + "Beaker.prefab";
        public const string LargeBeakerPath = Folder + "BeakerLarge.prefab";
        public const string DrinkingGlassPath = Folder + "DrinkingGlass.prefab";
        public const string ShakerPath = Folder + "CocktailShaker.prefab";
        public const string DropperPath = "Assets/Content/WorldObjects/Items/Functional/Tools/Medical/Dropper.prefab";
        public const string SyringePath = "Assets/Content/WorldObjects/Items/Functional/Tools/Medical/Syringe.prefab";

        private const string Folder = "Assets/Content/WorldObjects/Items/Functional/Storage/Substances/";
        private const string Template = Folder + "Mug.prefab";
        // Each vessel's art, examine text and map editor entry sit at its prefab's path under these.
        private const string ItemsRoot = "Assets/Content/WorldObjects/Items/";
        private const string ArtRoot = "Assets/Art/Models/Items/";
        private const string ExamineRoot = "Assets/Content/Data/Examine/String/Items/";
        private const string MapRoot = "Assets/Content/Data/TileMap/Resources/Items/";
        private const string PaletteGlass = "Assets/Content/WorldObjects/World/Materials/PaletteGlass.mat";
        private const string VesselGlass = "Assets/Content/WorldObjects/World/Materials/VesselGlass.mat";
        private const string GripName = "Attachment";
        private const string SurfaceName = "LiquidSurface";

        private const string Beaker = "Beaker";
        private const string LargeBeaker = "BeakerLarge";
        private const string DrinkingGlass = "DrinkingGlass";
        private const string Shaker = "CocktailShaker";
        private const string DropperName = "Dropper";
        private const string SyringeName = "Syringe";

        // The mug's grip, turned the same way: a hand round the side of an upright vessel.
        private static readonly Quaternion GripRotation = new(-0.5285597f, 0.39819458f, 0.5988024f, 0.4511113f);

        // Metres tall: the real vessel's height at 1.5 times, as every vessel's model is (substances.md, Vessel sizes; owner,
        // 2026-12-19): a 6 cm 50 mL beaker, a 9.5 cm 250 mL one (owner, 2026-12-19: a 100 mL one stood too close to the 50 mL to
        // tell apart), a 10 cm 250 mL tumbler, a 21 cm 500 mL cobbler shaker, a 10 cm 5 mL graduated dropper, a 14 cm 15 mL syringe
        // with its needle. The drinking glass
        // breaks on a hard hit (ShatterRules); beakers are lab glass that takes a knock and the shaker is steel, so they only
        // spill (owner, 2026-12-19: a breaking beaker would wreck the chemist's job). A dropper or syringe neither spills nor breaks.
        private static readonly Vessel[] Vessels =
        {
            new(Beaker, BeakerPath, 0.09f, Spill.Spills, HoldStyle.Soda, "items.storage.beaker", "Beaker", "A glass beaker, marked up to 50 mL."),
            new(LargeBeaker, LargeBeakerPath, 0.14f, Spill.Spills, HoldStyle.Soda, "items.storage.beaker_large", "Large beaker",
                "A large glass beaker, marked up to 250 mL."),
            new(DrinkingGlass, DrinkingGlassPath, 0.15f, Spill.Breaks, HoldStyle.Soda, "items.storage.drinking_glass", "Drinking glass",
                "A plain drinking glass."),
            new(Shaker, ShakerPath, 0.32f, Spill.Spills, HoldStyle.Soda, "items.storage.cocktail_shaker", "Cocktail shaker",
                "A steel shaker for mixing drinks."),
            new(DropperName, DropperPath, 0.15f, Spill.Never, HoldStyle.Pinch, "items.medical.dropper", "Dropper",
                "A glass dropper, marked up to 5 mL."),
            new(SyringeName, SyringePath, 0.21f, Spill.Never, HoldStyle.Pinch, "items.medical.syringe", "Syringe",
                "A syringe, marked up to 15 mL."),
        };

        private enum Spill
        {
            Never,
            Spills,
            Breaks,
        }

        private readonly struct Vessel
        {
            public readonly string Name;
            public readonly string Path;
            public readonly float Height;
            public readonly Spill Spill;
            public readonly HoldStyle Hold;
            public readonly string Key;
            public readonly string Title;
            public readonly string Description;

            public Vessel(string name, string path, float height, Spill spill, HoldStyle hold, string key, string title, string description)
            {
                Name = name;
                Path = path;
                Height = height;
                Spill = spill;
                Hold = hold;
                Key = key;
                Title = title;
                Description = description;
            }

            /// <summary>Its prefab's folder under the items root, with a trailing slash: "Functional/Storage/Substances/".</summary>
            public string Folder => Path.Substring(ItemsRoot.Length, Path.LastIndexOf('/') + 1 - ItemsRoot.Length);
        }

        public static int SetupAll()
        {
            Material glass = EnsureVesselGlass();
            foreach (Vessel vessel in Vessels)
            {
                Build(vessel, glass);
            }

            DB.SaveAssets();
            return Vessels.Length;
        }

        private static void Build(Vessel vessel, Material glass)
        {
            string name = vessel.Name;
            string path = vessel.Path;
            string art = ArtRoot + vessel.Folder;
            Mesh mesh = ImportedItemPrefab.BakeMesh(art + name + ".fbx", name, art + name + "Mesh.asset", true, out _, out Material[] source);
            float scale = vessel.Height / mesh.bounds.size.y;
            mesh.vertices = mesh.vertices.Select(vertex => vertex * scale).ToArray();
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            Material[] materials = WithGlass(source, glass);
            bool existed = DB.LoadAssetAtPath<GameObject>(path) != null;
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(Template, path, name);
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                root.name = name;
                SerializedObject saved = new(root.GetComponent<Item>());
                // The rest pose set in the animation viewer stays: a dropper lies on its side (owner, 2026-12-19).
                Vector3 rest = existed ? saved.FindProperty("_restRotation").vector3Value : Vector3.zero;
                bool upright = !existed || saved.FindProperty("_restsUpright").boolValue;
                Vector3? icon = existed && saved.FindProperty("_overrideIconRotation").boolValue
                    ? saved.FindProperty("_iconRotation").vector3Value
                    : null;

                // The surface stays, so a rerun keeps its ids; SubstancesContentPrefabSetup refits it to this mesh.
                ImportedItemPrefab.ReplaceVisual(root, mesh, materials, GripName, SurfaceName);
                Transform grip = ImportedItemPrefab.EnsureChild(root, GripName);
                if (!existed)
                {
                    grip.SetLocalPositionAndRotation(Vector3.zero, GripRotation);
                }

                SerializedObject hold = new(root.TryGetComponent(out ItemHoldStyle style) ? style : root.AddComponent<ItemHoldStyle>());
                hold.FindProperty("_style").intValue = (int)vessel.Hold;
                hold.FindProperty("_drunkByHandle").boolValue = false;
                hold.ApplyModifiedPropertiesWithoutUndo();
                SetSpill(root, vessel.Spill, mesh);
                SetMarker<Dropper>(root, name == DropperName);
                SetMarker<Syringe>(root, name == SyringeName);

                ImportedItemPrefab.WireExamine(root, vessel.Key, ExamineRoot + vessel.Folder + name + ".asset", vessel.Title, vessel.Description);
                ImportedItemPrefab.SetItem(root, reference, vessel.Title, WeightOf(path), grip, rest, upright, icon);
                // The left hand takes the same grip mirrored; the size is the table's, as the size/weight recipe would set it.
                SerializedObject item = new(root.GetComponent<Item>());
                item.FindProperty("AttachmentPointAlt").objectReferenceValue = null;
                item.FindProperty("_sizeClass").enumValueIndex = (int)ItemSizeWeightTable.SizeOf(ItemPath(path));
                item.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            ImportedItemPrefab.Register(reference, path, name, MapRoot + vessel.Folder.TrimEnd('/'));
        }

        // It spills from its rim when knocked over, thrown or walked into, as the bucket does; glass breaks instead. Held, it
        // pours out (PourOutExtension) rather than throwing out as a bucket does, so the floor offers one verb. A dropper does
        // neither, and has no floor verbs: it only draws up and squirts.
        private static void SetSpill(GameObject root, Spill kind, Mesh mesh)
        {
            if (kind == Spill.Never)
            {
                DestroyIfThere<Spillable>(root);
                DestroyIfThere<PourOutExtension>(root);
                return;
            }

            SerializedObject spill = new(root.TryGetComponent(out Spillable spillable) ? spillable : root.AddComponent<Spillable>());
            spill.FindProperty("_mouth").vector3Value = new Vector3(0f, mesh.bounds.max.y, 0f);
            spill.FindProperty("_shatterSpeed").floatValue = kind == Spill.Breaks ? ShatterRules.GlassSpeed : 0f;
            spill.FindProperty("_throwsOut").boolValue = false;
            spill.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>The component that makes it a dropper or a syringe, on that one only.</summary>
        private static void SetMarker<T>(GameObject root, bool has) where T : Component
        {
            if (has && !root.TryGetComponent(out T _))
            {
                root.AddComponent<T>();
            }
            else if (!has)
            {
                DestroyIfThere<T>(root);
            }
        }

        private static void DestroyIfThere<T>(GameObject root) where T : Component
        {
            if (root.TryGetComponent(out T component))
            {
                Object.DestroyImmediate(component, true);
            }
        }

        /// <summary>The palette materials, with the source's glass slot drawn in the vessels' glass.</summary>
        private static Material[] WithGlass(Material[] source, Material glass)
        {
            Material[] palette = ImportedItemPrefab.PaletteMaterials(source);
            return source.Select((material, i) => material != null && material.name.Contains("Glass") ? glass : palette[i]).ToArray();
        }

        /// <summary>
        /// The station's glass, made to read as a small object on a glass table (owner, 2026-12-18: a beaker vanished against
        /// one): a thicker, faintly blue film, a wider and brighter edge, and drawn over other glass.
        /// </summary>
        private static Material EnsureVesselGlass()
        {
            Material material = DB.LoadAssetAtPath<Material>(VesselGlass);
            if (material == null)
            {
                material = new Material(DB.LoadAssetAtPath<Material>(PaletteGlass));
                DB.CreateAsset(material, VesselGlass);
            }

            material.SetColor("_Color", new Color(0.82f, 0.93f, 1f, 0.22f));
            material.SetFloat("_TintStrength", 0.3f);
            material.SetFloat("_EdgePower", 2.5f);
            material.SetFloat("_EdgeFilm", 0.5f);
            material.SetFloat("_EdgeGlow", 0.9f);
            // No corner lines: on a low-poly vessel they draw every edge of the mesh (owner, 2026-12-18).
            material.SetFloat("_EdgeLine", 0f);
            material.SetFloat("_Reflect", 0.6f);
            material.SetFloat("_GlintStrength", 0.8f);
            // The station's glass draws one layer per pixel, so on a glass table a beaker vanished (owner, 2026-12-18); this
            // glass draws over other glass and leaves the layer count to the panes.
            material.SetFloat("_GlassStencilComp", (float)UnityEngine.Rendering.CompareFunction.Always);
            material.SetFloat("_GlassStencilPass", (float)UnityEngine.Rendering.StencilOp.Keep);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static float WeightOf(string prefabPath) => ItemSizeWeightTable.WeightOf(ItemPath(prefabPath));

        private static string ItemPath(string prefabPath) =>
            prefabPath.Substring(ItemSizeWeightTable.ItemsRoot.Length).Replace(".prefab", string.Empty);

        /// <summary>
        /// BatchMode: <c>-executeMethod SS3D.Systems.Inventory.Containers.Editor.VesselPrefabSetup.RunBatch</c>. Builds the vessels
        /// and sets how they pour, without the rest of the inventory recipes, whose re-saves churn unrelated prefabs.
        /// </summary>
        public static void RunBatch()
        {
            int built = SetupAll();
            int poured = SubstancesContentPrefabSetup.SetupAll();
            DB.SaveAssets();
            Debug.Log($"[VesselPrefabSetup] built {built} vessel(s); substances recipe updated {poured} prefab(s).");
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(0);
            }
        }
    }
}
#endif
