using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Interactions;
using SS3D.UI.MainHud.Components;
using UnityEngine.UIElements;

namespace EditorTests
{
    /// <summary>
    /// The intent module as the UI bible draws it (#gameplay/intent): one square for the intent there is, a palm or a
    /// fist, with both icons in it so a change morphs one into the other, and no key hints.
    /// </summary>
    public sealed class IntentModuleTests
    {
        [Test]
        public void IsOneSquare_ThatStartsOnHelp_AndSwitchesToHarm()
        {
            IntentModule module = new();
            List<VisualElement> squares = module.Query(className: "intent-toggle").ToList();

            Assert.AreEqual(1, squares.Count, "one square only (owner, 2026-12-15)");
            VisualElement square = squares[0];
            Assert.IsTrue(square.ClassListContains("intent-toggle--help"));
            Assert.IsFalse(square.ClassListContains("intent-toggle--harm"));

            module.SetIntent(IntentType.Harm);

            Assert.IsFalse(square.ClassListContains("intent-toggle--help"));
            Assert.IsTrue(square.ClassListContains("intent-toggle--harm"));
        }

        [Test]
        public void IsIconsOnly_WithNoKeyHints()
        {
            IntentModule module = new();

            Assert.IsNotNull(module.Q(className: "intent-toggle__icon--help"), "an open palm for Help");
            Assert.IsNotNull(module.Q(className: "intent-toggle__icon--harm"), "a fist for Harm");
            Assert.AreEqual(0, module.Query<Label>().ToList().Count, "no words");
            Assert.IsNull(module.Q(className: "intent-module__hints"), "no key hints (owner, 2026-12-12)");
        }
    }
}
