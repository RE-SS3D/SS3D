using SS3D.Core;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor.SystemsView;
using SS3D.Systems.Tile.SpawnPoints;
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace SS3D.Systems.Bots.SystemsView
{
    /// <summary>
    /// How the Patrol view draws and words its codes on the client: a route is a line in its colour, and a beacon a dark
    /// square framed in it, with an arrow toward the first step to its next one.
    /// </summary>
    public sealed class PatrolSystemsViewStyle : ISystemsViewStyle
    {
        public static readonly PatrolSystemsViewStyle Instance = new();

        private static readonly Color Backing = new(0.05f, 0.06f, 0.08f, 0.95f);
        private static readonly Color Arrow = new(0.97f, 0.97f, 0.97f, 1f);

        private const float OutlineHalf = 0.32f;
        private const float FrameHalf = 0.28f;
        private const float InnerHalf = 0.2f;
        private const float SlotStep = 0.14f;

        /// <summary>
        /// The mapped beacon on a tile as this client knows it (the synced spawn markers) unless a test sets its own.
        /// </summary>
        public Func<Vector2Int, (string Name, string Next)?> BeaconAt { get; set; } = DefaultBeaconAt;

        public Vector2 SlotOffset(byte slot) => slot switch
        {
            1 => new Vector2(SlotStep, SlotStep),
            2 => new Vector2(-SlotStep, -SlotStep),
            3 => new Vector2(SlotStep, -SlotStep),
            _ => Vector2.zero,
        };

        public void DrawBadge(SystemsViewMeshBuilder mesh, Vector3 centre, SystemsViewBadge badge, Func<int, Color> colorOf)
        {
            mesh.AddSquare(centre, OutlineHalf, Backing);
            mesh.AddSquare(centre, FrameHalf, colorOf(badge.ViewId));
            mesh.AddSquare(centre, InnerHalf, Backing);
            if ((badge.State & PatrolSystemsViewSource.Leads) == 0)
            {
                mesh.AddSquare(centre, 0.07f, Arrow);
                return;
            }

            Vector2Int step = SystemsViewLinks.Step(badge.Facing);
            Vector3 ahead = new(step.x, 0f, step.y);
            Vector3 side = new(step.y, 0f, -step.x);
            mesh.AddTriangle(centre + (ahead * 0.17f), centre - (ahead * 0.11f) + (side * 0.14f),
                centre - (ahead * 0.11f) - (side * 0.14f), Arrow);
        }

        public string Describe(SystemsViewStructure structure, Vector2Int tile)
        {
            if (structure == null)
                return string.Empty;

            StringBuilder text = new();
            if (structure.Badges.TryGetValue(new SystemsViewKey(tile), out SystemsViewBadge badge))
            {
                (string Name, string Next)? beacon = BeaconAt?.Invoke(tile);
                SystemsViewText.NewRow(text).Append(beacon?.Name ?? "Beacon");
                if (beacon is { } known)
                    text.Append(string.IsNullOrEmpty(known.Next) ? ", leads nowhere" : $", then {known.Next}");
                text.Append(" · ").Append(LabelOf(structure, badge.ViewId));
            }
            else
            {
                for (byte slot = 0; slot < PatrolSystemsViewSource.Slots; slot++)
                {
                    if (structure.Segments.TryGetValue(new SystemsViewKey(tile, slot), out SystemsViewSegment line))
                        SystemsViewText.NewRow(text).Append(LabelOf(structure, line.ViewId));
                }
            }

            return text.ToString();
        }

        public void TraceTargets(SystemsViewStructure structure, Vector2Int tile, TileLayer layer, List<SystemsViewTraceSide> into)
        {
            if (structure == null || into == null)
                return;

            if (structure.Badges.TryGetValue(new SystemsViewKey(tile), out SystemsViewBadge badge))
                SystemsViewText.AddTarget(into, badge.ViewId, null);

            for (byte slot = 0; slot < PatrolSystemsViewSource.Slots; slot++)
            {
                if (structure.Segments.TryGetValue(new SystemsViewKey(tile, slot), out SystemsViewSegment line))
                    SystemsViewText.AddTarget(into, line.ViewId, null);
            }
        }

        private static (string Name, string Next)? DefaultBeaconAt(Vector2Int tile) =>
            SubSystems.TryGet(out TileSubSystem tiles) && tiles.SpawnPoints.TryGetAt(new Vector3(tile.x, 0f, tile.y), out SpawnPointRecord record)
            && PatrolBeaconRoute.IsBeacon(record)
                ? (record.BeaconName, record.NextBeacon)
                : null;

        private static string LabelOf(SystemsViewStructure structure, int viewId) =>
            structure.Networks.TryGetValue(viewId, out SystemsViewNetwork network) ? network.Label : $"Route {viewId}";
    }
}
