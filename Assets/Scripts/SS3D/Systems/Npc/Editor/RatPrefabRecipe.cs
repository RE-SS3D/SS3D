using SS3D.Data.AssetDatabases;
using SS3D.Systems.Combat;
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Navigation;
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using AssetDatabase = UnityEditor.AssetDatabase;
using Object = UnityEngine.Object;

namespace SS3D.Systems.Npc.Editor
{
    /// <summary>
    /// Tier-B recipe (2026-07_editor-tooling-tiers.md): the rat and the hostile rat (npcs.md §8), each grey or brown, built
    /// by <see cref="NpcPrefabBuilder"/> from SS3D-Art's <c>RatGrey.fbx</c> and <c>RatBrown.fbx</c>, and the dead rat
    /// items a rat's corpse turns into, baked from the end of each model's Death clip. Each colour has its own controller:
    /// the models' armature roots differ (<c>RatGrey Rig</c>, <c>RatBrown Rig</c>), so one model's clips don't bind on the other. Profiles are filled only when first made; delete one to take these numbers again. Safe to rerun.
    /// </summary>
    public static class RatPrefabRecipe
    {
        public const string Folder = "Assets/Content/WorldObjects/Entities/Fauna/Rat";
        public const string ModelFolder = "Assets/Art/Models/Entities/Creatures/Animals/Mammals/Rat/";
        public const string ItemFolder = "Assets/Content/WorldObjects/Items/Consumable/Food/General/Vermin/";

        private const string ItemTemplate = "Assets/Content/WorldObjects/Items/Consumable/Food/General/Fruit/Banana.prefab";
        private const string MapItemFolder = "Assets/Content/Data/TileMap/Resources/Items/Consumables/Food/General/Vermin";
        private const string ItemExamineFolder = "Assets/Content/Data/Examine/String/Items/Consumable/Food/General/Vermin/";

        /// <summary>/tg/ mouse desc, without the cable line (rats chew no cables yet).</summary>
        private const string RatDescription = "This cute little guy scurries off whenever anyone comes near. Isn't he adorable?";

        /// <summary>/tg/ <c>/mouse/rat</c> desc.</summary>
        private const string HostileRatDescription = "They're a nasty, ugly, evil, disease-ridden rodent with anger issues.";

        /// <summary>/tg/ deadmouse desc, without the lizard line.</summary>
        private const string DeadRatDescription = "They look like somebody dropped the bass on it.";

        /// <summary>Map editor glyphs (game-icons.net): a mouse for the rat, an upright rat for the hostile one.</summary>
        private const string RatIcon = "Assets/Art/Icons/External/lorc/mouse.svg";
        private const string HostileRatIcon = "Assets/Art/Icons/External/delapouite/rat.svg";

        /// <summary>
        /// A hostile rat is drawn bigger than a rat, so it reads as the one that bites before it charges (/tg/ gives
        /// <c>/mouse/rat</c> its own rat sprite rather than the mouse's).
        /// </summary>
        private const float HostileRatScale = 1.4f;

        private static readonly string[] Colours = { "Grey", "Brown" };

        public static void SetupAll()
        {
            List<NpcActor> rats = new();
            List<NpcActor> hostile = new();
            foreach (string colour in Colours)
            {
                ObjectAssetReference deadRat = BuildDeadRat(colour);
                NpcActor rat = NpcPrefabBuilder.Build(Spec($"Rat{colour}", colour, "rat", "rat", RatDescription, InitRat));
                SetCorpseItem(rat.Profile, deadRat);
                rats.Add(rat);
                hostile.Add(NpcPrefabBuilder.Build(Spec($"HostileRat{colour}", colour, "hostile_rat", "hostile rat",
                    HostileRatDescription, InitHostileRat, HostileRatScale)));
            }

            NpcPrefabBuilder.RegisterCatalog("rat", NpcPrefabBuilder.LoadIcon(RatIcon), rats[0],
                rats.GetRange(1, rats.Count - 1).ToArray());
            NpcPrefabBuilder.RegisterCatalog("hostilerat", NpcPrefabBuilder.LoadIcon(HostileRatIcon), hostile[0],
                hostile.GetRange(1, hostile.Count - 1).ToArray());
            AssetDatabase.SaveAssets();
        }

        private static NpcPrefabSpec Spec(string name, string colour, string examineKey, string displayName, string description,
            Action<NpcProfile> init, float scale = 1f) => new()
        {
            Name = name,
            Folder = Folder,
            ModelPath = ModelPath(colour),
            ControllerName = $"Rat{colour}",
            CatalogId = null, // Registered with its other colour, below.
            ExamineKey = examineKey,
            ExamineName = displayName,
            ExamineDescription = description,
            ModelOffset = Vector3.zero,
            ModelScale = scale,
            Collider = NpcColliderShape.Capsule,

            // Head and body, not the tail: a ~0.3 m target on the Characters layer for the mouse ray (decision 13).
            ColliderCenter = new Vector3(0f, 0.12f, 0.05f) * scale,
            ColliderLength = 0.45f * scale,
            InitProfile = profile =>
            {
                profile.DisplayName = displayName;
                init(profile);
            },
            BuildController = BuildController,
        };

