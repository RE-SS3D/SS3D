using SS3D.Core;
using SS3D.Interactions;
using SS3D.Logging;
using SS3D.Systems.Area;
using SS3D.Systems.Entities;
using SS3D.Systems.PlayerControl;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Gamemodes
{
    /// <summary>
    /// Server log lines for round-deciding events (bombs, the nuke, the disk), so an admin reading the server log
    /// can tell who did what, where. Logging only; nothing reads these back.
    /// </summary>
    public static class GamemodeEventLog
    {
        public static void Write(object sender, string messageTemplate, params object[] propertyValues)
        {
            Log.Information(sender, messageTemplate, Logs.ServerOnly, propertyValues);
        }

        /// <summary>The ckey of the player whose body started <paramref name="e"/>, or null.</summary>
        public static string CkeyOf(InteractionEvent e)
        {
            return e?.Source is Component source ? CkeyOf(source) : null;
        }

        /// <summary>The ckey of the player whose body <paramref name="part"/> (a hand, a worn container) is on, or null.</summary>
        public static string CkeyOf(Component part)
        {
            Entity entity = part != null ? part.GetComponentInParent<Entity>() : null;
            return entity != null && SubSystems.TryGet(out PlayerSubSystem players) ? players.GetCkey(entity.Owner) : null;
        }

        /// <summary>The area at <paramref name="position"/>, or <paramref name="fallback"/> outside any named area.</summary>
        public static string AreaName(Vector3 position, string fallback)
        {
            if (SubSystems.TryGet(out TileSubSystem tiles) && tiles.CurrentMap != null && tiles.QueryService != null
                && SubSystems.TryGet(out AreaSubSystem areas)
                && areas.TryGetAreaForTile(tiles.QueryService.WorldToTile(position, tiles.CurrentMap.MapId), out AreaRecord area)
                && !string.IsNullOrWhiteSpace(area.DisplayName))
            {
                return area.DisplayName.Trim();
            }

            return fallback;
        }

        /// <summary>Area and world position, for a log line.</summary>
        public static string Where(Vector3 position)
        {
            return $"{AreaName(position, "no area")} {position.ToString("F1")}";
        }
    }
}
