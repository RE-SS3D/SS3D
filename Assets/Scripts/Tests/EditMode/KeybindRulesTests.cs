using NUnit.Framework;
using SS3D.Systems.Inputs;
using UnityEngine.InputSystem;

namespace EditorTests
{
    public class KeybindRulesTests
    {
        private const int Gameplay = 1;
        private const int BuildMenu = 2;

        private static KeybindRow Row(string id, string path, int contexts, string modifier = null, bool readOnly = false,
            string defaultPath = null) =>
            new(id, id, "Map", path, modifier, contexts, readOnly, defaultPath);

        [Test]
        public void RebindingToAFreeKeyChangesOnlyThatRow()
        {
            KeybindRow[] rows = { Row("Use", "<Keyboard>/e", Gameplay), Row("Drop", "<Keyboard>/q", Gameplay) };

            KeybindResult result = KeybindRules.Rebind(rows, "Use", "<Keyboard>/g");

            Assert.That(result.Accepted, Is.True);
            Assert.That(result.Changes, Is.EqualTo(new[] { new KeybindChange("Use", "<Keyboard>/g") }));
            Assert.That(result.Notice, Is.Null);
        }

        [Test]
        public void ConflictWithACoActiveRowSwapsTheTwoKeys()
        {
            KeybindRow[] rows = { Row("Use", "<Keyboard>/e", Gameplay), Row("Drop", "<Keyboard>/q", Gameplay) };

            KeybindResult result = KeybindRules.Rebind(rows, "Drop", "<Keyboard>/e");

            Assert.That(result.Changes, Is.EquivalentTo(new[]
            {
                new KeybindChange("Drop", "<Keyboard>/e"),
                new KeybindChange("Use", "<Keyboard>/q"),
            }));
            Assert.That(result.Notice, Is.EqualTo("Use is now Q"));
        }

        [Test]
        public void RowsNeverActiveTogetherMayShareAKey()
        {
            KeybindRow[] rows = { Row("Use", "<Keyboard>/e", Gameplay), Row("Rotate", "<Keyboard>/r", BuildMenu) };

            KeybindResult result = KeybindRules.Rebind(rows, "Rotate", "<Keyboard>/e");

            Assert.That(result.Changes, Is.EqualTo(new[] { new KeybindChange("Rotate", "<Keyboard>/e") }));
        }

        [Test]
        public void ModifierChordDoesNotConflictWithTheBareKey()
        {
            KeybindRow[] rows =
            {
                Row("Drop", "<Keyboard>/q", Gameplay),
                Row("Rotate Left", "<Keyboard>/e", Gameplay, modifier: "<Keyboard>/ctrl"),
            };

            KeybindResult result = KeybindRules.Rebind(rows, "Rotate Left", "<Keyboard>/q");

            Assert.That(result.Changes, Is.EqualTo(new[] { new KeybindChange("Rotate Left", "<Keyboard>/q") }));
        }

        [Test]
        public void KeyHeldByAReadOnlyRowIsRefused()
        {
            KeybindRow[] rows = { Row("Use", "<Keyboard>/e", Gameplay), Row("Examine", "<Keyboard>/leftShift", Gameplay, readOnly: true) };

            KeybindResult result = KeybindRules.Rebind(rows, "Use", "<Keyboard>/leftShift");

            Assert.That(result.Accepted, Is.False);
            Assert.That(result.Changes, Is.Empty);
            Assert.That(result.Notice, Is.EqualTo("Left Shift is reserved for Examine"));
        }

        [Test]
        public void ReadOnlyRowCannotBeRebound()
        {
            KeybindRow[] rows = { Row("Toggle Menu", "<Keyboard>/escape", Gameplay, readOnly: true) };

            Assert.That(KeybindRules.Rebind(rows, "Toggle Menu", "<Keyboard>/g").Accepted, Is.False);
        }

        [Test]
        public void SwapAlsoMovesEveryOtherRowThatHeldTheKey()
        {
            KeybindRow[] rows =
            {
                Row("Rotate Left", "<Keyboard>/q", Gameplay, modifier: "<Keyboard>/ctrl"),
                Row("Rotate Right", "<Keyboard>/e", Gameplay, modifier: "<Keyboard>/ctrl"),
                Row("Snap Right", "<Keyboard>/e", Gameplay, modifier: "<Keyboard>/ctrl"),
            };

            KeybindResult result = KeybindRules.Rebind(rows, "Rotate Left", "<Keyboard>/e");

            Assert.That(result.Changes, Is.EquivalentTo(new[]
            {
                new KeybindChange("Rotate Left", "<Keyboard>/e"),
                new KeybindChange("Rotate Right", "<Keyboard>/q"),
                new KeybindChange("Snap Right", "<Keyboard>/q"),
            }));
            Assert.That(result.Notice, Is.EqualTo("Rotate Right and Snap Right are now Ctrl + Q"));
        }

