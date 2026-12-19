using FishNet.Object;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>Server: what a cell holds, for taking a pipe out of it and fitting one in (<see cref="PipeWrenchRules"/>).</summary>
    internal static class PipeCells
    {
        public static bool TryGet(TileMap map, Vector2Int cell, TileLayer layer, out PlacedTileObject placed)
        {
            placed = null;
            return map != null
                && map.TryGetTileLocation(layer, new Vector3(cell.x, 0f, cell.y), out ITileLocation location)
                && location.TryGetPlacedObject(out placed)
                && placed != null;
        }

        /// <summary>The turf's kind on <paramref name="cell"/>, or null for bare plating or nothing.</summary>
        public static TileObjectGenericType? Turf(TileMap map, Vector2Int cell) =>
            TryGet(map, cell, TileLayer.Turf, out PlacedTileObject turf) ? turf.GenericType : null;

        public static Vector2Int CellOf(Vector3 position) => new(Mathf.RoundToInt(position.x), Mathf.RoundToInt(position.z));

        public static PipeFitProblem CellProblem(TileMap map, Vector2Int cell, TileLayer layer) =>
            PipeWrenchRules.CellProblem(Turf(map, cell), TileUnderfloorVisibility.IsUnderfloorLayer(layer));

        public static string KeyOf(PipeFitProblem problem) => problem switch
        {
            PipeFitProblem.NoPlating => ActionMessageKeys.PipeNoPlating,
            PipeFitProblem.InWall => ActionMessageKeys.PipeInWall,
            PipeFitProblem.FloorInTheWay => ActionMessageKeys.PipeFloorInTheWay,
            PipeFitProblem.LayerTaken => ActionMessageKeys.PipeLayerTaken,
            _ => null,
        };

        /// <summary>The body behind the hand doing it.</summary>
        public static NetworkObject ActorOf(InteractionEvent interactionEvent)
        {
            if (interactionEvent?.Source is not IGameObjectProvider provider || provider.GameObject == null)
                return null;

            HumanoidBodyStateMachine body = provider.GameObject.GetComponentInParent<HumanoidBodyStateMachine>();
            return body != null ? body.NetworkObject : null;
        }

        /// <summary>A line everyone nearby sees about <paramref name="actor"/>, on the same label as pointing.</summary>
        public static void Narrate(string key, NetworkObject actor, NetworkObject target)
        {
            if (actor != null && SubSystems.TryGet(out ActionMessageSubSystem messages))
                messages.Narrate(key, actor, target, null, ActionVisibility.Public);
        }

        public static void Warn(string key, NetworkObject actor, string word = null)
        {
            if (key != null && actor != null && SubSystems.TryGet(out ActionMessageSubSystem messages))
                messages.Warn(key, actor, word);
        }
    }
}
