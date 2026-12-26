using System;
using Coimbra;
using FishNet.Object;
using FishNet.Observing;
using SS3D.Systems.Combat;
using SS3D.Systems.Comms;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SS3D.Systems.Entities.Character
{
    /// <summary>
    /// A local, presentation-only copy of a humanoid prefab: networking stripped, every gameplay behaviour off,
    /// colliders off, rigidbodies kinematic; only the Animator stays enabled. Used by the lobby preview booth and
    /// the procedural animation viewer, which run outside a session.
    /// </summary>
    public static class OfflineHumanoid
    {
        /// <summary>
        /// Instantiates <paramref name="prefab"/> under <paramref name="parent"/>. The copy is built inside an inactive
        /// staging object, so no gameplay component ever Awakes (on a remote client the booth is built before
        /// CameraSubSystem exists and HumanoidController.Setup would throw). <paramref name="beforeActivate"/> runs
        /// on the stripped copy while it is still inactive.
        /// </summary>
        public static GameObject Instantiate(GameObject prefab, Transform parent, string name, Action<GameObject> beforeActivate = null)
        {
            GameObject staging = new($"{name}Staging");
            staging.SetActive(false);
            staging.transform.SetParent(parent, false);
            GameObject copy = Object.Instantiate(prefab, staging.transform);
            copy.name = name;

            StripNetworking(copy);
            DisableGameplay(copy);
            beforeActivate?.Invoke(copy);

            copy.transform.SetParent(parent, false);
            copy.transform.localPosition = Vector3.zero;
            copy.transform.localRotation = Quaternion.identity;
            copy.transform.localScale = Vector3.one;
            staging.Dispose(true);
            return copy;
        }

        private static void StripNetworking(GameObject root)
        {
            // Remove RequireComponent dependents before their providers. Prefab component
            // order is not dependency order, and not every dependent is a NetworkBehaviour (the body bridge, the
            // gear switches).
            DestroyAll<CombatInteractionNetwork>(root);
            DestroyAll<LocalSpeechEmitter>(root);
            DestroyAll<HumanoidCombatController>(root);
            DestroyAll<HumanoidBodyStateBridge>(root);
            DestroyAll<EvaGearAbilities>(root);
            DestroyAll<FallDownAction>(root);
            DestroyAll<RagdollPart>(root);
            // What shows a slot's item needs its AttachedContainer (a NetworkBehaviour): it asserts it in Awake, which still runs
            // when disabled, or requires it, which keeps the container on the copy.
            foreach (IItemPresenter presenter in root.GetComponentsInChildren<IItemPresenter>(true))
            {
                Object.DestroyImmediate((Component)presenter);
            }

            DestroyAll<NetworkObserver>(root);
            DestroyAll<NetworkBehaviour>(root);
            DestroyAll<NetworkObject>(root);
        }

        private static void DestroyAll<T>(GameObject root) where T : Object
        {
            T[] components = root.GetComponentsInChildren<T>(true);
            for (int i = 0; i < components.Length; i++)
            {
                T component = components[i];
                if (component == null)
                {
                    continue;
                }

                // Immediate: the copy activates in the same frame, and a deferred Destroy would still Awake.
                Object.DestroyImmediate(component);
            }
        }

        private static void DisableGameplay(GameObject root)
        {
            foreach (Behaviour behaviour in root.GetComponentsInChildren<Behaviour>(true))
            {
                if (behaviour == null)
                {
                    continue;
                }

                if (behaviour is Animator animator)
                {
                    animator.enabled = true;
                    animator.speed = 1f;
                    animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    continue;
                }

                // Leave only the Animator; strip everything else.
                behaviour.enabled = false;
            }

            Collider[] colliders = root.GetComponentsInChildren<Collider>(true);
            foreach (Collider collider in colliders)
            {
                collider.enabled = false;
            }

            Rigidbody[] bodies = root.GetComponentsInChildren<Rigidbody>(true);
            foreach (Rigidbody body in bodies)
            {
                body.isKinematic = true;
                body.detectCollisions = false;
            }
        }
    }
}
