using SS3D.Core;
using SS3D.Systems.Inputs;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Tile.MapEditor
{
    /// <summary>The turn key, for what the select and template tools carry on the cursor.</summary>
    internal static class MapEditorTurnKey
    {
        /// <summary>1 for R, a clockwise quarter turn; -1 with Shift; else 0.</summary>
        public static int Pressed()
        {
            if (InputInterface.IsCapturingText || !SubSystems.TryGet(out InputSubSystem input)
                || !input.Inputs.TileCreator.Rotate.WasPerformedThisFrame())
                return 0;

            return Keyboard.current != null && Keyboard.current.shiftKey.isPressed ? -1 : 1;
        }
    }
}
