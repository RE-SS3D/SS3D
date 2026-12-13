#if UNITY_EDITOR
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Containers.Editor;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Combat.Editor
{
    /// <summary>
    /// Repeatable import of the M1c ballistic gun (C20R) from the FBX written by
    /// Tools/export_item_meshes.py. It copies the M4's behaviour, takes its own profile, and keeps its
    /// magazine as a child the reload hands to the left hand. Registered by <see cref="RangedPrefabSetup"/>.
    /// The pistols (Stechkin and security pistol) are not built here any more: each prefab is put together by hand from its FBX's own
    /// parts (mesh_body, mesh_slider, root_magazine) and carries a <see cref="FirearmParts"/>, which a rebuild would replace with the baked mesh.
    /// </summary>
    public static class BallisticWeaponPrefabSetup
    {
        public const string C20RPath = Weapons + "C20R.prefab";
        public const string StechkinPath = Weapons + "Stechkin.prefab";
        public const string SecurityPistolPath = Weapons + "SecurityPistol.prefab";

        private const string Weapons = "Assets/Content/WorldObjects/Items/Weapons/";
        private const string Art = "Assets/Art/Models/Items/Weapons/Ranged/Physical/";

        /// <summary>SS14 clips for the C-20r, Stechkin and security pistol (<see cref="CombatAudioTrackIds.SoundsFor"/>).</summary>
        private static readonly string[] Sounds =
        {
            "C20RFire", "SmgMagOut", "SmgMagIn", "SmgCock", "PistolFire", "Mk58Fire", "PistolMagOut", "PistolMagIn", "PistolCock",
        };

        /// <summary>SS3D-Art AR-15 fire selector clicks for the M4's and C-20r's fire mode (<see cref="CombatAudioTrackIds.FireSelectorAuto"/>).</summary>
        private static readonly string[] FireSelectorSounds = { "AR Fire Selector Down", "AR Fire Selector Up" };

        public static int SetupAll()
        {
            foreach (string sound in Sounds)
                ImportedItemPrefab.RegisterSound("Assets/Art/Sound/Items/Weapons/Firearms/SS14/" + sound + ".ogg");
            foreach (string sound in FireSelectorSounds)
                ImportedItemPrefab.RegisterSound("Assets/Art/Sound/Items/Weapons/Firearms/AR-15/" + sound + ".wav");
            Build("C20R", "C-20r SMG", "Rifles/", RangedWeaponProfile.C20R, 2.4f,
                "A compact Syndicate submachine gun. Fast and light-hitting, it needs both hands. Use to reload.");
            DB.SaveAssets();
            return 1;
        }

        private static void Build(string name, string displayName, string category, RangedWeaponProfile profile,
            float weight, string description)
        {
            string model = Art + category + name + ".fbx";
            Mesh mesh = ImportedItemPrefab.BakeMesh(model, name, Art + category + name + "WeaponMesh.asset", false,
                out _, out Material[] sourceMaterials);
            Mesh magazineMesh = ImportedItemPrefab.BakeMesh(model, name + "Magazine",
                Art + category + name + "MagazineMesh.asset", true, out Vector3 magazineOffset, out Material[] magazineMaterials);
            string path = Weapons + name + ".prefab";
            bool isNew = DB.LoadAssetAtPath<GameObject>(path) == null;
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(Weapons + "M4.prefab", path, name);
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                root.name = name;
                ImportedItemPrefab.ReplaceVisual(root, mesh, ImportedItemPrefab.PaletteMaterials(sourceMaterials),
                    "Attachment", "Muzzle", name + "Magazine");
                ImportedItemPrefab.EnsureMeshChild(root, name + "Magazine", magazineMesh,
                    ImportedItemPrefab.PaletteMaterials(magazineMaterials), magazineOffset);
                Bounds bounds = mesh.bounds;
                Transform grip = ImportedItemPrefab.EnsureChild(root, "Attachment");
                Transform muzzle = ImportedItemPrefab.EnsureChild(root, "Muzzle");
                // The source barrel points down Blender -Y, which the FBX export turns into +Z.
                muzzle.localPosition = new Vector3(0f, bounds.max.y - bounds.size.y * 0.2f, bounds.max.z);
                muzzle.localRotation = Quaternion.identity;
                RangedPrefabSetup.PlaceGrip(isNew, grip,
                    new Vector3(0f, bounds.min.y + bounds.size.y * 0.25f, bounds.min.z + bounds.size.z * 0.30f), muzzle);
                // Lying on its side: the thin X axis ends up vertical. The icon shows the side profile.
                ImportedItemPrefab.SetItem(root, reference, displayName, weight, grip, new Vector3(0f, 0f, 90f), false, Vector3.zero);
                SerializedObject extension = new(root.GetComponent<RangedWeaponItemExtension>());
                extension.FindProperty("_magazine").objectReferenceValue = root.transform.Find(name + "Magazine");
                extension.ApplyModifiedPropertiesWithoutUndo();
                RangedPrefabSetup.Configure(root, profile);
                ImportedItemPrefab.WireExamine(root, "items.weapons." + name.ToLowerInvariant(),
                    "Assets/Content/Data/Examine/String/Items/Weapons/" + name + ".asset", displayName, description);
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            ImportedItemPrefab.Register(reference, path, name, "Assets/Content/Data/TileMap/Resources/Items/Weapons");
        }
    }
}
#endif