        private static string ModelPath(string colour) => $"{ModelFolder}Rat{colour}.fbx";

        /// <summary>
        /// npcs.md §8: /tg/ mouse health 5 ×1.6, a 1.5 m/s scurry and SS14 <c>MobMouse</c>'s 5 m/s sprint, not solid,
        /// uncapped, /tg/'s 25 % a second random step and 1 a second (scaled) in bad air.
        /// </summary>
        private static void InitRat(NpcProfile profile)
        {
            InitWalker(profile);
            profile.Temperament = NpcTemperament.Timid;
            profile.Solid = false;
            profile.CountsTowardCap = false;
            profile.MaxHealth = 8f;
            profile.MaxStamina = 8f;
            profile.CruiseSpeed = 1.5f;
            profile.ChaseSpeed = 5f;
            profile.VisionRange = NpcBrainSettings.TimidFleeDistance;
            profile.StepChancePerSecond = 0.25f;
            profile.SpinChancePerSecond = 0f;
            profile.SqueakSoundIds = new string[] { NpcAudioTrackIds.MouseSqueak };
        }

        /// <summary>
        /// npcs.md §8: /tg/ rat health 15 ×1.6, SS14 <c>MobRatServant</c>'s 3.5 m/s chase, a carp's senses, a leg bite
        /// (8 slash, 0.3 s wind-up, /tg/'s 2 s cooldown); no fleeing, healing or breaking through.
        /// </summary>
        private static void InitHostileRat(NpcProfile profile)
        {
            InitWalker(profile);
            profile.Temperament = NpcTemperament.Hostile;
            profile.Solid = true;
            profile.CountsTowardCap = true;
            profile.MaxHealth = 24f;
            profile.MaxStamina = 24f;
            profile.CruiseSpeed = 1.5f;
            profile.ChaseSpeed = 3.5f;
            profile.VisionRange = 7f;
            profile.LeashRange = 14f;
            profile.WanderRadius = 6f;
            profile.BiteWindup = 0.3f;
            profile.BiteCooldown = 2f;
            profile.BiteReach = 0.9f;
            profile.Bite = MeleeWeaponProfile.RatBite;
            profile.BiteZones = NpcBiteZones.Legs();
            profile.DownedBiteZones = NpcBiteZones.CarpSpread();
            profile.SqueakSoundIds = new string[] { NpcAudioTrackIds.MouseSqueak };
        }

        private static void InitWalker(NpcProfile profile)
        {
            profile.NavMode = NavMode.Walker;
            profile.BreaksObstacles = false;
            profile.HoverHeight = 0f;
            profile.LowHoverHeight = 0f;
            profile.CorpseHeight = 0f;
            profile.BodyRadius = 0.15f;
            profile.FleeBelow = 0f;
            profile.RegenPerSecond = 0f;
            profile.AtmosDamagePerSecond = 1.6f;
            profile.BarkChancePerSecond = 0f;
        }

        /// <summary>The dead rat's Items entry, as the reference <c>ItemSubSystem.SpawnItemAtRest</c> takes.</summary>
        private static void SetCorpseItem(NpcProfile profile, ObjectAssetReference reference)
        {
            if (profile.CorpseItem == reference)
            {
                return;
            }

            profile.CorpseItem = reference;
            EditorUtility.SetDirty(profile);
        }

        /// <summary>
        /// Idle, Walk and Run blend on speed. Death plays in <see cref="NpcActor.DeathClipSeconds"/>; its last frame is the
        /// dead rat item's pose, so the swap a beat later doesn't jump.
        /// </summary>
        private static void BuildController(AnimatorController controller, NpcProfile profile, Func<string, AnimationClip> clip)
        {
            NpcPrefabBuilder.AddDriverParameters(controller);
            AnimatorState move = controller.CreateBlendTreeInController("Move", out BlendTree tree);
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = "Speed";
            tree.useAutomaticThresholds = false;
            tree.AddChild(clip("Idle"), 0f);
            tree.AddChild(clip("Walk"), profile.CruiseSpeed);
            tree.AddChild(clip("Run"), profile.ChaseSpeed);
            AnimationClip death = clip("Death");
            AnimationClip attack = clip("Attack");
            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            // The bite lands mid-clip, at the end of the wind-up.
            NpcPrefabBuilder.AddActions(machine, move, attack, attack.length * 0.5f / profile.BiteWindup, clip("Hit"), death);
            foreach (ChildAnimatorState child in machine.states)
            {
                if (child.state.name == death.name)
                {
                    child.state.speed = death.length / NpcActor.DeathClipSeconds;
                }
            }
        }

