using NUnit.Framework;
using SS3D.Interactions;
using SS3D.UI.MainHud.Components;
using UnityEngine.UIElements;

namespace EditorTests
{
    /// <summary>The intent module as the UI bible draws it (#gameplay/intent): a palm and a fist, the chosen side lit, no key hints.</summary>
    public sealed class IntentModuleTests
    {
        private const string Active = "intent-toggle__segment--active";

        [Test]
        public void StartsOnHelp_AndLightsTheChosenSide()
        {
            IntentModule module = new();
            VisualElement help = module.Q(className: "intent-toggle__segment--help");
            VisualElement harm = module.Q(className: "intent-toggle__segment--harm");

            Assert.IsTrue(help.ClassListContains(Active));
            Assert.IsFalse(harm.ClassListContains(Active));

            module.SetIntent(IntentType.Harm);

            Assert.IsFalse(help.ClassListContains(Active));
            Assert.IsTrue(harm.ClassListContains(Active));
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
