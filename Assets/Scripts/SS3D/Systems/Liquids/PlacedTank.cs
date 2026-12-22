using SS3D.Interactions.Interfaces;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// The tank a click landed on, for tools that refill at one (an extinguisher with water, a welder with fuel). Its reagents
    /// may sit on another object of the tank than the one clicked. A mug or a beaker is an item, not a tank.
    /// </summary>
    public static class PlacedTank
    {
        /// <summary>The tank <paramref name="target"/> is part of, while it holds some of <paramref name="reagent"/>.</summary>
        public static bool TryFindHolding(IInteractionTarget target, ushort reagent, out SubstanceContainer tank)
        {
            tank = null;
            if (target is not IGameObjectProvider provider || provider.GameObject == null)
            {
                return false;
            }

            PlacedTileObject placed = provider.GameObject.GetComponentInParent<PlacedTileObject>();
            tank = placed != null ? placed.GetComponentInChildren<SubstanceContainer>() : null;
            return tank != null && tank.GetVolume(reagent) > 0f;
        }
    }
}
