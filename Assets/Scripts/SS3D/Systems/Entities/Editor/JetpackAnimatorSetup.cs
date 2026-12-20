#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace SS3D.Systems.Entities.Editor
{
    /// <summary>
    /// Tier-B recipe (run by <see cref="EvaGearAbilitiesPrefabSetup"/>): gives the human Animator the <c>FloatRate</c> float
    /// (default 1) and has it drive the Floating state's speed, so a body hovering on a jetpack can play the floating clip
    /// slower (<c>JetpackVisuals</c>). <c>HumanoidLocomotionBlendSetup</c> keeps parameters it does not list, so its rebuilds
    /// leave this alone. Idempotent: a second run changes nothing.
    /// </summary>
    public static class JetpackAnimatorSetup
    {
        public const string ControllerPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/HumanCharacterAnimator.controller";
        public const string FloatRateParameter = "FloatRate";
        private const string FloatingState = "Floating";

        /// <summary>True when it changed the controller.</summary>
        public static bool Wire()
        {
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller == null || controller.layers.Length == 0)
            {
                return false;
            }

            bool changed = false;
            if (System.Array.FindIndex(controller.parameters, p => p.name == FloatRateParameter) < 0)
            {
                controller.AddParameter(new AnimatorControllerParameter
                {
                    name = FloatRateParameter, type = AnimatorControllerParameterType.Float, defaultFloat = 1f,
                });
                changed = true;
            }

            AnimatorState floating = FindState(controller.layers[0].stateMachine);
            if (floating != null && (!floating.speedParameterActive || floating.speedParameter != FloatRateParameter))
            {
                floating.speedParameter = FloatRateParameter;
                floating.speedParameterActive = true;
                changed = true;
            }

            if (changed)
            {
                EditorUtility.SetDirty(controller);
                AssetDatabase.SaveAssets();
                UnityEngine.Debug.Log("[JetpackAnimatorSetup] FloatRate wired on the human Animator's Floating state");
            }

            return changed;
        }

        private static AnimatorState FindState(AnimatorStateMachine machine)
        {
            foreach (ChildAnimatorState child in machine.states)
            {
                if (child.state.name == FloatingState)
                {
                    return child.state;
                }
            }

            foreach (ChildAnimatorStateMachine child in machine.stateMachines)
            {
                AnimatorState found = FindState(child.stateMachine);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }
    }
}
#endif