        /// <summary>The dead rat item of one colour (the model's mesh in the last frame of Death, lying where the rat lay); its Items reference.</summary>
        private static ObjectAssetReference BuildDeadRat(string colour)
        {
            string name = $"DeadRat{colour}";
            string path = ItemFolder + name + ".prefab";
            NpcPrefabBuilder.EnsureFolder(ItemFolder.TrimEnd('/'));
            Mesh mesh = BakeDeathPose(ModelPath(colour), ItemFolder + name + "Mesh.asset", out Material[] materials);
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(ItemTemplate, path, name);
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                root.name = name;
                ImportedItemPrefab.ReplaceVisual(root, mesh, materials, "Attachment");
                Transform grip = ImportedItemPrefab.EnsureChild(root, "Attachment");
                grip.localPosition = mesh.bounds.center;
                grip.localRotation = Quaternion.identity;
                ImportedItemPrefab.SetItem(root, reference, "Dead Rat", ItemSizeWeightTable.WeightOf($"Consumable/Food/General/Vermin/{name}"),
                    grip, Vector3.zero, restsUpright: true, null); // It lies as the rat died: legs up, taller than wide.
                SerializedObject item = new(root.GetComponent<Item>());
                item.FindProperty("_sizeClass").enumValueIndex = (int)ItemSizeWeightTable.SizeOf($"Consumable/Food/General/Vermin/{name}");
                item.ApplyModifiedPropertiesWithoutUndo();
                ImportedItemPrefab.WireExamine(root, "items.food.dead_rat", ItemExamineFolder + "DeadRat.asset", "Dead Rat",
                    DeadRatDescription);
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            ImportedItemPrefab.Register(reference, path, name, MapItemFolder);
            return reference;
        }

        /// <summary>Bakes the skinned mesh at the end of the Death clip, in the model root's space, into a mesh asset.</summary>
        private static Mesh BakeDeathPose(string modelPath, string assetPath, out Material[] materials)
        {
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            GameObject posed = Object.Instantiate(model);
            try
            {
                posed.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                AnimationClip death = null;
                foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(modelPath))
                {
                    if (asset is AnimationClip clip && clip.name == "Death")
                    {
                        death = clip;
                    }
                }

                if (death == null)
                {
                    throw new InvalidOperationException($"{modelPath} has no Death clip");
                }

                death.SampleAnimation(posed, death.length);
                SkinnedMeshRenderer skin = posed.GetComponentInChildren<SkinnedMeshRenderer>();
                materials = skin.sharedMaterials;
                Mesh baked = new();
                skin.BakeMesh(baked, true);
                Matrix4x4 toRoot = posed.transform.worldToLocalMatrix * skin.transform.localToWorldMatrix;
                Vector3[] vertices = baked.vertices;
                Vector3[] normals = baked.normals;
                for (int i = 0; i < vertices.Length; i++)
                {
                    vertices[i] = toRoot.MultiplyPoint3x4(vertices[i]);
                }

                for (int i = 0; i < normals.Length; i++)
                {
                    normals[i] = toRoot.MultiplyVector(normals[i]).normalized;
                }

                baked.vertices = vertices;
                baked.normals = normals;
                baked.RecalculateBounds();
                baked.name = System.IO.Path.GetFileNameWithoutExtension(assetPath);
                return SaveMesh(baked, assetPath);
            }
            finally
            {
                Object.DestroyImmediate(posed);
            }
        }

        /// <summary>Writes into the existing asset on a rerun, so prefabs keep their reference to it.</summary>
        private static Mesh SaveMesh(Mesh mesh, string assetPath)
        {
            Mesh saved = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (saved == null)
            {
                AssetDatabase.CreateAsset(mesh, assetPath);
                return mesh;
            }

            saved.Clear();
            saved.vertices = mesh.vertices;
            saved.normals = mesh.normals;
            saved.tangents = mesh.tangents;
            List<Vector2> uvs = new();
            mesh.GetUVs(0, uvs);
            saved.SetUVs(0, uvs);
            saved.subMeshCount = mesh.subMeshCount;
            for (int i = 0; i < mesh.subMeshCount; i++)
            {
                saved.SetTriangles(mesh.GetTriangles(i), i);
            }

            saved.RecalculateBounds();
            Object.DestroyImmediate(mesh);
            EditorUtility.SetDirty(saved);
            return saved;
        }
    }
}
