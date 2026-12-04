using NUnit.Framework;
using SS3D.Systems.Tile.MapEditor.UI;
using UnityEngine.UIElements;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// WASD must not walk UI focus into the palette search field (playtest feedback, 2026-12): directional navigation is
    /// dropped inside the editor, Tab only between text fields, and focus in another UI is left alone.
    /// </summary>
    public sealed class MapEditorNavigationGuardTests
    {
        private VisualElement _editorRoot;
        private Button _slot;
        private TextField _search;

        [SetUp]
        public void SetUp()
        {
            _editorRoot = new VisualElement();
            _slot = new Button();
            _search = new TextField();
            _editorRoot.Add(_slot);
            _editorRoot.Add(_search);
        }

        [TestCase(NavigationMoveEvent.Direction.Up)]
        [TestCase(NavigationMoveEvent.Direction.Down)]
        [TestCase(NavigationMoveEvent.Direction.Left)]
        [TestCase(NavigationMoveEvent.Direction.Right)]
        public void DirectionalMove_IsBlocked_WhetherFocusIsOnASlotATextFieldOrNowhere(NavigationMoveEvent.Direction direction)
        {
            Assert.IsTrue(MapEditorNavigationGuard.ShouldBlock(direction, _slot, _editorRoot));
            Assert.IsTrue(MapEditorNavigationGuard.ShouldBlock(direction, _search, _editorRoot));
            Assert.IsTrue(MapEditorNavigationGuard.ShouldBlock(direction, null, _editorRoot));
        }

        [TestCase(NavigationMoveEvent.Direction.Next)]
        [TestCase(NavigationMoveEvent.Direction.Previous)]
        public void Tab_IsBlockedFromASlot_ButMovesBetweenTextFields(NavigationMoveEvent.Direction direction)
        {
            Assert.IsTrue(MapEditorNavigationGuard.ShouldBlock(direction, _slot, _editorRoot));
            Assert.IsTrue(MapEditorNavigationGuard.ShouldBlock(direction, null, _editorRoot));
            Assert.IsFalse(MapEditorNavigationGuard.ShouldBlock(direction, _search, _editorRoot));
        }

        [Test]
        public void FocusInAnotherUi_IsLeftAlone()
        {
            Button elsewhere = new();
            Assert.IsFalse(MapEditorNavigationGuard.ShouldBlock(NavigationMoveEvent.Direction.Up, elsewhere, _editorRoot));
        }
    }
}
