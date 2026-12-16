using SS3D.Rendering.URP;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>
    /// Which bodies are stowed (<see cref="IBodyStow"/>), on every peer. Entering one hides the body and takes it out of
    /// reach: its renderers stop drawing, its colliders and lights go off and its ragdoll holds still. Leaving puts back
    /// exactly what was switched off.
    /// </summary>
    public static class StowRegistry
    {
        private static readonly Dictionary<GameObject, Stowed> Bodies = new();

        public static bool IsStowed(GameObject body) => body != null && Bodies.ContainsKey(body);

        public static bool IsInPipe(GameObject body) => TryGet(body, out IBodyStow stow) && stow.InPipe;

        public static bool TryGet(GameObject body, out IBodyStow stow)
        {
            stow = body != null && Bodies.TryGetValue(body, out Stowed stowed) ? stowed.Stow : null;
            return stow != null;
        }

        public static void Set(GameObject body, IBodyStow stow)
        {
            if (body == null || stow == null)
            {
                return;
            }

            if (Bodies.TryGetValue(body, out Stowed already))
            {
                already.Stow = stow;
                return;
            }

            Stowed stowed = new() { Stow = stow };
            Bodies.Add(body, stowed);
            stowed.Hide(body);
            RefreshRagdoll(body);
        }

        public static void Clear(GameObject body)
        {
            // A destroyed body is still a key here; nothing of it is left to put back.
            if (body is null || !Bodies.TryGetValue(body, out Stowed stowed))
            {
                return;
            }

            Bodies.Remove(body);
            if (body != null)
            {
                RefreshRagdoll(body);
                stowed.Show(body);
            }
        }

        /// <summary>Puts a stowed body's root (its hips, when it lies ragdolled) at <paramref name="position"/>.</summary>
        public static void Place(GameObject body, Vector3 position)
        {
            if (body.TryGetComponent(out Ragdoll ragdoll) && ragdoll.IsKnockedDown)
            {
                ragdoll.PlaceHips(position);
                return;
            }

            BodyMover.Place(body.transform, position, body.transform.rotation);
        }

        private static void RefreshRagdoll(GameObject body)
        {
            if (body.TryGetComponent(out Ragdoll ragdoll))
            {
                ragdoll.RefreshStowed();
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Forget() => Bodies.Clear();

        private sealed class Stowed
        {
            public IBodyStow Stow;
            private readonly List<Renderer> _renderers = new();
            private readonly List<Collider> _colliders = new();
            private readonly List<Light> _lights = new();

            public void Hide(GameObject body)
            {
                HideRenderers(body);
                foreach (AttachedContainer container in body.GetComponentsInChildren<AttachedContainer>(true))
                {
                    foreach (Item item in container.Items)
                    {
                        if (item != null && !item.transform.IsChildOf(body.transform))
                        {
                            HideRenderers(item.gameObject);
                        }
                    }
                }

                foreach (Collider collider in body.GetComponentsInChildren<Collider>(true))
                {
                    if (collider.enabled)
                    {
                        collider.enabled = false;
                        _colliders.Add(collider);
                    }
                }

                foreach (Light light in body.GetComponentsInChildren<Light>(true))
                {
                    if (light.enabled)
                    {
                        light.enabled = false;
                        _lights.Add(light);
                    }
                }
            }

            public void Show(GameObject body)
            {
                foreach (Renderer renderer in _renderers)
                {
                    RendererHiding.Set(renderer, RendererHiding.Reason.Stowed, false);
                }

                bool lying = body.TryGetComponent(out Ragdoll ragdoll) && ragdoll.IsKnockedDown;
                foreach (Collider collider in _colliders)
                {
                    // A body that fell while stowed keeps its walking collider off.
                    if (collider != null && !(lying && collider is CharacterController))
                    {
                        collider.enabled = true;
                    }
                }

                foreach (Light light in _lights)
                {
                    if (light != null)
                    {
                        light.enabled = true;
                    }
                }
            }

            private void HideRenderers(GameObject root)
            {
                foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
                {
                    RendererHiding.Set(renderer, RendererHiding.Reason.Stowed, true);
                    _renderers.Add(renderer);
                }
            }
        }
    }
}
