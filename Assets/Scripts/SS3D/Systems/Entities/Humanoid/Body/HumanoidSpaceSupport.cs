#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using FishNet;
using SS3D.Core;
using SS3D.Core.WorldReadiness;
using SS3D.Systems.Gravity;
using SS3D.Systems.Shuttles;
using SS3D.Systems.Tile;
using SS3D.Systems.WorldReadiness;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>
    /// Floor-support probe for living space float and health vacuum.
    /// Missing map / AOI lag / tiles not loaded = <see cref="HumanoidSupportState.Unknown"/> (not vacuum, not float).
    /// </summary>
    public enum HumanoidSupportState : byte
    {
        /// <summary>No map yet, tiles not loaded, or pure-client AOI incomplete — do not treat as open space.</summary>
        Unknown = 0,
        /// <summary>Occupancy known with plenum underfoot.</summary>
        Supported = 1,
        /// <summary>Confirmed no plenum (server), or server past map after TileMapLoaded.</summary>
        Unsupported = 2,
    }

    /// <summary>
    /// Shared plenum / open-space check for living space float and health exposure.
    /// </summary>
    public static class HumanoidSpaceSupport
    {
        /// <summary>
        /// Whether something at <paramref name="worldPosition"/> is held down: deck under it and the station's gravity on
        /// (gravity.md §2). With gravity off a body floats over the deck as it does in open space.
        /// </summary>
        public static HumanoidSupportState GetSupportAt(Vector3 worldPosition) => WithGravity(GetDeckAt(worldPosition), false, StationGravity.IsOn);

        /// <summary>
        /// Deck under <paramref name="worldPosition"/>, gravity aside: health's vacuum exposure reads this, so a station
        /// that loses its gravity doesn't also lose its air.
        /// </summary>
        public static HumanoidSupportState GetDeckAt(Vector3 worldPosition)
        {
            if (ShuttleGrid.At(worldPosition) != null)
            {
                return HumanoidSupportState.Supported;
            }

            if (!SubSystems.TryGet(out TileSubSystem tiles)
                || tiles.CurrentMap == null
                || tiles.QueryService == null)
            {
                return HumanoidSupportState.Unknown;
            }

            TileCoord coord = tiles.QueryService.WorldToTile(worldPosition);
            if (!tiles.QueryService.TryGetOccupancy(coord, out TileOccupancy occupancy))
            {
                // Empty chunk: only the server may treat this as open space, and only after the
                // station template is loaded. Before TileMapLoaded the map is empty → every cell
                // misses — that must not pack Floating SyncVars onto joining clients.
                if (InstanceFinder.IsServerStarted && IsServerTileWorldReady(tiles))
                {
                    return HumanoidSupportState.Unsupported;
                }

                return HumanoidSupportState.Unknown;
            }

            if (occupancy.HasPlenum)
            {
                return HumanoidSupportState.Supported;
            }

            // Server: known cell with no plenum = open lattice / hole.
            // Client: other layers often arrive before Plenum via AOI — !HasPlenum is incomplete, not space.
            return InstanceFinder.IsServerStarted
                ? HumanoidSupportState.Unsupported
                : HumanoidSupportState.Unknown;
        }

        /// <summary>
        /// Support for a specific entity, by <see cref="SupportFor"/>: an <see cref="EntityInvincibility"/> walker stands
        /// on open space as on the deck (movement also skips gravity for it when no floor collider is underfoot), but
        /// floats with everyone else when the station's gravity is off. Magboots that grip hold a body to the deck when
        /// the station's gravity is off (/tg/ <c>negates_gravity</c>), one already floating over it included, but not over
        /// open space: pass <c>EvaGearController.MagbootsGrip</c>, not whether they hold now. A body in a seat is held the same
        /// way: /tg/'s <c>Process_Spacemove</c> lets a buckled mob stay put, and buckling stops its floating bob. A vehicle holds
        /// nobody, boots or not: its wheels need the deck, so it drifts off with its rider (cleaning.md §4a).
        /// </summary>
        public static HumanoidSupportState GetSupportFor(Component entity, Vector3 worldPosition, bool magbootsGrip = false)
        {
            // An invincible walker stands anywhere, so its deck needn't be looked up.
            bool invincible = EntityInvincibility.IsInvincible(entity);
            HumanoidSupportState deck = invincible ? HumanoidSupportState.Supported : GetDeckAt(worldPosition);
            bool held = !SeatRegistry.TryGetVehicle(entity.gameObject, out _)
                && (magbootsGrip || SeatRegistry.TryGetSeatOf(entity.gameObject, out _));
            return SupportFor(deck, invincible, held, StationGravity.IsOn);
        }

        /// <summary>
        /// The rule behind <see cref="GetSupportFor"/>: invincible counts as deck underfoot wherever it is; then, with the
        /// station's gravity off, a body over the deck floats unless something holds it, magboots or a seat (gravity.md §2).
        /// </summary>
        public static HumanoidSupportState SupportFor(HumanoidSupportState deck, bool invincible, bool held, bool gravityOn) =>
            WithGravity(invincible ? HumanoidSupportState.Supported : deck, held, gravityOn);

        private static HumanoidSupportState WithGravity(HumanoidSupportState deck, bool held, bool gravityOn) =>
            deck == HumanoidSupportState.Supported && !held && !gravityOn ? HumanoidSupportState.Unsupported : deck;

        public static bool IsUnsupportedAt(Vector3 worldPosition) =>
            GetSupportAt(worldPosition) == HumanoidSupportState.Unsupported;

        /// <summary>Height above the deck past which a supported walker with no floor collider underfoot is stranded.</summary>
        public const float StrandedHeightAboveDeck = 0.5f;

        /// <summary>
        /// How far a supported walker with no floor collider underfoot should drop this step: towards the deck,
        /// at most <paramref name="maxDrop"/>. Tile support ignores height, so a body that got up from a ragdoll
        /// metres above the station would otherwise walk on air for good (#193). Zero at or below the deck: a
        /// body below it must not fall forever (#152).
        /// </summary>
        public static float GetDropToDeck(Vector3 worldPosition, float maxDrop)
        {
            if (!SubSystems.TryGet(out TileSubSystem tiles)
                || tiles.CurrentMap == null
                || tiles.QueryService == null)
            {
                return 0f;
            }

            TileCoord coord = tiles.QueryService.WorldToTile(worldPosition);
            float aboveDeck = worldPosition.y - tiles.QueryService.TileToWorld(coord).y;
            return aboveDeck > StrandedHeightAboveDeck ? Mathf.Min(maxDrop, aboveDeck) : 0f;
        }

        private static int _floorSupportMask = -1;

        /// <summary>Everything a lying body can rest on: not bodies, items, UI or the station ceiling.</summary>
        private static int FloorSupportMask
        {
            get
            {
                if (_floorSupportMask == -1)
                {
                    _floorSupportMask = ~LayerMask.GetMask(
                        "Characters", "BodyParts", "Items", "UI", "TransparentFX", "Ignore Raycast", StationBounds.CeilingLayerName);
                }

                return _floorSupportMask;
            }
        }

        /// <summary>A floor collider within 2 m below <paramref name="position"/> (moved here from <c>Ragdoll</c>).</summary>
        public static bool TryGetFloorBelow(Vector3 position, out RaycastHit hit) =>
            Physics.Raycast(position + Vector3.up * 0.05f, Vector3.down, out hit, 2f,
                FloorSupportMask, QueryTriggerInteraction.Ignore);

        private static bool IsServerTileWorldReady(TileSubSystem tiles)
        {
            if (SubSystems.TryGet(out WorldReadinessSubSystem readiness)
                && readiness.IsReady(WorldReadyPhase.TileMapLoaded))
            {
                return true;
            }

            // EditMode / readiness not wired yet — require at least one chunk so empty UnnamedMap
            // does not count as loaded open space.
            return tiles.CurrentMap.ChunkCount > 0;
        }
    }
}
