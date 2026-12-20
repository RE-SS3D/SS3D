#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using FishNet.Object.Synchronizing;
using SS3D.Attributes;
using SS3D.Core.Behaviours;
using SS3D.Systems.Liquids;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// Flat rubbish lying on a floor tile, which a mop takes up (design cleaning.md §3, /tg/ <c>decal/cleanable</c>): the
    /// shreds a torn-open parcel leaves. It is no item: nothing picks it up, only examines it. One to a tile, the newest,
    /// as /tg/ replaces a cleanable with another of its kind.
    /// </summary>
    public sealed class FloorLitter : NetworkActor
    {
        /// <summary>Over the floor by enough not to flicker with it, m.</summary>
        private const float Lift = 0.004f;

        private static readonly List<FloorLitter> Lying = new();

        [SerializeField] private Mesh[] _looks;
        [SerializeField] private MeshFilter _shown;

        private readonly SyncVar<byte> _look = new();

        /// <summary>Server: takes up what lies on the tile of <paramref name="point"/>.</summary>
        public static void ServerClear(Vector3 point)
        {
            for (int i = Lying.Count - 1; i >= 0; i--)
            {
                if (SameTile(Lying[i].transform.position, point))
                {
                    FloorLitter taken = Lying[i];
                    Lying.RemoveAt(i);
                    taken.Despawn();
                }
            }
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            _look.OnChange += (_, _, _) => ApplyLook();
        }

        public override void OnStartNetwork()
        {
            base.OnStartNetwork();
            // Each peer settles it on the floor it has there.
            Vector3 at = transform.position;
            if (FloorLiquidGround.TryFloorUnder(at + (Vector3.up * 0.1f), out float floor))
            {
                transform.position = new Vector3(at.x, floor + Lift, at.z);
            }
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            ServerClear(transform.position);
            Lying.Add(this);
            _look.Value = (byte)Random.Range(0, _looks.Length);
            ApplyLook();
        }

        public override void OnStopServer()
        {
            Lying.Remove(this);
            base.OnStopServer();
        }

        private static bool SameTile(Vector3 a, Vector3 b) =>
            Mathf.RoundToInt(a.x) == Mathf.RoundToInt(b.x) && Mathf.RoundToInt(a.z) == Mathf.RoundToInt(b.z)
            && Mathf.Abs(a.y - b.y) < 0.5f;

        // Play sessions without a domain reload must not inherit the last session's litter.
        [SessionReset(StateScope.Round)]
        private static int ResetStatics()
        {
            int found = Lying.Count;
            Lying.Clear();
            return found;
        }

        private void ApplyLook()
        {
            if (_shown != null && _look.Value < _looks.Length)
            {
                _shown.sharedMesh = _looks[_look.Value];
            }
        }
    }
}