        [Test]
        public void ModifierOverlapsItsLeftAndRightKeys()
        {
            KeybindRow[] rows = { Row("Drag", "<Keyboard>/ctrl", Gameplay), Row("Use", "<Keyboard>/e", Gameplay) };

            KeybindResult result = KeybindRules.Rebind(rows, "Use", "<Keyboard>/rightCtrl");

            Assert.That(result.Changes, Is.EquivalentTo(new[]
            {
                new KeybindChange("Use", "<Keyboard>/rightCtrl"),
                new KeybindChange("Drag", "<Keyboard>/e"),
            }));
        }

        [Test]
        public void PressingOneSideOfADefaultModifierRestoresBothSides()
        {
            KeybindRow[] rows = { Row("Examine", "<Keyboard>/x", Gameplay, defaultPath: "<Keyboard>/shift") };

            KeybindResult result = KeybindRules.Rebind(rows, "Examine", "<Keyboard>/leftShift");

            Assert.That(result.Changes, Is.EqualTo(new[] { new KeybindChange("Examine", "<Keyboard>/shift") }));
        }

        [Test]
        public void RowsThatShareADefaultKeyMayShareItAgain()
        {
            KeybindRow[] rows =
            {
                Row("Point", "<Keyboard>/g", Gameplay, defaultPath: "<Mouse>/middleButton"),
                Row("Mouse Rotation", "<Mouse>/middleButton", Gameplay),
            };

            KeybindResult result = KeybindRules.Rebind(rows, "Point", "<Mouse>/middleButton");

            Assert.That(result.Changes, Is.EqualTo(new[] { new KeybindChange("Point", "<Mouse>/middleButton") }));
        }

        [Test]
        public void DisplacedRowGoesUnboundWhenAThirdRowStillHoldsTheFreedKey()
        {
            KeybindRow[] rows =
            {
                Row("Point", "<Mouse>/middleButton", Gameplay),
                Row("Mouse Rotation", "<Mouse>/middleButton", Gameplay),
                Row("Use", "<Keyboard>/e", Gameplay),
            };

            KeybindResult result = KeybindRules.Rebind(rows, "Point", "<Keyboard>/e");

            Assert.That(result.Changes, Is.EquivalentTo(new[]
            {
                new KeybindChange("Point", "<Keyboard>/e"),
                new KeybindChange("Use", string.Empty),
            }));
        }

        [Test]
        public void ANewDefaultOnAKeyThePlayerGaveAnotherRow_GoesUnbound()
        {
            KeybindRow[] rows =
            {
                Row("Emotes", "<Keyboard>/u", Gameplay, defaultPath: "<Keyboard>/z"),
                Row("Belt", "<Keyboard>/u", Gameplay),
                Row("Bag", "<Keyboard>/i", Gameplay),
                Row("Build", "<Keyboard>/u", BuildMenu),
                Row("Turn", "<Keyboard>/u", Gameplay, modifier: "<Keyboard>/ctrl"),
                Row("Console", "<Keyboard>/u", Gameplay, readOnly: true),
            };

            Assert.That(KeybindRules.YieldToRebinds(rows), Is.EqualTo(new[] { new KeybindChange("Belt", string.Empty) }),
                "not the player's own, another key's, another menu's, a chord's or a fixed one");
        }

        [Test]
        public void DefaultsThatShareAKey_KeepIt()
        {
            KeybindRow[] rows =
            {
                Row("Point", "<Mouse>/middleButton", Gameplay),
                Row("Mouse Rotation", "<Mouse>/middleButton", Gameplay),
                Row("Use", "<Keyboard>/g", Gameplay, defaultPath: "<Keyboard>/e"),
            };

            Assert.That(KeybindRules.YieldToRebinds(rows), Is.Empty);
        }

        [Test]
        public void SavedOverridesReturnToAMapBuiltAgainInCode()
        {
            InputActionMap before = CodeBuiltMap();
            before.FindAction("Run").ApplyBindingOverride(0, "<Keyboard>/n");
            before.FindAction("Shove").ApplyBindingOverride(0, string.Empty);
            string json = before.SaveBindingOverridesAsJson();

            InputActionMap after = CodeBuiltMap();
            InputSubSystem.RestoreOverridesByName(after, json);

            Assert.That(after.FindAction("Run").bindings[0].effectivePath, Is.EqualTo("<Keyboard>/n"));
            Assert.That(after.FindAction("Shove").bindings[0].effectivePath, Is.Empty);
            Assert.That(after.FindAction("Point").bindings[0].effectivePath, Is.EqualTo("<Mouse>/middleButton"));
        }

        private static InputActionMap CodeBuiltMap()
        {
            InputActionMap map = new("System");
            map.AddAction("Run", InputActionType.Button, "<Keyboard>/space");
            map.AddAction("Shove", InputActionType.Button, "<Keyboard>/f");
            map.AddAction("Point", InputActionType.Button, "<Mouse>/middleButton");
            return map;
        }

        [TestCase("<Keyboard>/shift", null, "Shift")]
        [TestCase("<Keyboard>/q", "<Keyboard>/ctrl", "Ctrl + Q")]
        [TestCase("<Mouse>/forwardButton", null, "Forward")]
        [TestCase("<Keyboard>/capsLock", null, "Caps Lock")]
        public void KeysReadAsPlayersExpect(string path, string modifier, string text)
        {
            Assert.That(KeybindRules.DisplayName(path, modifier), Is.EqualTo(text));
        }
    }
}
