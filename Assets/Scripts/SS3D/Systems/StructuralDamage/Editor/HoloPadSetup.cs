#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using FishNet.Object;
using FishNet.Observing;
using SS3D.Data.AssetDatabases;
using SS3D.Localization;
using SS3D.Systems.Cargo.Editor;
using SS3D.Systems.Electricity;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.StructuralDamage.Editor
{
    /// <summary>
    /// Builds the holopad (design/ai-cyborgs.md §10): SS3D-Art's pad (<c>Tools/export_holopad.py</c>) with the station AI's
    /// figure over it, a hooded robe from the character model, posed once and baked to a plain mesh so that it needs no
    /// Animator. Rerunning rebuilds it in place. Tier B recipe, no MenuItem: call <see cref="Run"/>.
    /// </summary>
    public static class HoloPadSetup
    {
        public const string Name = "Holopad";
        public const string PrefabPath = "Assets/Content/WorldObjects/Furniture/Machines/Science/Holopad.prefab";

        private const string Template = "Assets/Content/WorldObjects/Furniture/Machines/Supply/CargoPad.prefab";
        private const string TileAssetPath = "Assets/Content/Data/TileMap/Resources/Furniture/Machines/Science/Holopad.asset";
        private const string ExaminePath = "Assets/Content/Data/Examine/String/Furniture/Machines/Science/Holopad.asset";
        private const string ExamineTemplate = "Assets/Content/Data/Examine/String/Structures/WallMounts/SecurityCamera.asset";
        private const string PadFbx = "Assets/Art/Models/Furniture/Machines/Science/Holopad.fbx";
        private const string FigureMesh = "Assets/Art/Models/Furniture/Machines/Science/HolopadFigure.asset";
        private const string FigureMaterial = "Assets/Content/WorldObjects/World/Materials/HologramStationAi.mat";
        private const string HologramShader = "Assets/Content/WorldObjects/World/VFX/HologramShader.shadergraph";
        private const string HumanFbx = "Assets/Art/Models/Entities/Humanoids/Human/Human.fbx";
        private const string StancesFbx = "Assets/Art/Animations/Characters/Humanoid/Stances/HumanStancesDef.fbx";

        // As an APC's casing.
        private const float MaxIntegrity = 20f;
        private const float FigureHeight = 0.08f;

        private static readonly string[] FigureParts = { "Jumpsuit - Cultist Robes Hood Up", "Human Head" };
        private static readonly Color Blue = new(0.35f, 0.85f, 1f, 0f);
        private static readonly Color Glow = new(1.2f, 5.5f, 12f, 0f);

        public static void Run()
        {
            FireSafetySetup.RemapMaterials(PadFbx);
            EnsureFolders();
            ExamineData examine = Examine();
            Mesh figure = BakeFigure();
            Material hologram = Hologram();
            ObjectAssetReference reference = CargoRecipeKit.RegisterPrefab(Template, PrefabPath, Name);
            FireSafetySetup.Edit(PrefabPath, root => Build(root, examine, figure, hologram));
            CargoRecipeKit.EnsureTileObject(TileAssetPath, reference, TileLayer.FurnitureBase, 0f);
            DB.SaveAssets();
        }

        private static void Build(GameObject root, ExamineData examine, Mesh mesh, Material hologram)
        {
            root.name = Name;
            CargoRecipeKit.StripTo(root, nameof(NetworkObject), nameof(NetworkObserver), nameof(PlacedTileObject));
            GameObject model = FireSafetySetup.AddModel(root, PadFbx);
            MeshRenderer pad = model.GetComponentInChildren<MeshRenderer>();
            pad.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            FireSafetySetup.FitCollider(root, pad.bounds);
            // To point at, never to trip over.
            root.GetComponent<BoxCollider>().isTrigger = true;

            FireSafetySetup.Ensure<SS3D.Systems.Selection.Selectable>(root);
            FireSafetySetup.Set(FireSafetySetup.Ensure<SimpleExaminable>(root), ("key", examine));
            BasicPowerConsumer consumer = FireSafetySetup.Ensure<BasicPowerConsumer>(root);
            SerializedObject power = new(consumer);
            power.FindProperty("_powerConsumption").floatValue = 0.1f;
            power.FindProperty("_channel").intValue = (int)PowerChannel.Equipment;
            power.ApplyModifiedPropertiesWithoutUndo();
            FireSafetySetup.Ensure<ElectricDeviceAdjacencyConnector>(root);
            ConsumerPowerVisual light = FireSafetySetup.Ensure<ConsumerPowerVisual>(root);
            FireSafetySetup.Set(light, ("_consumerBehaviour", consumer));
            FireSafetySetup.SetArray(light, "_renderers", pad);

            SerializedObject casing = new(FireSafetySetup.Ensure<BreakableDevice>(root));
            casing.FindProperty("_maxIntegrity").floatValue = MaxIntegrity;
            casing.ApplyModifiedPropertiesWithoutUndo();

            GameObject body = new("Figure");
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = Vector3.up * FigureHeight;
            body.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer shown = body.AddComponent<MeshRenderer>();
            shown.sharedMaterial = hologram;
            shown.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            shown.receiveShadows = false;
            GameObject glow = new("Glow");
            glow.transform.SetParent(body.transform, false);
            glow.transform.localPosition = Vector3.up * 0.9f;
            Light lamp = glow.AddComponent<Light>();
            lamp.type = LightType.Point;
            lamp.color = new Color(0.35f, 0.75f, 1f);
            lamp.range = 3.5f;
            lamp.intensity = 1.5f;
            lamp.shadows = LightShadows.None;
            HologramFigure figure = body.AddComponent<HologramFigure>();
            FireSafetySetup.Set(figure, ("_renderer", shown), ("_light", lamp));
            body.SetActive(false);
            FireSafetySetup.Set(FireSafetySetup.Ensure<HoloPad>(root), ("_powerConsumer", consumer), ("_figure", figure));
        }

        /// <summary>The robe as it hangs on someone who stands still, feet on the origin and facing forward.</summary>
        private static Mesh BakeFigure()
        {
            GameObject human = Object.Instantiate(DB.LoadAssetAtPath<GameObject>(HumanFbx));
            try
            {
                DB.LoadAllAssetsAtPath(StancesFbx).OfType<AnimationClip>().First(clip => clip.name == "Idle").SampleAnimation(human, 0f);
                human.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                List<CombineInstance> parts = new();
                foreach (SkinnedMeshRenderer part in human.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(part => FigureParts.Contains(part.name)))
                {
                    Mesh posed = new();
                    part.BakeMesh(posed, true);
                    for (int i = 0; i < posed.subMeshCount; i++)
                        parts.Add(new CombineInstance { mesh = posed, subMeshIndex = i, transform = part.transform.localToWorldMatrix });
                }

                Mesh baked = new() { name = "HolopadFigure" };
                baked.CombineMeshes(parts.ToArray(), true, true);
                Vector3 down = Vector3.up * baked.bounds.min.y;
                baked.vertices = baked.vertices.Select(vertex => vertex - down).ToArray();
                baked.RecalculateBounds();
                Mesh asset = DB.LoadAssetAtPath<Mesh>(FigureMesh);
                if (asset == null)
                {
                    DB.CreateAsset(baked, FigureMesh);
                    return baked;
                }

                EditorUtility.CopySerialized(baked, asset);
                return asset;
            }
            finally
            {
                Object.DestroyImmediate(human);
            }
        }

        private static Material Hologram()
        {
            Material material = DB.LoadAssetAtPath<Material>(FigureMaterial);
            if (material == null)
            {
                material = new Material(DB.LoadAssetAtPath<Shader>(HologramShader));
                DB.CreateAsset(material, FigureMaterial);
            }

            material.SetColor("_Base_Color", Blue);
            material.SetColor("_Glow", Glow);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static ExamineData Examine()
        {
            FluentSource.UpsertEnglish("furniture.machines.science.holopad.name", "Holopad");
            FluentSource.UpsertEnglish("furniture.machines.science.holopad.desc", "The station's AI shows itself here when it talks to someone nearby.");
            if (DB.LoadAssetAtPath<ExamineData>(ExaminePath) == null) DB.CopyAsset(ExamineTemplate, ExaminePath);
            ExamineData data = DB.LoadAssetAtPath<ExamineData>(ExaminePath);
            data.name = Name;
            data.NameKey = "furniture.machines.science.holopad.name";
            data.DescriptionKey = "furniture.machines.science.holopad.desc";
            EditorUtility.SetDirty(data);
            return data;
        }

        private static void EnsureFolders()
        {
            foreach (string path in new string[] { PrefabPath, TileAssetPath, ExaminePath })
            {
                string folder = System.IO.Path.GetDirectoryName(path)!.Replace('\\', '/');
                if (!DB.IsValidFolder(folder)) DB.CreateFolder(System.IO.Path.GetDirectoryName(folder)!.Replace('\\', '/'), System.IO.Path.GetFileName(folder));
            }
        }
    }
}
#endif
