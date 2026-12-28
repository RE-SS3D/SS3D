using System;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace SS3D.Systems.Inputs
{
    /// <summary>
    /// The one way to hang UI on something in the world. It is handed out only at the start of PostLateUpdate
    /// (<see cref="EachFrame"/>): after bodies are drawn (PreLateUpdate) and the camera has moved (LateUpdate), before UI
    /// Toolkit repaints. UI placed any earlier reads a step behind both and shakes while a body walks, as the speech chips
    /// and the progress ring did. It is a ref struct, so it can't be kept for later; SS3D0018 rejects projecting without it.
    /// </summary>
    public readonly ref struct ScreenProjector
    {
        private readonly bool _handedOut;

        private ScreenProjector(bool handedOut) => _handedOut = handedOut;

        /// <summary>Places UI for this frame.</summary>
        public delegate void Placement(ScreenProjector screen);

        /// <summary>Calls <paramref name="place"/> each frame while <paramref name="owner"/> is active and enabled, until it is destroyed.</summary>
        public static void EachFrame(Behaviour owner, Placement place) =>
            PlayerLoopHelper.AddAction(PlayerLoopTiming.PostLateUpdate, new Runner(owner, place));

        /// <summary>
        /// Where <paramref name="world"/> is drawn, in <paramref name="camera"/>'s pixels from the bottom left
        /// (<see cref="InputInterface.ScreenToPanel"/> takes them). False behind the camera; a point off its edges is still true.
        /// </summary>
        public bool TryProject(Camera camera, Vector3 world, out Vector2 pixels)
        {
            if (!_handedOut)
            {
                throw new InvalidOperationException("A ScreenProjector comes from ScreenProjector.EachFrame, not default.");
            }

            pixels = default;
            if (camera == null)
            {
                return false;
            }

            Vector3 point = camera.WorldToScreenPoint(world);
            pixels = point;
            return point.z > 0f;
        }

        private sealed class Runner : IPlayerLoopItem
        {
            private readonly Behaviour _owner;
            private readonly Placement _place;

            public Runner(Behaviour owner, Placement place)
            {
                _owner = owner;
                _place = place;
            }

            public bool MoveNext()
            {
                if (_owner == null)
                {
                    return false;
                }

                try
                {
                    if (_owner.isActiveAndEnabled)
                    {
                        _place(new ScreenProjector(true));
                    }
                }
                catch (Exception exception)
                {
                    // UniTask drops an item that throws: log it and keep placing.
                    Debug.LogException(exception, _owner);
                }

                return true;
            }
        }
    }
}
