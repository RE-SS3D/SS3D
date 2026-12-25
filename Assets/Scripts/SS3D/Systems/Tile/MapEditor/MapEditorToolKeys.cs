using UnityEngine.InputSystem;

namespace SS3D.Systems.Tile.MapEditor
{
    /// <summary>The number keys that pick a tool, in the tool bar's order.</summary>
    internal static class MapEditorToolKeys
    {
        private static readonly (Key Digit, Key Numpad, MapEditorTool Tool)[] Keys =
        {
            (Key.Digit1, Key.Numpad1, MapEditorTool.Edit),
            (Key.Digit2, Key.Numpad2, MapEditorTool.Select),
            (Key.Digit3, Key.Numpad3, MapEditorTool.Dropper),
            (Key.Digit4, Key.Numpad4, MapEditorTool.Delete),
            (Key.Digit5, Key.Numpad5, MapEditorTool.Room),
            (Key.Digit6, Key.Numpad6, MapEditorTool.Templates),
        };

        /// <summary>The tool whose key went down this frame, or null.</summary>
        public static MapEditorTool? Pressed(Keyboard keyboard)
        {
            foreach ((Key digit, Key numpad, MapEditorTool tool) in Keys)
            {
                if (keyboard[digit].wasPressedThisFrame || keyboard[numpad].wasPressedThisFrame)
                    return tool;
            }

            return null;
        }
    }
}
