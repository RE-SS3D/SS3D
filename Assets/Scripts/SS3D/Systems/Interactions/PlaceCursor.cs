namespace SS3D.Systems.Interactions
{
    /// <summary>When the game cursor shows the placing cross (a marker for where the held item will go).</summary>
    public enum PlaceCursor
    {
        /// <summary>Not placing: the dot, a hand or the reticle decides.</summary>
        None = 0,

        /// <summary>A click would put the held item down at the pointer (a table), or what the body drags or carries.</summary>
        Hover = 1,

        /// <summary>
        /// Throw mode (R) or an aimed drop (Q held) is on: the pointer marks where the item will go, and replaces the
        /// zone reticle, which would otherwise be a second marker.
        /// </summary>
        Aim = 2,
    }

    /// <summary>The pure half of the placing cursor: which of the three states the owner is in.</summary>
    public static class PlaceCursorRules
    {
        /// <param name="throwMode">Throw mode is on.</param>
        /// <param name="aimingDrop">The drop key has been held long enough to aim the drop.</param>
        /// <param name="canPlaceHere">A plain click on the hovered spot would put the held item down.</param>
        public static PlaceCursor Resolve(bool throwMode, bool aimingDrop, bool canPlaceHere)
        {
            if (throwMode || aimingDrop)
            {
                return PlaceCursor.Aim;
            }

            return canPlaceHere ? PlaceCursor.Hover : PlaceCursor.None;
        }
    }
}
