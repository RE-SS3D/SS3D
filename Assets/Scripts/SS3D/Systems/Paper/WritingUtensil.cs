using UnityEngine;

namespace SS3D.Systems.Paper
{
    /// <summary>
    /// Something you write, draw or stamp on a page with: a pen, a marker, a stamp. It sets the ink, line width and
    /// text size, and which edits it can make. Ink is a Palette05 cell: the paper recipe reads the palette and
    /// bakes the colour into <see cref="_ink"/>, and a test keeps the two in step. A stamp has only
    /// <see cref="WritingModes.Stamp"/> and the stamp it leaves.
    /// </summary>
    public sealed class WritingUtensil : MonoBehaviour
    {
        [SerializeField]
        private WritingModes _modes = WritingModes.Text | WritingModes.Freehand;

        [Tooltip("Palette05 cell the ink comes from: column, row from the top.")]
        [SerializeField]
        private Vector2Int _paletteCell = new(1, 0);

        [Tooltip("The ink, baked from the palette cell by the paper recipe.")]
        [SerializeField]
        private Color32 _ink = new(19, 19, 20, 255);

        [Tooltip("Line width in page units (a page is 1000 wide).")]
        [SerializeField]
        private byte _strokeWidth = 5;

        [Tooltip("Text size in page units.")]
        [SerializeField]
        private byte _textSize = 40;

        [Tooltip("Stamps only: the PaperSettings stamp id it leaves.")]
        [SerializeField]
        private byte _stamp;

        public WritingModes Modes => _modes;

        public Vector2Int PaletteCell => _paletteCell;

        public Color32 Ink => _ink;

        public UtensilSpec Spec => new(_modes, _ink, _strokeWidth, _textSize, _stamp);

#if UNITY_EDITOR
        /// <summary>Editor recipes.</summary>
        public void EditorSet(WritingModes modes, Vector2Int paletteCell, Color32 ink, byte strokeWidth, byte textSize, byte stamp)
        {
            _modes = modes;
            _paletteCell = paletteCell;
            _ink = ink;
            _strokeWidth = strokeWidth;
            _textSize = textSize;
            _stamp = stamp;
        }
#endif
    }
}
