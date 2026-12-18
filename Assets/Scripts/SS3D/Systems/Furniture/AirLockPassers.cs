using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Engineering;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// The <see cref="IAirLockPasser"/>s in one airlock's volume, kept apart from the people in it, and the rule for whether a
    /// door would open for one: bolted, welded, unpowered, firelocked, electrified and external doors don't. Like a person, a
    /// passer in the doorway when the door is closed on it is held: it doesn't reopen the door until it steps away.
    /// </summary>
    internal sealed class AirLockPassers
    {
        private const float SampleHeight = 0.5f;

        private readonly HashSet<IAirLockPasser> _here = new();
        private readonly HashSet<IAirLockPasser> _held = new();

        public int Count => _here.Count;

        /// <summary>A passer is here that the door wasn't closed on.</summary>
        public bool HasNewcomer => !_held.IsSupersetOf(_here);

        public void Clear()
        {
            _here.Clear();
            _held.Clear();
        }

        /// <summary>Server: the door closes on whoever is here; they don't reopen it until they leave.</summary>
        public void Hold() => _held.UnionWith(_here);

        /// <summary>
        /// Server: looks again. True while a passer the door opens for is within <paramref name="reach"/> of it. With
        /// <paramref name="letGo"/> (the door stands open and no close is waiting for the doorway to clear) nobody is held, as the
        /// door's held people are let go when it opens; a close that is waiting keeps them held, or the passer would cancel it.
        /// </summary>
        public bool Scan(Collider volume, float reach, bool live, AirLockAccessGate gate, bool letGo)
        {
            _here.Clear();
            IReadOnlyList<IAirLockPasser> passers = SceneRegistry<IAirLockPasser>.All;
            for (int i = 0; i < passers.Count && !live; i++)
            {
                IAirLockPasser passer = passers[i];
                if (!passer.Passing)
                {
                    continue;
                }

                Vector3 sample = passer.Position + (Vector3.up * SampleHeight);
                if ((volume.ClosestPoint(sample) - sample).sqrMagnitude <= reach * reach
                    && (gate == null || gate.Allows(passer.Access)))
                {
                    _here.Add(passer);
                }
            }

            if (letGo)
            {
                _held.Clear();
            }
            else
            {
                _held.IntersectWith(_here);
            }

            return _here.Count > 0;
        }

        /// <summary>Server: true when an airlock stands on the tile and would open for a passer with <paramref name="access"/>.</summary>
        public static bool CanPass(TileCoord tile, AccessMask access)
        {
            if (!SubSystems.TryGet(out TileSubSystem tiles) || tiles.QueryService == null
                || !tiles.QueryService.TryGetOccupant(tile, TileLayer.Turf, Direction.North, out ITileOccupant occupant)
                || occupant is not PlacedTileObject placed || !placed.TryGetComponent(out AirLockOpener door))
            {
                return false;
            }

            bool live = placed.TryGetComponent(out MachineWiring wiring) && wiring.IsLive;
            return door.OpensOnApproach && door.IsPowered && !door.IsBolted && !door.IsWelded && !door.IsSealed && !live
                && (!placed.TryGetComponent(out AirLockAccessGate gate) || gate.Allows(access));
        }
    }
}
