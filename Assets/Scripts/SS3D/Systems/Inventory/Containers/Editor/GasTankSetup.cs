#if UNITY_EDITOR
using System.Linq;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Canisters;
using SS3D.Systems.Audio;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Roles;
using SS3D.Systems.StructuralDamage;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Repeatable content recipe for gas tanks, the breathing mask and the operative's suit-storage tank (armor.md §3).
    /// Crew get their mask and emergency tank packed in the survival box (<c>JobKitSetup</c>).
    /// </summary>
    public static class GasTankSetup
    {
        private const string Tanks = "Assets/Content/WorldObjects/Items/Functional/Generic/Tanks/";
        private const string References = "Assets/Content/Data/ObjectAssetReferences/";
        private const string Loadouts = "Assets/Content/Data/Roles/Loadouts/";
        private const string GasMaskPath = "Assets/Content/WorldObjects/Items/Clothing/FacewearGasMask.prefab";
        private const string ItemsDatabase = "c2644d7b34e956743a0bc485e7ca5e37";
        /// <summary>/tg/ fills its 70 L tank to 6 atm and the 3 L emergency one to 10: fourteen to one.</summary>
        private const float FullOxygenMoles = EmergencyTankMoles * 14f;
        private const float FullPlasmaMoles = 45f;
        private const float EmergencyTankMoles = 36f;
        private const float FullTankMaxIntegrity = 16f;
        private const float EmergencyTankMaxIntegrity = 10f;
        private const string FullOxygenEntry = "Functional/Generic/Tanks/OxygenTank";
        private const string FullPlasmaEntry = "Functional/Generic/Tanks/PlasmaTank";
        private const string EmergencyEntry = "Functional/Generic/Tanks/EmergencyOxygenTank";

        public static int SetupAll()
        {
            Configure(Tanks + "OxygenTank.prefab", FullOxygenEntry, new GasTankMix { OxygenMoles = FullOxygenMoles },
                HandheldTankRules.OxygenTankVolume, FullTankMaxIntegrity);
            Configure(Tanks + "PlasmaTank.prefab", FullPlasmaEntry, new GasTankMix { PlasmaMoles = FullPlasmaMoles },
                HandheldTankRules.PlasmaTankVolume, FullTankMaxIntegrity);
            BuildEmergencyTank();

            GameObject mask = PrefabUtility.LoadPrefabContents(GasMaskPath);
            try
            {
                if (mask.GetComponent<BreathMaskItemExtension>() == null) mask.AddComponent<BreathMaskItemExtension>();
                SetSize(mask, SizeClass.Small);
                PrefabUtility.SaveAsPrefabAsset(mask, GasMaskPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(mask); }

            var fullTank = DB.LoadAssetAtPath<ObjectAssetReference>(References + "OxygenTank.asset");
            var operative = DB.LoadAssetAtPath<RoleLoadout>(Loadouts + "OperativeLoadout.asset");
            operative.EquipmentAssets[ContainerType.SuitStorage] = fullTank;
            EditorUtility.SetDirty(operative);
            DB.SaveAssets();
            return 4;
        }

        /// <summary>Size and weight come from <see cref="ItemSizeWeightTable"/>; edit them there.</summary>
        private static void Configure(string path, string tableEntry, GasTankMix contents, float volume, float maxIntegrity,
            string name = null)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                SetSize(root, ItemSizeWeightTable.SizeOf(tableEntry));
                var item = new SerializedObject(root.GetComponent<Item>());
                item.FindProperty("_weight").floatValue = ItemSizeWeightTable.WeightOf(tableEntry);
                if (name != null) item.FindProperty("_name").stringValue = name;
                item.ApplyModifiedPropertiesWithoutUndo();

                var tank = root.GetComponent<GasTankItemExtension>();
                if (tank == null) tank = root.AddComponent<GasTankItemExtension>();
                var so = new SerializedObject(tank);
                so.FindProperty("_contents.OxygenMoles").floatValue = contents.OxygenMoles;
                so.FindProperty("_contents.PlasmaMoles").floatValue = contents.PlasmaMoles;
                so.FindProperty("_volume").floatValue = volume;
                so.FindProperty("_initialTemperatureK").floatValue = AtmosConstants.StandardTemperature;
                so.ApplyModifiedPropertiesWithoutUndo();

                var device = root.GetComponent<BreakableDevice>();
                if (device == null) device = root.AddComponent<BreakableDevice>();
                var deviceSo = new SerializedObject(device);
                deviceSo.FindProperty("_maxIntegrity").floatValue = maxIntegrity;
                deviceSo.FindProperty("_sparksOnBreak").boolValue = false;
                deviceSo.FindProperty("_ownerDescribesDamage").boolValue = true;
                deviceSo.FindProperty("_debrisKind").enumValueIndex = (int)DebrisKind.Metal;
                deviceSo.ApplyModifiedPropertiesWithoutUndo();

                if (root.GetComponent<GasTankDamageLink>() == null)
                    root.AddComponent<GasTankDamageLink>();
                if (root.GetComponent<CanisterLeakVfx>() == null)
                    root.AddComponent<CanisterLeakVfx>();

                var loop = root.GetComponent<AmbientLoopSource>();
                if (loop == null) loop = root.AddComponent<AmbientLoopSource>();
                var loopSo = new SerializedObject(loop);
                loopSo.FindProperty("_kind").enumValueIndex = (int)AmbientLoopKind.GasLeak;
                loopSo.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        private static void SetSize(GameObject root, SizeClass size)
        {
            var item = new SerializedObject(root.GetComponent<Item>());
            item.FindProperty("_sizeClass").enumValueIndex = (int)size;
            item.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void BuildEmergencyTank()
        {
            const string name = "EmergencyOxygenTank";
            string path = Tanks + name + ".prefab";
            if (DB.LoadAssetAtPath<GameObject>(path) == null) DB.CopyAsset(Tanks + "OxygenTank.prefab", path);

            string referencePath = References + name + ".asset";
            var reference = DB.LoadAssetAtPath<ObjectAssetReference>(referencePath);
            if (reference == null)
            {
                reference = ScriptableObject.CreateInstance<ObjectAssetReference>();
                DB.CreateAsset(reference, referencePath);
            }

            reference.Id = DB.AssetPathToGUID(path);
            reference.Database = ItemsDatabase;
            EditorUtility.SetDirty(reference);

            Mesh mesh = DB.LoadAllAssetsAtPath("Assets/Art/Models/Items/Functional/Generic/AirTanks.fbx")
                .OfType<Mesh>()
                .First(candidate => candidate.name == "TankOxygenEmergency");
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                root.name = name;
                root.GetComponent<MeshFilter>().sharedMesh = mesh;
                var box = root.GetComponent<BoxCollider>();
                box.center = mesh.bounds.center;
                box.size = mesh.bounds.size;
                var item = new SerializedObject(root.GetComponent<Item>());
                item.FindProperty("_asset").objectReferenceValue = reference;
                item.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }

            Configure(path, EmergencyEntry, new GasTankMix { OxygenMoles = EmergencyTankMoles },
                HandheldTankRules.EmergencyTankVolume, EmergencyTankMaxIntegrity, "Emergency Oxygen Tank");

            var db = DB.LoadAssetAtPath<SS3D.Data.AssetDatabases.AssetDatabase>("Assets/Content/Data/Databases/Items.asset");
            AddressableAssetSettingsDefaultObject.Settings.CreateOrMoveEntry(reference.Id, db.AssetGroup).address = name;
            db.Assets[reference.Id] = DB.LoadAssetAtPath<GameObject>(path);
            EditorUtility.SetDirty(db);
        }
    }
}
#endif
