using System;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace SS3D.Systems.Npc.Editor
{
    /// <summary>
    /// Tier-B recipe (2026-07_editor-tooling-tiers.md): the space carp, built by <see cref="NpcPrefabBuilder"/> from its model
    /// and its swim blend. Safe to rerun.
    /// </summary>
    public static class SpaceCarpPrefabRecipe
    {
        public const string Folder = "Assets/Content/WorldObjects/Entities/Fauna/SpaceCarp";
        public const string ModelPath = "Assets/Art/Models/Entities/Creatures/Aliens/Xenobiology/SpaceCarp.fbx";

        /// <summary>The model's pivot is behind its eyes; this brings its middle over the collider.</summary>
        private const float ModelForwardOffset = 0.2f;

        /// <summary>The bite's contact frame, 0.25 s into the clip, plays at the end of <see cref="NpcProfile.BiteWindup"/>.</summary>
        private const float AttackContactSeconds = 0.25f;

        public static readonly NpcPrefabSpec Spec = new()
        {
            Name = "SpaceCarp",
            Folder = Folder,
            ModelPath = ModelPath,
            CatalogId = "carp",
            ExamineKey = "space_carp",
            ExamineName = "space carp",
            ExamineDescription = "A ferocious, fang-bearing creature that resembles a fish.",
            ModelOffset = Vector3.forward * ModelForwardOffset,
            BuildController = BuildController,
        };

        public static string PrefabPath => Spec.PrefabPath;

        public static void SetupAll() => NpcPrefabBuilder.Build(Spec);

        /// <summary>Swimming blends Idle, Swim and Burst on speed, then the shared bite, flinch and death.</summary>
        private static void BuildController(AnimatorController controller, NpcProfile profile, Func<string, AnimationClip> clip)
        {
            NpcPrefabBuilder.AddDriverParameters(controller);
            AnimatorState swim = controller.CreateBlendTreeInController("Swim", out BlendTree tree);
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = "Speed";
            tree.useAutomaticThresholds = false;
            tree.AddChild(clip("Idle"), 0f);
            tree.AddChild(clip("Swim"), profile.CruiseSpeed);
            tree.AddChild(clip("Burst"), profile.ChaseSpeed);
            NpcPrefabBuilder.AddActions(controller.layers[0].stateMachine, swim, clip("Attack"),
                AttackContactSeconds / profile.BiteWindup, clip("Hit"), clip("Death"));
        }
    }

    /// <summary>The NPC domain's "Run All" entry (tier B): every NPC prefab recipe.</summary>
    public static class NpcPrefabRecipes
    {
        [MenuItem("SS3D/NPC/Run All NPC Prefab Recipes")]
        public static void RunAll()
        {
            SpaceCarpPrefabRecipe.SetupAll();
            CorgiPrefabRecipe.SetupAll();
            RatPrefabRecipe.SetupAll();
        }
    }
}
