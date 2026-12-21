namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// Which loose item a wrenched pipe becomes and which pipe an item fits back as (atmospherics.md §8): a red pipe comes out
    /// as a red pipe item and goes back in red. Each item stacks only with its own kind. Every pipe that can burst is in
    /// <see cref="Kinds"/> or <see cref="NotWrenchable"/>; <c>PipeItemsTests</c> fails for one in neither.
    /// </summary>
    public static class PipeItems
    {
        /// <summary>Pipe tile name, its item's name and the item's display name. The items are built by <c>PipeItemRecipe</c>.</summary>
        public static readonly (string Pipe, string Item, string DisplayName)[] Kinds =
        {
            ("AtmosPipesSupply", "PipeItemSupply", "Supply pipe"),
            ("AtmosPipesMixed", "PipeItemMixed", "Mixed pipe"),
            ("AtmosPipesWaste", "PipeItemWaste", "Waste pipe"),
            ("AtmosPipesSurface", "PipeItemSurface", "Surface pipe"),
            ("AtmosPipesSurfaceRed", "PipeItemSurfaceRed", "Red surface pipe"),
            ("AtmosPipesSurfaceOrange", "PipeItemSurfaceOrange", "Orange surface pipe"),
            ("AtmosPipesSurfaceYellow", "PipeItemSurfaceYellow", "Yellow surface pipe"),
            ("AtmosPipesSurfaceGreen", "PipeItemSurfaceGreen", "Green surface pipe"),
            ("AtmosPipesSurfaceCyan", "PipeItemSurfaceCyan", "Cyan surface pipe"),
            ("AtmosPipesSurfaceBlue", "PipeItemSurfaceBlue", "Blue surface pipe"),
            ("AtmosPipesSurfacePurple", "PipeItemSurfacePurple", "Purple surface pipe"),
            ("AtmosPipesHeatExchange", "PipeItemHeatExchange", "Heat-exchange pipe"),
        };

        /// <summary>Pipe pieces a wrench leaves alone, with why.</summary>
        public static readonly (string Pipe, string Reason)[] NotWrenchable =
        {
            ("AtmosPipesHeatExchangeJunction", "Its facing decides which end is which; it waits for the devices (pipe-wrenching decision 7)"),
        };

        /// <summary>The item a pipe comes out as, or null for a pipe a wrench can't take out.</summary>
        public static string ItemFor(string pipeName)
        {
            foreach ((string pipe, string item, string _) in Kinds)
            {
                if (pipe == pipeName)
                    return item;
            }

            return null;
        }

        /// <summary>The pipe an item fits back as, or null for an item that isn't a pipe.</summary>
        public static string PipeFor(string itemName)
        {
            foreach ((string pipe, string item, string _) in Kinds)
            {
                if (item == itemName)
                    return pipe;
            }

            return null;
        }

        public static bool IsWrenchable(string pipeName) => ItemFor(pipeName) != null;
    }
}
