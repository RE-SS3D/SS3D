#if UNITY_EDITOR
using FishNet.Object;
using SS3D.Editor.PrefabKit;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Construction;
using SS3D.Systems.Electricity.Editor;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Containers.Editor;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Combat.Editor
{
    /// <summary>
    /// Wires Phase 1 melee extensions onto hand and tool prefabs (PrefabUtility — not Human.prefab).
    /// </summary>
    public static class MeleePrefabSetup
    {
        private const string HandLeft = "Assets/Content/WorldObjects/Entities/Humanoids/Human/HumanBodyParts/HumanHandLeft.prefab";
        private const string HandRight = "Assets/Content/WorldObjects/Entities/Humanoids/Human/HumanBodyParts/HumanHandRight.prefab";
        private const string Crowbar = "Assets/Content/WorldObjects/Items/Functional/Tools/Engineering/Crowbar.prefab";
        private const string Hatchet = "Assets/Content/WorldObjects/Items/Functional/Tools/Botany/Hatchet.prefab";
        private const string KitchenKnife = "Assets/Content/WorldObjects/Items/Functional/Tools/Kitchen/KitchenKnife.prefab";
        // A copy of the knife until it has a model of its own (DisposalParcelPrefabSetup).
        private const string BoxCutter = "Assets/Content/WorldObjects/Items/Functional/Tools/Logistics/BoxCutter.prefab";
        public const string StunBaton = "Assets/Content/WorldObjects/Items/Weapons/StunBaton.prefab";
        private const string StunBatonArt = "Assets/Art/Models/Items/Weapons/Melee/Blunt/";

        /// <summary>/tg/ <c>/obj/item/melee/baton/security/loaded</c> comes with a high-capacity cell: ten stuns.</summary>
        private const string StunBatonStartingCell = "Assets/Content/WorldObjects/Items/Functional/Parts/PowerCells/PowerCellHigh.prefab";

        /// <summary>The same palette with no emission: the baton's head while it is switched off.</summary>
        private const string PaletteMaterial = "Assets/Content/WorldObjects/World/Materials/Palette.mat";

        private const string StunBatonLightName = "StunBatonLight";

        /// <summary>/tg/ <c>LIGHT_COLOR_ORANGE</c> (#FA9632).</summary>
        private static readonly Color StunBatonLightColour = new(250f / 255f, 150f / 255f, 50f / 255f);

        /// <summary>BatchMode: <c>-executeMethod SS3D.Systems.Combat.Editor.MeleePrefabSetup.SetupBatch</c>
        /// Prefer <see cref="CombatContentPrefabRecipes.RunAllBatch"/> for domain re-runs.</summary>
        public static void SetupBatch()
        {
            int updated = SetupAll();
            Debug.Log($"[MeleePrefabSetup] Updated {updated} prefabs.");
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(updated > 0 ? 0 : 1);
            }
        }

        public static int SetupAll()
        {
            int updated = 0;
            if (EnsureHandMelee(HandLeft))
            {
                updated++;
            }

            if (EnsureHandMelee(HandRight))
            {
                updated++;
            }

            if (EnsureWeapon(Crowbar, MeleeWeaponProfile.Crowbar))
            {
                updated++;
            }

            if (EnsureWeapon(Hatchet, MeleeWeaponProfile.Hatchet))
            {
                updated++;
            }

            if (EnsureWeapon(KitchenKnife, MeleeWeaponProfile.KitchenKnife))
            {
                updated++;
            }

            if (EnsureWeapon(BoxCutter, MeleeWeaponProfile.KitchenKnife))
            {
                updated++;
            }

            BuildStunBaton();
            if (EnsureWeapon(StunBaton, MeleeWeaponProfile.StunBaton))
            {
                updated++;
            }

            SetupStunBatonPower();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return updated;
        }

        /// <summary>
        /// The stun baton's prefab from Tools/export_item_meshes.py output, copied from the crowbar for its melee
        /// wiring; the profile is applied by <see cref="EnsureWeapon"/> afterwards.
        /// </summary>
        private static void BuildStunBaton()
        {
            Mesh mesh = ImportedItemPrefab.BakeMesh(StunBatonArt + "StunBaton.fbx", "StunBaton", StunBatonArt + "StunBatonMesh.asset",
                false, out _, out Material[] sourceMaterials);
            SS3D.Data.AssetDatabases.ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(Crowbar, StunBaton, "StunBaton");
            GameObject root = PrefabUtility.LoadPrefabContents(StunBaton);
            try
            {
                root.name = "StunBaton";
                // A baton is no prying tool.
                if (root.TryGetComponent(out ConstructionTool tool)) Object.DestroyImmediate(tool);
                Quaternion gripRotation = DB.LoadAssetAtPath<GameObject>(Crowbar).GetComponent<SS3D.Systems.Inventory.Items.Item>()
                    .AttachmentPoint.localRotation;
                ImportedItemPrefab.ReplaceVisual(root, mesh, ImportedItemPrefab.PaletteMaterials(sourceMaterials), "Attachment");
                Transform grip = ImportedItemPrefab.EnsureChild(root, "Attachment");
                // The handle is the low end of the upright source mesh.
                grip.localPosition = new Vector3(0f, mesh.bounds.min.y + mesh.bounds.size.y * 0.12f, 0f);
                grip.localRotation = gripRotation;
                ImportedItemPrefab.SetItem(root, reference, "Stun Baton", 1f, grip, new Vector3(0f, 0f, 90f), false, Vector3.zero);
                ImportedItemPrefab.WireExamine(root, "items.weapons.stunbaton",
                    "Assets/Content/Data/Examine/String/Items/Weapons/StunBaton.asset", "Stun Baton",
                    "A Security baton with a charged head. A hit knocks the target down and tires them out; it goes through armor.");
                PrefabUtility.SaveAsPrefabAsset(root, StunBaton);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            ImportedItemPrefab.Register(reference, StunBaton, "StunBaton", "Assets/Content/Data/TileMap/Resources/Items/Weapons");
        }

        /// <summary>
        /// The stun baton's power (combat.md §5): <see cref="StunBaton"/> with a hidden one-cell slot, packed with a
        /// high-capacity cell when it spawns, and <see cref="StunBatonVisuals"/>' glowing head and small orange light. Safe to
        /// run again: it overwrites what it owns and keeps the slot and light it already made.
        /// </summary>
        public static bool SetupStunBatonPower()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(StunBaton);
            if (root == null)
            {
                Debug.LogError($"[MeleePrefabSetup] Missing {StunBaton}");
                return false;
            }

            try
            {
                AttachedContainer slot = PowerCellPrefabSetup.EnsureSlot(root.transform);
                if (!root.TryGetComponent(out StunBaton baton))
                {
                    baton = root.AddComponent<StunBaton>();
                }

                SerializedObject batonSo = new(baton);
                batonSo.FindProperty("_cellSlot").objectReferenceValue = slot;
                batonSo.FindProperty("_startingCell").objectReferenceValue = DB.LoadAssetAtPath<GameObject>(StunBatonStartingCell);
                batonSo.ApplyModifiedPropertiesWithoutUndo();

                MeshRenderer body = root.GetComponent<MeshRenderer>();
                Material palette = DB.LoadAssetAtPath<Material>(PaletteMaterial);
                if (!root.TryGetComponent(out StunBatonVisuals visuals))
                {
                    visuals = root.AddComponent<StunBatonVisuals>();
                }

                SerializedObject visualsSo = new(visuals);
                // The head is the material that isn't the plain palette; on a re-run the stored index still says which.
                int head = System.Array.FindIndex(body.sharedMaterials, material => material != null && material != palette);
                if (head < 0)
                {
                    head = visualsSo.FindProperty("_headMaterialIndex").intValue;
                }

                visualsSo.FindProperty("_light").objectReferenceValue = EnsureStunBatonLight(root.transform, body);
                visualsSo.FindProperty("_body").objectReferenceValue = body;
                visualsSo.FindProperty("_headMaterialIndex").intValue = head;
                visualsSo.FindProperty("_headOff").objectReferenceValue = palette;
                if (body.sharedMaterials[head] != palette)
                {
                    visualsSo.FindProperty("_headOn").objectReferenceValue = body.sharedMaterials[head];
                }

                visualsSo.ApplyModifiedPropertiesWithoutUndo();

                NetworkPrefabBehaviours.Rebuild(root.GetComponent<NetworkObject>());
                PrefabUtility.SaveAsPrefabAsset(root, StunBaton);
                Debug.Log($"[MeleePrefabSetup] Stun baton power on {StunBaton}");
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>
        /// /tg/'s <c>light_range = 1.5</c>, <c>light_power = 0.5</c>: a small warm glow at the head, the top of the upright
        /// mesh, off until the baton is switched on.
        /// </summary>
        private static Light EnsureStunBatonLight(Transform root, MeshRenderer body)
        {
            Transform existing = root.Find(StunBatonLightName);
            GameObject lightObject = existing != null ? existing.gameObject : new GameObject(StunBatonLightName);
            if (existing == null)
            {
                lightObject.transform.SetParent(root, false);
            }

            Bounds bounds = body.GetComponent<MeshFilter>().sharedMesh.bounds;
            Vector3 head = new(bounds.center.x, bounds.max.y - (bounds.size.y * 0.1f), bounds.center.z);
            lightObject.transform.localPosition = root.InverseTransformPoint(body.transform.TransformPoint(head));
            lightObject.transform.localRotation = Quaternion.identity;

            if (!lightObject.TryGetComponent(out Light light))
            {
                light = lightObject.AddComponent<Light>();
            }

            light.type = LightType.Point;
            light.color = StunBatonLightColour;
            light.range = 1.5f;
            light.intensity = 1f;
            light.shadows = LightShadows.None;
            light.enabled = false;
            return light;
        }

        private static bool EnsureHandMelee(string path)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            if (root == null)
            {
                Debug.LogError($"[MeleePrefabSetup] Missing {path}");
                return false;
            }

            try
            {
                if (!root.TryGetComponent(out HandMeleeExtension _))
                {
                    root.AddComponent<HandMeleeExtension>();
                }

                PrefabUtility.SaveAsPrefabAsset(root, path);
                Debug.Log($"[MeleePrefabSetup] Hand melee on {path}");
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        public static bool EnsureWeapon(string path, MeleeWeaponProfile profile)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            if (root == null)
            {
                Debug.LogError($"[MeleePrefabSetup] Missing {path}");
                return false;
            }

            try
            {
                if (!root.TryGetComponent(out MeleeWeaponItemExtension extension))
                {
                    extension = root.AddComponent<MeleeWeaponItemExtension>();
                }

                SerializedObject so = new(extension);
                so.FindProperty("_profile.BruteDamage").floatValue = profile.BruteDamage;
                so.FindProperty("_profile.BurnDamage").floatValue = profile.BurnDamage;
                so.FindProperty("_profile.WindupSeconds").floatValue = profile.WindupSeconds;
                so.FindProperty("_profile.RecoverySeconds").floatValue = profile.RecoverySeconds;
                so.FindProperty("_profile.StaminaCost").floatValue = profile.StaminaCost;
                so.FindProperty("_profile.BruteType").enumValueIndex = (int)profile.BruteType;
                so.FindProperty("_profile.StaminaDamage").floatValue = profile.StaminaDamage;
                so.FindProperty("_profile.KnockdownSeconds").floatValue = profile.KnockdownSeconds;
                SerializedProperty structuralForce = so.FindProperty("_profile.StructuralForce");
                if (structuralForce != null)
                {
                    structuralForce.floatValue = profile.StructuralForce;
                }

                so.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(root, path);
                Debug.Log($"[MeleePrefabSetup] Weapon melee on {path}");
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
