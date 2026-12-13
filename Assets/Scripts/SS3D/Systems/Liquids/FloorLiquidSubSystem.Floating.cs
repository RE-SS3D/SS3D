using SS3D.Core;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>Light loose items float on deep liquid (<see cref="FloorLiquidFloating"/>), on the server.</summary>
    public sealed partial class FloorLiquidSubSystem
    {
        private readonly FloorLiquidFloating _floating = new();

        // Every liquid step, after the liquid ran: which items float, and on what.
        private void FindFloaters()
        {
            FloorLiquidCatalog catalog = FloorLiquidCatalog.Instance;
            if (catalog == null || !SubSystems.TryGet(out TileSubSystem tileSystem) || tileSystem.QueryService == null)
            {
                return;
            }

            _floating.Find(_tiles, tileSystem.QueryService, catalog, _hazards);
        }

        private void FixedUpdate()
        {
            if (!IsServerInitialized || _floating.Count == 0)
            {
                return;
            }

            FloorLiquidCatalog catalog = FloorLiquidCatalog.Instance;
            if (catalog != null)
            {
                _floating.Push(Time.fixedDeltaTime, catalog);
            }
        }
    }
}
