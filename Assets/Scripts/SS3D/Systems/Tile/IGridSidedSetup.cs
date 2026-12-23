using SS3D.Data.Persistence;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// A setup that names sides of the tile grid (a wall's panels, a disposal pipe's ends), so it has to turn with the
    /// object when the map editor turns a whole room. Both methods work on the saved JSON alone: the editor calls them on
    /// the prefab, before anything is placed.
    /// </summary>
    public interface IGridSidedSetup : IPersistentSetup
    {
        /// <summary><paramref name="json"/> with every side moved on by <paramref name="quarterTurns"/> clockwise quarter turns.</summary>
        string TurnSetup(string json, int quarterTurns);

        /// <summary>
        /// The setup when a copy lands on one already standing there (two rooms sharing a wall). Either may be null, the
        /// default. The one landing wins unless the component can keep both.
        /// </summary>
        string MergeSetup(string standing, string landing) => landing;
    }
}
