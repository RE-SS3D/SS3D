#if UNITY_EDITOR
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
    /// Builds the station AI's core (design/ai-cyborgs.md §2) from SS3D-Art's model (<c>Tools/export_ai_core.py</c>) and its
    /// six faces. Rerunning rebuilds it in place. Tier B recipe, no MenuItem: call <see cref="Run"/>.
    /// </summary>
    public static class AiCoreSetup
    {
        public const string Name = "AiCore";
        public const string PrefabPath = "Assets/Content/WorldObjects/Furniture/Machines/Science/AiCore.prefab";

        private const string Template = "Assets/Content/WorldObjects/Furniture/Machines/Supply/CargoPad.prefab";
        private const string TileAssetPath = "Assets/Content/Data/TileMap/Resources/Furniture/Machines/Science/AiCore.asset";
        private const string ExaminePath = "Assets/Content/Data/Examine/String/Furniture/Machines/Science/AiCore.asset";
        private const string ExamineTemplate = "Assets/Content/Data/Examine/String/Furniture/Machines/Science/Holopad.asset";
        private const string CoreFbx = "Assets/Art/Models/Furniture/Machines/Science/AICore.fbx";
        private const string FaceTextures = "Assets/Art/Textures/Furniture/Machines/AI/AIFace";
        private const string FaceMaterials = "Assets/Art/Models/Furniture/Machines/Science/AICoreFace";
        private const string LitScreen = "Assets/Art/Models/Furniture/Machines/Computers/ConsoleScreenLit.mat";
        private const string DarkScreen = "Assets/Art/Models/Furniture/Machines/Computers/ConsoleScreenOff.mat";

        /// <summary>Five times an APC's casing, as /tg/'s core (500) stands to its machines.</summary>
        private const float MaxIntegrity = 100f;
        private const float PowerKw = 2f;

        /// <summary>In the order of <see cref="AiCoreFace"/>.</summary>
        private static readonly string[] Faces = { "Blue", "Green", "Pink", "Red", "Yellow", "Gray" };

        public static void Run()
        {
            FireSafetySetup.RemapMaterials(CoreFbx);
            Material[] faces = Faces.Select(Face).ToArray();
            ExamineData examine = Examine();
            ObjectAssetReference reference = CargoRecipeKit.RegisterPrefab(Template, PrefabPath, Name);
            FireSafetySetup.Edit(PrefabPath, root => Build(root, examine, faces));
            TileObjectSo tile = CargoRecipeKit.EnsureTileObject(TileAssetPath, reference, TileLayer.FurnitureBase, 0f);
            tile.blocksWalkers = true;
            EditorUtility.SetDirty(tile);
            DB.SaveAssets();
        }

        private static void Build(GameObject root, ExamineData examine, Material[] faces)
        {
            root.name = Name;
            CargoRecipeKit.StripTo(root, nameof(NetworkObject), nameof(NetworkObserver), nameof(PlacedTileObject));
            GameObject model = FireSafetySetup.AddModel(root, CoreFbx);
            MeshRenderer body = model.GetComponentInChildren<MeshRenderer>();
            Material dark = DB.LoadAssetAtPath<Material>(DarkScreen);
            int slot = System.Array.FindIndex(body.sharedMaterials, material => material == null || material.name.StartsWith("Screen"));
            Material[] materials = body.sharedMaterials;
            materials[slot] = dark;
            body.sharedMaterials = materials;
            FireSafetySetup.FitCollider(root, body.bounds);

            FireSafetySetup.Ensure<SS3D.Systems.Selection.Selectable>(root);
            FireSafetySetup.Set(FireSafetySetup.Ensure<SimpleExaminable>(root), ("key", examine));
            BasicPowerConsumer consumer = FireSafetySetup.Ensure<BasicPowerConsumer>(root);
            SerializedObject power = new(consumer);
            power.FindProperty("_powerConsumption").floatValue = PowerKw;
            power.FindProperty("_channel").intValue = (int)PowerChannel.Equipment;
            power.ApplyModifiedPropertiesWithoutUndo();
            FireSafetySetup.Ensure<ElectricDeviceAdjacencyConnector>(root);
            ConsumerPowerVisual lamps = FireSafetySetup.Ensure<ConsumerPowerVisual>(root);
            FireSafetySetup.Set(lamps, ("_consumerBehaviour", consumer));
            FireSafetySetup.SetArray(lamps, "_renderers", body);

            SerializedObject casing = new(FireSafetySetup.Ensure<BreakableDevice>(root));
            casing.FindProperty("_maxIntegrity").floatValue = MaxIntegrity;
            casing.ApplyModifiedPropertiesWithoutUndo();

            GameObject glow = new("Glow");
            glow.transform.SetParent(root.transform, false);
            glow.transform.localPosition = Vector3.up * 1.2f;
            Light lamp = glow.AddComponent<Light>();
            lamp.type = LightType.Point;
            lamp.color = new Color(0.35f, 0.75f, 1f);
            lamp.range = 4f;
            lamp.intensity = 1.5f;
            lamp.shadows = LightShadows.None;
            lamp.enabled = false;

            AiCore core = FireSafetySetup.Ensure<AiCore>(root);
            FireSafetySetup.Set(core, ("_powerConsumer", consumer), ("_renderer", body), ("_darkScreen", dark), ("_glow", lamp));
            FireSafetySetup.SetArray(core, "_faces", faces);
            SerializedObject screen = new(core);
            screen.FindProperty("_screenSlot").intValue = slot;
            screen.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Material Face(string color)
        {
            string path = $"{FaceMaterials}{color}.mat";
            Material material = DB.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                DB.CopyAsset(LitScreen, path);
                material = DB.LoadAssetAtPath<Material>(path);
            }

            material.SetTexture("_BaseMap", DB.LoadAssetAtPath<Texture2D>($"{FaceTextures}{color}.png"));
            EditorUtility.SetDirty(material);
            return material;
        }

        private static ExamineData Examine()
        {
            FluentSource.UpsertEnglish("furniture.machines.science.aicore.name", "AI Core");
            FluentSource.UpsertEnglish("furniture.machines.science.aicore.desc", "The station's artificial intelligence lives in here. Its face follows you, or seems to.");
            FluentSource.UpsertEnglish(AiCore.OnBatteryKey, AiCore.OnBatteryFallback);
            FluentSource.UpsertEnglish(AiCore.BatteryLowKey, AiCore.BatteryLowFallback);
            FluentSource.UpsertEnglish(AiCore.DarkKey, AiCore.DarkFallback);
            if (DB.LoadAssetAtPath<ExamineData>(ExaminePath) == null) DB.CopyAsset(ExamineTemplate, ExaminePath);
            ExamineData data = DB.LoadAssetAtPath<ExamineData>(ExaminePath);
            data.name = Name;
            data.NameKey = "furniture.machines.science.aicore.name";
            data.DescriptionKey = "furniture.machines.science.aicore.desc";
            EditorUtility.SetDirty(data);
            return data;
        }
    }
}
#endif
