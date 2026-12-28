using NUnit.Framework;
using SS3D.UI.StoragePanel;
using UnityEngine.UIElements;

namespace EditorTests
{
    /// <summary>A slot is found by its bounds, which hold the pointer even under a window: what is picked says which one is on top.</summary>
    public class PointerCoverTests
    {
        private VisualElement _hudWell;
        private VisualElement _bag;
        private VisualElement _bagSlot;
        private VisualElement _windowFrame;

        [SetUp]
        public void BuildDocuments()
        {
            VisualElement panel = new();
            _hudWell = Nested(Nested(panel));
            _bag = Nested(Nested(panel));
            _bagSlot = Nested(_bag);
            _windowFrame = Nested(Nested(Nested(panel)));
        }

        [Test]
        public void AWindowsFrameCoversWhatIsUnderIt()
        {
            Assert.IsTrue(PointerCover.Covers(_windowFrame, _bagSlot), "a bag's slot under the Search window");
            Assert.IsTrue(PointerCover.Covers(_windowFrame, _hudWell), "a HUD well under it");
            Assert.IsTrue(PointerCover.Covers(_bag, _hudWell), "a HUD well under a bag's edge");
        }

        [Test]
        public void ASlotOnTopIsNotCovered()
        {
            Assert.IsFalse(PointerCover.Covers(_bagSlot, _bagSlot));
            Assert.IsFalse(PointerCover.Covers(Nested(_bagSlot), _bagSlot), "its icon is part of it");
            Assert.IsFalse(PointerCover.Covers(_bag, _bagSlot), "its own panel");
            Assert.IsFalse(PointerCover.Covers(null, _hudWell), "a well that lets the pointer through");
        }

        private static VisualElement Nested(VisualElement parent)
        {
            VisualElement child = new();
            parent.Add(child);
            return child;
        }
    }
}
