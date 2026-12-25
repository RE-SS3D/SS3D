using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The one writer of a body's <see cref="Collider.enabled"/> on its CharacterController (contributor-scale debt K2). Only the owning peer simulates a body's CharacterController. Remotes (including on the server) must keep it disabled so
    /// the body's timeline can move the transform (BodyTimeline.Motion); an enabled CC ignores teleports and freezes
    /// server-side proximity (airlocks, etc.), so a server move has it on only while it lasts (<see cref="On"/>).
    /// </summary>
    internal static class CharacterControllerOwnership
    {
        /// <summary>
        /// Turns <paramref name="controller"/> on or off for <paramref name="body"/>'s object, finding it first if it isn't known
        /// yet: on for its owner while the walk is on, unless it is stowed or knocked down. Reads the object only when it must, as an ownership callback can reach a body being destroyed.
        /// </summary>
        public static void Apply(ref CharacterController controller, Component body, bool ownerWalks)
        {
            if (controller == null)
            {
                controller = body.GetComponent<CharacterController>();
            }

            if (controller == null)
            {
                return;
            }

            if (!ownerWalks || StowRegistry.IsStowed(body.gameObject)) // a stowed body touches nothing
            {
                controller.enabled = false;
                return;
            }

            if (body.TryGetComponent(out Ragdoll ragdoll) && ragdoll.IsKnockedDown)
            {
                controller.enabled = false;
                return;
            }

            // A pure client instantiates the body at the origin and FishNet then writes the spawn
            // position to the transform. With auto sync transforms off, an already-enabled controller
            // keeps the origin, and its first Move puts the owner there (and, client-authoritative,
            // the server too). Re-enabling rebuilds it at the transform.
            controller.enabled = false;
            controller.enabled = true;
        }

        /// <summary>On for one move, then as it was: the server's never blocks a raycast or a teleport between moves.</summary>
        public static Switched On(CharacterController controller) => new(controller, true);

        /// <summary>Off for one write of the root, which a controller that is on would ignore, then as it was.</summary>
        public static Switched Off(CharacterController controller) => new(controller, false);

        /// <summary>A controller switched for the length of a <c>using</c>.</summary>
        internal readonly ref struct Switched
        {
            private readonly CharacterController _controller;
            private readonly bool _was;

            public Switched(CharacterController controller, bool on)
            {
                _controller = controller;
                _was = controller != null && controller.enabled;
                Set(on && controller != null);
            }

            public void Dispose() => Set(_was);

            private void Set(bool on)
            {
                if (_controller != null && _controller.enabled != on)
                {
                    _controller.enabled = on;
                }
            }
        }
    }
}
