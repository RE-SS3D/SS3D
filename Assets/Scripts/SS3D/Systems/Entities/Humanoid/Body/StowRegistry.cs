#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using SS3D.Attributes;
using SS3D.Rendering.URP;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>
    /// Which bodies are stowed (<see cref="IBodyStow"/>), on every peer. A stowed body's ragdoll holds still; unless it is
    /// held in the open, entering also hides it and takes it out of reach: its renderers stop drawing and its colliders and
    /// lights go off. Leaving takes back only the stow's own reason (<see cref="RendererHiding"/>, <see cref="BodyPhysics"/>,
    /// <see cref="BodyLight"/>). The registry writes neither the root nor a walking body's controller: the movement step reads
    /// the stow for both (body-network.md).
    /// </summary>
    public static class StowRegistry
    {
        private static readonly Dictionary<GameObject, Stowed> Bodies = new();

        public static bool IsStowed(GameObject body) => body != null && Bodies.ContainsKey(body);

        public static bool IsInPipe(GameObject body) => TryGet(body, out IBodyStow stow) && stow.InPipe;

        public static bool IsInStasis(GameObject body) => TryGet(body, out IBodyStow stow) && stow.Stasis;

        public static bool IsUnderCover(GameObject body) => TryGet(body, out IBodyStow stow) && stow.UnderCover;

        /// <summary>Shut away where nobody sees it: in a disposal unit or its pipes, or a locker.</summary>
        public static bool IsHidden(GameObject body) => TryGet(body, out IBodyStow stow) && !stow.InTheOpen;

        /// <summary>Behind a door of its own (a locker), which dulls what goes through it. A disposal unit's mouth is open to the room.</summary>
        public static bool IsBehindDoor(GameObject body) => TryGet(body, out IBodyStow stow) && stow is IResistStow;

        /// <summary>Whether such a door is between these two: not for two people shut in the same place.</summary>
        public static bool IsDoorBetween(GameObject one, GameObject other) =>
            IsBehindDoor(one) != IsBehindDoor(other)
            || (IsBehindDoor(one) && TryGet(one, out IBodyStow first) && TryGet(other, out IBodyStow second) && first.Position != second.Position);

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
            stowed.HideNewcomers(body);
            BodyPhysics.Of(body).SetStowed(true, stow.InTheOpen);
            RefreshController(body);
        }

        /// <summary>
        /// Every frame a body is stowed: hides what has come to it since, such as the worn and held items a late joiner
        /// places after it hears of the stow.
        /// </summary>
        public static void Refresh(GameObject body)
        {
            if (body != null && Bodies.TryGetValue(body, out Stowed stowed))
            {
                stowed.HideNewcomers(body);
            }
        }

        public static void Clear(GameObject body)
        {
            // A destroyed body is still a key here; what it held may outlive it.
            if (body is null || !Bodies.TryGetValue(body, out Stowed stowed))
            {
                return;
            }

            Bodies.Remove(body);
            stowed.Show();
            if (body != null)
            {
                BodyPhysics.Of(body).SetStowed(false);
                WakeRagdoll(body);
                RefreshController(body);
            }
        }

        /// <summary>
        /// Server: puts a body at <paramref name="position"/> at once, its hips when it lies ragdolled, else through
        /// <see cref="BodyMover.ServerTeleport"/>.
        /// </summary>
        public static void Place(GameObject body, Vector3 position)
        {
            if (body.TryGetComponent(out Ragdoll ragdoll) && ragdoll.IsKnockedDown)
            {
                ragdoll.PlaceHips(position);
                return;
            }

            BodyMover.ServerTeleport(body, position, body.transform.rotation);
        }

        /// <summary>
        /// Server, each frame a stowed body travels. A lying one's hips are moved here; a standing humanoid's movement step
        /// takes the holder's position itself (<see cref="StowedStep"/>).
        /// </summary>
        public static void Carry(GameObject body, Vector3 position)
        {
            bool lying = body.TryGetComponent(out Ragdoll ragdoll) && ragdoll.IsKnockedDown;
            if (lying || !body.TryGetComponent(out HumanoidLivingController _))
            {
                Place(body, position);
            }
        }

        /// <summary>A walking body's controller follows the stow: its movement controller decides.</summary>
        private static void RefreshController(GameObject body)
        {
            if (body.TryGetComponent(out HumanoidLivingController living))
            {
                living.ApplyCharacterControllerOwnership();
            }
        }

        /// <summary>One that lay resting when it went in falls where it came out, and may rest again once still.</summary>
        private static void WakeRagdoll(GameObject body)
        {
            if (body.TryGetComponent(out Ragdoll ragdoll) && ragdoll.IsKnockedDown)
            {
                ragdoll.ServerWakeRagdoll();
            }
        }

        [SessionReset(StateScope.Round)]
        private static int Forget()
        {
            int found = Bodies.Count;
            Bodies.Clear();
            return found;
        }

        private sealed class Stowed
        {
            public IBodyStow Stow;
            private readonly HashSet<Renderer> _renderers = new();
            private readonly HashSet<Light> _lights = new();
            // Kept lists: HideNewcomers runs every frame.
            private readonly List<Renderer> _foundRenderers = new();
            private readonly List<Light> _foundLights = new();
            private readonly List<AttachedContainer> _containers = new();

            /// <summary>
            /// Stops the body and what it holds drawing and shining, unless it is held in the open; what is hidden already
            /// is left as it is.
            /// </summary>
            public void HideNewcomers(GameObject body)
            {
                if (Stow.InTheOpen || Stow.StillDrawn)
                {
                    return;
                }

                Hide(body);
                body.GetComponentsInChildren(true, _containers);
                foreach (AttachedContainer container in _containers)
                {
                    foreach (Item item in container.Items)
                    {
                        if (item != null && !item.transform.IsChildOf(body.transform))
                        {
                            Hide(item.gameObject);
                        }
                    }
                }
            }

            public void Show()
            {
                foreach (Renderer renderer in _renderers)
                {
                    RendererHiding.Set(renderer, RendererHiding.Reason.Stowed, false);
                }

                foreach (Light light in _lights)
                {
                    if (light != null)
                    {
                        BodyLight.Of(light).SetStowed(false);
                    }
                }
            }

            private void Hide(GameObject root)
            {
                root.GetComponentsInChildren(true, _foundRenderers);
                foreach (Renderer renderer in _foundRenderers)
                {
                    if (_renderers.Add(renderer))
                    {
                        RendererHiding.Set(renderer, RendererHiding.Reason.Stowed, true);
                    }
                }

                root.GetComponentsInChildren(true, _foundLights);
                foreach (Light light in _foundLights)
                {
                    if (_lights.Add(light))
                    {
                        BodyLight.Of(light).SetStowed(true);
                    }
                }
            }
        }
    }
}
