using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Inputs;
using UnityEngine.InputSystem;

namespace EditorTests
{
    /// <summary>
    /// The keys <see cref="InputSubSystem"/> binds in code for play (Toggle Hints, Run, the alternative camera's snaps,
    /// the intent, the shove, Metabolism, Fall Down, Resist and the quick equip keys) are bound to nothing in the Controls asset that is live at the same time, so one press never does two things
    /// (keys 1 and 3 used to snap the camera and fire Ability 1 and 3 too).
    /// </summary>
    public class InputKeyClashTests
    {
        private static readonly string[] CodeBoundPlayKeys =
        {
            InputSubSystem.ToggleHoverHintsKey,
            InputSubSystem.RunKey,
            InputSubSystem.AlternativeSnapLeftKey,
            InputSubSystem.AlternativeSnapRightKey,
            InputSubSystem.ToggleIntentKey,
            InputSubSystem.ShoveKey,
            InputSubSystem.MetabolismKey,
            InputSubSystem.FallDownKey,
            InputSubSystem.ResistKey,
            InputSubSystem.EmotesKey,
            InputSubSystem.QuickEquipKey,
            InputSubSystem.QuickEquipBeltKey,
            InputSubSystem.QuickEquipBagKey,
        };

        [Test]
        public void KeysBoundInCodeForPlay_AreBoundToNothingInTheAsset()
        {
            Controls controls = new();
            try
            {
                InputSubSystem.EraseRetiredBindings(controls);

                // The maps live in Gameplay and TileMenu, where these keys are.
                InputActionMap[] live =
                {
                    controls.Movement.Get(), controls.Camera.Get(), controls.Interactions.Get(), controls.Hotkeys.Get(),
                    controls.Abilities.Get(), controls.Other.Get(), controls.TileCreator.Get(),
                };

                List<string> clashes = new();
                foreach (InputActionMap map in live)
                {
                    foreach (InputBinding binding in map.bindings)
                    {
                        if (binding.isComposite || string.IsNullOrEmpty(binding.path))
                        {
                            continue;
                        }

                        foreach (string key in CodeBoundPlayKeys)
                        {
                            if (string.Equals(binding.path, key, System.StringComparison.OrdinalIgnoreCase))
                            {
                                clashes.Add($"{map.name}/{binding.action} on {key}");
                            }
                        }
                    }
                }

                Assert.That(clashes, Is.Empty, "A key bound in code for play is also bound in the asset");
            }
            finally
            {
                // Not controls.Dispose(): it calls Object.Destroy, which edit mode refuses ("Destroy may not be called from edit mode!").
                UnityEngine.Object.DestroyImmediate(controls.asset);
            }
        }
    }
}
