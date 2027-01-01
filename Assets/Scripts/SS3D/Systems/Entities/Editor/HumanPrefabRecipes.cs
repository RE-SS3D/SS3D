#if UNITY_EDITOR
using SS3D.Systems.Combat.Editor;
using SS3D.Systems.Inventory.Containers.Editor;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Entities.Editor
{
    /// <summary>
    /// Single discoverable entry point for every registered <c>Human.prefab</c> recipe tool — the
    /// "recipe" convention named in Documents/architecture/systems/entities-prefab-recipes.md § Extension points and
    /// 2026-07_editor-tooling-tiers.md tier B: a <see cref="PrefabUtility"/>-based static per concern,
    /// registered here, instead of an agent needing tribal knowledge of which scattered menu items
    /// exist or need re-running after a merge. Add a line here whenever a new recipe targeting
    /// <c>Human.prefab</c> or its body-part prefabs is added.
    /// </summary>
    /// <remarks>
    /// Scoped to recipes that mutate <c>Human.prefab</c>/its nested body-part prefabs specifically.
    /// Recipes for unrelated prefabs (e.g. <c>MeleePrefabSetup</c> on hand tools, <c>StorageContainerPrefabSetup</c>
    /// on backpacks/lockers) live on their own domain aggregators — they are not included here.
    /// </remarks>
    public static class HumanPrefabRecipes
    {
        [MenuItem("SS3D/Entities/Run All Human Prefab Recipes")]
        public static void RunAllMenu()
        {
            int devHacksRemoved = HumanPrefabHygiene.RemoveDevHacks();
            int missingScriptsRemoved = HumanPrefabHygiene.RemoveMissingScripts();
            int containerInteractiveStripped = BodyPartContainerInteractiveStrip.StripAll();
            bool handsRewired = HandsPrefabSetup.Wire();
            bool speechEmitterAdded = HumanPrefabHygiene.EnsureLocalSpeechEmitter();
            bool combatNetworkWired = CombatInteractionNetworkPrefabSetup.Wire();
            bool bodyDragAdded = BodyDraggablePrefabSetup.Wire();
            bool substanceContainerStripped = SS3D.Systems.Substances.Editor.HumanSubstanceContainerStrip.Strip();

            // Recipes that remove a component directly on a nested body-part prefab (e.g. the strip
            // above) don't retroactively refresh Human.prefab's own stripped mirror of that instance —
            // always resync last regardless of what the other recipes did. See HumanPrefabHygiene
            // .ResyncNestedPrefabInstances and entities.md § Pitfalls.
            ExoSuitPrefabSetup.Wire();
            SuitStoragePrefabSetup.Wire();
            bool bodyMotionAdded = HumanBodyMotionPrefabSetup.Wire();
            (int channelsRemoved, bool poseSyncAdded) = BodyTimelinePrefabSetup.Wire();
            bool predictionSet = BodyPredictionPrefabSetup.Wire();
            bool ghostJumpWired = GhostJumpPrefabSetup.Wire();
            bool ghostAbilitiesWired = GhostAbilitiesPrefabSetup.Wire();
            bool gearAbilitiesWired = EvaGearAbilitiesPrefabSetup.Wire();
            bool carriedAbilitiesAdded = CarriedAbilitiesPrefabSetup.Wire();
            bool helmetLightWired = HelmetLightPrefabSetup.Wire();
            int footstepClips = FootstepContentSetup.RegisterSounds();
            bool footstepsAdded = FootstepContentSetup.WireHuman();
            bool sootWired = CharacterSootPrefabSetup.Wire();
            bool bodyReagentsWired = BodyReagentsPrefabSetup.Wire();
            bool wasteWired = BodyWastePrefabSetup.Wire();
            bool bodyPartsSet = HumanBodyPartsPrefabSetup.Wire();
            bool radiationAdded = HumanRadiationPrefabSetup.Wire();
            bool hungerAdded = HungerPrefabSetup.Wire();
            bool jointLimitsSet = RagdollJointLimitsPrefabSetup.Wire();
            bool idHoldWired = IdHoldPrefabSetup.Wire();
            bool fallDownWired = FallDownActionPrefabSetup.Wire();
            bool restraintWired = BodyRestraintPrefabSetup.Wire();
            bool mouthAdded = MouthPresenterPrefabSetup.Wire();
            bool hairShapesCleared = BuiltInHairPrefabSetup.Wire();
            HumanPrefabHygiene.ResyncNestedPrefabInstances();
            bool skeletonBuilt = HumanSkeletonPrefabSetup.Wire();

            EditorUtility.DisplayDialog(
                "Human Prefab Recipes",
                $"Removed {devHacksRemoved} dev-only component(s).\n" +
                $"Removed {missingScriptsRemoved} component(s) with a deleted script.\n" +
                $"Stripped root ContainerInteractive from {containerInteractiveStripped} prefab(s).\n" +
                $"Hands wiring: {(handsRewired ? "rewired" : "already correct")}.\n" +
                $"LocalSpeechEmitter: {(speechEmitterAdded ? "added" : "already present")}.\n" +
                $"CombatInteractionNetwork: {(combatNetworkWired ? "added/wired" : "already present")}.\n" +
                $"BodyDraggable: {(bodyDragAdded ? "added" : "already present")}.\n" +
                $"SubstanceContainer strip: {(substanceContainerStripped ? "stripped" : "already clean")}.\n" +
                $"Reach IK and turn lean: {(bodyMotionAdded ? "added" : "already present")}.\n" +
                $"Body timeline: removed {channelsRemoved} network transform/animator component(s), BodyTimeline {(poseSyncAdded ? "added" : "already present")}.\n" +
                $"Predicted walking: {(predictionSet ? "turned on" : "already on")}.\n" +
                $"Ghost jump ability: {(ghostJumpWired ? "wired" : "already wired")}.\n" +
                $"Ghost follow, darkness, Admin Interact, machine viewing, pointing, Hide ghosts: {(ghostAbilitiesWired ? "wired" : "already wired")}.\n" +
                $"Gear switch abilities: {(gearAbilitiesWired ? "wired" : "already wired")}.\n" +
                $"Carried-item switches (CarriedAbilities): {(carriedAbilitiesAdded ? "added" : "already present")}.\n" +
                $"Helmet lamp: {(helmetLightWired ? "wired" : "already wired")}.\n" +
                $"FootstepAudio: {(footstepsAdded ? "added" : "already present")}; {footstepClips} footstep clip(s) registered.\n" +
                $"CharacterSoot: {(sootWired ? "wired" : "already wired")}.\n" +
                $"BodyReagents (stomach and blood): {(bodyReagentsWired ? "wired" : "already wired")}.\n" +
                $"Body waste (vomit, pee, poop): {(wasteWired ? "wired" : "already wired")}.\n" +
                $"Body parts drawn by the body: {(bodyPartsSet ? "set" : "already set")}.\n" +
                $"BodyRadiation: {(radiationAdded ? "added" : "already present")}.\n" +
                $"HungerController: {(hungerAdded ? "added" : "already present")}.\n" +
                $"Ragdoll limb joint limits: {(jointLimitsSet ? "set" : "already set")}.\n" +
                $"ID slot swing (IDHold): {(idHoldWired ? "added" : "already present")}.\n" +
                $"Fall down by choice (FallDownAction): {(fallDownWired ? "wired" : "already wired")}.\n" +
                $"Handcuffs (BodyRestraint): {(restraintWired ? "wired" : "already wired")}.\n" +
                $"Smokes between the lips (MouthPresenter): {(mouthAdded ? "added" : "already present")}.\n" +
                $"Built-in hair's shapes: {(hairShapesCleared ? "turned off" : "already off")}.\n" +
                $"HumanSkeleton.prefab: {(skeletonBuilt ? "built from Human.prefab" : "NOT built")}.\n" +
                "Resynced Human.prefab against its body-part prefabs.",
                "OK");
        }

        /// <summary>BatchMode entry: <c>-executeMethod SS3D.Systems.Entities.Editor.HumanPrefabRecipes.RunAllBatch</c></summary>
        public static void RunAllBatch()
        {
            int devHacksRemoved = HumanPrefabHygiene.RemoveDevHacks();
            int missingScriptsRemoved = HumanPrefabHygiene.RemoveMissingScripts();
            int containerInteractiveStripped = BodyPartContainerInteractiveStrip.StripAll();
            bool handsRewired = HandsPrefabSetup.Wire();
            bool speechEmitterAdded = HumanPrefabHygiene.EnsureLocalSpeechEmitter();
            bool combatNetworkWired = CombatInteractionNetworkPrefabSetup.Wire();
            bool bodyDragAdded = BodyDraggablePrefabSetup.Wire();
            bool substanceContainerStripped = SS3D.Systems.Substances.Editor.HumanSubstanceContainerStrip.Strip();
            ExoSuitPrefabSetup.Wire();
            SuitStoragePrefabSetup.Wire();
            bool bodyMotionAdded = HumanBodyMotionPrefabSetup.Wire();
            (int channelsRemoved, bool poseSyncAdded) = BodyTimelinePrefabSetup.Wire();
            bool predictionSet = BodyPredictionPrefabSetup.Wire();
            bool ghostJumpWired = GhostJumpPrefabSetup.Wire();
            bool ghostAbilitiesWired = GhostAbilitiesPrefabSetup.Wire();
            bool gearAbilitiesWired = EvaGearAbilitiesPrefabSetup.Wire();
            bool carriedAbilitiesAdded = CarriedAbilitiesPrefabSetup.Wire();
            bool helmetLightWired = HelmetLightPrefabSetup.Wire();
            int footstepClips = FootstepContentSetup.RegisterSounds();
            bool footstepsAdded = FootstepContentSetup.WireHuman();
            bool sootWired = CharacterSootPrefabSetup.Wire();
            bool bodyReagentsWired = BodyReagentsPrefabSetup.Wire();
            bool wasteWired = BodyWastePrefabSetup.Wire();
            bool bodyPartsSet = HumanBodyPartsPrefabSetup.Wire();
            bool radiationAdded = HumanRadiationPrefabSetup.Wire();
            bool hungerAdded = HungerPrefabSetup.Wire();
            bool jointLimitsSet = RagdollJointLimitsPrefabSetup.Wire();
            bool idHoldWired = IdHoldPrefabSetup.Wire();
            bool fallDownWired = FallDownActionPrefabSetup.Wire();
            bool restraintWired = BodyRestraintPrefabSetup.Wire();
            bool mouthAdded = MouthPresenterPrefabSetup.Wire();
            bool hairShapesCleared = BuiltInHairPrefabSetup.Wire();
            HumanPrefabHygiene.ResyncNestedPrefabInstances();
            bool skeletonBuilt = HumanSkeletonPrefabSetup.Wire();

            UnityEngine.Debug.Log(
                $"[HumanPrefabRecipes] Removed {devHacksRemoved} dev-only component(s); " +
                $"removed {missingScriptsRemoved} component(s) with a deleted script; " +
                $"stripped root ContainerInteractive from {containerInteractiveStripped} prefab(s); " +
                $"hands wiring {(handsRewired ? "rewired" : "already correct")}; " +
                $"LocalSpeechEmitter {(speechEmitterAdded ? "added" : "already present")}; " +
                $"CombatInteractionNetwork {(combatNetworkWired ? "added/wired" : "already present")}; " +
                $"BodyDraggable {(bodyDragAdded ? "added" : "already present")}; " +
                $"SubstanceContainer strip {(substanceContainerStripped ? "stripped" : "already clean")}; " +
                $"reach IK and turn lean {(bodyMotionAdded ? "added" : "already present")}; " +
                $"body timeline: removed {channelsRemoved} network transform/animator component(s), BodyTimeline {(poseSyncAdded ? "added" : "already present")}; " +
                $"predicted walking {(predictionSet ? "turned on" : "already on")}; " +
                $"ghost jump ability {(ghostJumpWired ? "wired" : "already wired")}; " +
                $"ghost follow, darkness, Admin Interact, viewing, pointing, Hide ghosts {(ghostAbilitiesWired ? "wired" : "already wired")}; " +
                $"gear switch abilities {(gearAbilitiesWired ? "wired" : "already wired")}; " +
                $"carried-item switches {(carriedAbilitiesAdded ? "added" : "already present")}; " +
                $"helmet lamp {(helmetLightWired ? "wired" : "already wired")}; " +
                $"FootstepAudio {(footstepsAdded ? "added" : "already present")}, {footstepClips} footstep clip(s) registered; " +
                $"CharacterSoot {(sootWired ? "wired" : "already wired")}; " +
                $"BodyReagents {(bodyReagentsWired ? "wired" : "already wired")}; " +
                $"body waste {(wasteWired ? "wired" : "already wired")}; " +
                $"body parts drawn by the body {(bodyPartsSet ? "set" : "already set")}; " +
                $"BodyRadiation {(radiationAdded ? "added" : "already present")}; " +
                $"HungerController {(hungerAdded ? "added" : "already present")}; " +
                $"ragdoll limb joint limits {(jointLimitsSet ? "set" : "already set")}; " +
                $"ID slot swing {(idHoldWired ? "added" : "already present")}; " +
                $"fall down by choice {(fallDownWired ? "wired" : "already wired")}; " +
                $"smokes between the lips {(mouthAdded ? "added" : "already present")}; " +
                $"built-in hair's shapes {(hairShapesCleared ? "turned off" : "already off")}; " +
                $"HumanSkeleton.prefab {(skeletonBuilt ? "built from Human.prefab" : "NOT built")}; " +
                "resynced Human.prefab against its body-part prefabs.");

            if (UnityEngine.Application.isBatchMode)
            {
                EditorApplication.Exit(0);
            }
        }
    }
}
#endif
