using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>
    /// Server: a body gibbed in a blast on the tile it lay on, reaching only the tiles beside it, but hard enough there to
    /// break a reinforced wall: a body against the hull opens the room to space. The <c>explode</c> command, the admin
    /// inspector and the gib performance run.
    /// </summary>
    public static class BodyExplosion
    {
        // Force falls by the falloff a tile: the tiles beside take 170 (a reinforced wall holds 160, steel 100), the next
        // ring nothing. Floors don't take blast force.
        private const float Yield = 340f;
        private const float Falloff = 170f;

        /// <summary>
        /// Server: gibs <paramref name="body"/> (<see cref="Entity.TryServerGib"/>: a person, a creature or a machine), then sets
        /// off the blast on its tile.
        /// </summary>
        public static bool TryServerExplode(Entity body, out string refusal)
        {
            if (body == null)
            {
                refusal = "there is no body";
                return false;
            }

            if (!SubSystems.TryGet(out TileSubSystem tiles) || tiles.CurrentMap == null || tiles.QueryService == null)
            {
                refusal = "the tile map isn't ready";
                return false;
            }

            if (!SubSystems.TryGet(out StructuralDamageSubSystem structural) || structural.Blast == null)
            {
                refusal = "blasts aren't ready";
                return false;
            }

            // Where the body lies: a knocked-down one's hips can be a tile away from its root.
            Vector3 position = body.TryGetComponent(out Ragdoll ragdoll) ? ragdoll.WindSamplePosition : body.transform.position;

            // The gib first: the blast's own damage could otherwise kill or break the body before it bursts.
            if (!body.TryServerGib(out refusal))
            {
                return false;
            }

            TileCoord epicenter = tiles.QueryService.WorldToTile(position, tiles.CurrentMap.MapId);
            structural.ResolveBlast(epicenter, Yield, Falloff);
            return true;
        }
    }
}
