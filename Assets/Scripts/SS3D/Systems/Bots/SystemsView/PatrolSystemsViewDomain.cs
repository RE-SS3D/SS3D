using SS3D.Systems.Tile.MapEditor;
using SS3D.Systems.Tile.MapEditor.SystemsView;
using SS3D.Systems.Tile.TileMapCreator;
using SS3D.Systems.Tile.SpawnPoints;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Bots.SystemsView
{
    /// <summary>
    /// Registers the Patrol view's client half with the shared map editor code (<see cref="SystemsViewDomains"/>). Runs on
    /// load in players and in the editor, so EditMode tests see it too.
    /// </summary>
    public static class PatrolSystemsViewDomain
    {
        public static readonly SystemsViewLegendEntry[] Legend = new SystemsViewLegendEntry[]
        {
            new("Each colour is one patrol route. A line is the way a bot walks from a beacon to its next one.",
                SystemsViewLegend.NetworkSwatches),
            new("A square is a beacon; its arrow sets off toward the next one."),
            new($"Place beacons from {MapEditorSubTabs.PathOf(MapEditorSubcategory.Patrol)} in walking order, and change the order in the list above the library. Bots with patrol on walk them; with none on the map they stroll."),
            new("Select a beacon or its line to trace the route."),
        }.Concat(SystemsViewProblems.Legend(PatrolProblemAnalyzer.Kinds)).ToArray();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        public static void Register() => SystemsViewDomains.Register(new SystemsViewDomain
        {
            View = SystemsViewKind.Patrol,
            Style = PatrolSystemsViewStyle.Instance,
            Legend = Legend,
            Problems = PatrolProblemAnalyzer.Kinds,
            // Routes run over the floor: the station stays as it is, and what runs under it is taken out of the picture.
            Dims = new[] { TileLayerCategory.Cables, TileLayerCategory.GasPipes, TileLayerCategory.Disposals },
            OnlyMarkers = SpawnPointKind.PatrolBeacon,
        });
    }
}
