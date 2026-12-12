using SS3D.Systems.Navigation;
using System;
using UnityEditor.Animations;
using UnityEngine;

namespace SS3D.Systems.Npc.Editor
{
    /// <summary>
    /// Tier-B recipe (2026-07_editor-tooling-tiers.md): Ian and a generic corgi (npcs.md §8), built by
    /// <see cref="NpcPrefabBuilder"/> from SS3D-Art's <c>Corgi.fbx</c>. The two share one controller. Profiles are filled
    /// only when first made; delete one to take these numbers again.
    /// </summary>
    public static class CorgiPrefabRecipe
    {
        public const string Folder = "Assets/Content/WorldObjects/Entities/Fauna/Corgi";
        public const string ModelPath = "Assets/Art/Models/Entities/Creatures/Animals/Mammals/Corgi/Corgi.fbx";

        /// <summary>/tg/ <c>corgi.dm</c>'s desc.</summary>
        private const string CorgiDescription = "They're a corgi.";

        public static readonly NpcPrefabSpec Ian = Spec("Ian", "ian", "ian", "Ian", "The station's beloved corgi.", properName: true);

        public static readonly NpcPrefabSpec Corgi = Spec("Corgi", "corgi", "corgi", "corgi", CorgiDescription, properName: false);

        public static void SetupAll()
        {
            NpcPrefabBuilder.Build(Ian);
            NpcPrefabBuilder.Build(Corgi);
        }

        private static NpcPrefabSpec Spec(string name, string id, string examineKey, string displayName, string description,
            bool properName) => new()
        {
            Name = name,
            Folder = Folder,
            ModelPath = ModelPath,
            ControllerName = "Corgi",
            CatalogId = id,
            IconPath = "Assets/Art/Icons/External/delapouite/sitting-dog.svg",
            ExamineKey = examineKey,
            ExamineName = displayName,
            ExamineDescription = description,
            ModelOffset = Vector3.zero,
            Collider = NpcColliderShape.Capsule,
            ColliderCenter = new Vector3(0f, 0.25f, 0.03f),
            ColliderLength = 0.8f,
            InitProfile = profile => InitProfile(profile, displayName, properName),
            BuildController = BuildController,
        };

        /// <summary>
        /// npcs.md §8 and the plan's decision log: /tg/ health 20 ×1.6, stamina matching it, no healing; a 1.2 m/s stroll and
        /// a 3 m/s run off (slower than a running person, owner 2026-12-12); /tg/'s idle_dog chances; air damage 1 a second ×1.6.
        /// </summary>
        private static void InitProfile(NpcProfile profile, string displayName, bool properName)
        {
            profile.DisplayName = displayName;
            profile.ProperName = properName;
            profile.NavMode = NavMode.Walker;
            profile.Temperament = NpcTemperament.Pet;
            profile.Solid = true;
            profile.BreaksObstacles = false;
            profile.CountsTowardCap = false;
            profile.MaxHealth = 32f;
            profile.MaxStamina = 32f;
            profile.CruiseSpeed = 1.2f;
            profile.ChaseSpeed = 3f;
            profile.HoverHeight = 0f;
            profile.LowHoverHeight = 0f;
            profile.CorpseHeight = 0f;
            profile.BodyRadius = 0.25f;
            profile.FleeBelow = 0f;
            profile.RegenPerSecond = 0f;
            profile.AtmosDamagePerSecond = 1.6f;
            profile.VisionRange = 9f;
            profile.LeashRange = 14f;
            profile.WanderRadius = 1f;
            profile.StepChancePerSecond = 0.05f;
            profile.SpinChancePerSecond = 0.02f;
            profile.BarkChancePerSecond = 0.01f;
            profile.BarkSoundIds = new string[] { NpcAudioTrackIds.DogBark1, NpcAudioTrackIds.DogBark2, NpcAudioTrackIds.DogBark3 };
            profile.HappySoundIds = new string[] { NpcAudioTrackIds.SmallDogBarkHappy };
        }

        /// <summary>Idle, Walk and Run blend on speed; Attack is wired for the driver but a pet never bites.</summary>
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
            NpcPrefabBuilder.AddActions(controller.layers[0].stateMachine, move, clip("Attack"), 1f, clip("Hit"), clip("Death"));
        }
    }
}
