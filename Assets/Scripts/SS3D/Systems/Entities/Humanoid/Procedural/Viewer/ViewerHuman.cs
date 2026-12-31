using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The Human prefab's own numbers, read off its components: the bodies here are copies without them, and what a round moves,
    /// twists and reaches with is set there. Nothing in the viewer repeats one of these.
    /// </summary>
    internal sealed class ViewerHuman
    {
        internal ViewerHuman(GameObject prefab)
        {
            Prefab = prefab;
            Controller = Find<HumanoidController>(prefab);
            Orchestrator = Find<AnimationOrchestrator>(prefab);
            Ik = Find<HumanoidIkController>(prefab);
            Hand hand = prefab.GetComponentInChildren<Hand>(true);
            HandReach = hand != null ? hand.GetInteractionRange().Horizontal : 0f;
        }

        internal GameObject Prefab { get; }

        internal HumanoidController Controller { get; }

        internal AnimationOrchestrator Orchestrator { get; }

        internal HumanoidIkController Ik { get; }

        /// <summary>How far a hand reaches across the floor, metres.</summary>
        internal float HandReach { get; }

        private static T Find<T>(GameObject prefab) where T : Component
        {
            T component = prefab.GetComponentInChildren<T>(true);
            if (component == null)
            {
                UnityEngine.Debug.LogError($"[ProceduralAnimationViewer] {prefab.name} has no {typeof(T).Name}: the viewer cannot move as the game does.", prefab);
            }

            return component;
        }
    }
}
