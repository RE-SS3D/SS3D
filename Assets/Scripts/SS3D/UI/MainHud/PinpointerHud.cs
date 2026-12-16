using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Abilities;
using SS3D.Systems.Gamemodes;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Screens;

namespace SS3D.UI.MainHud
{
    /// <summary>
    /// Drives the disk pinpointer chip (MVP1 M14): shown while either local hand holds a <see cref="Pinpointer"/>,
    /// with its last server reading; the arrow is turned for the camera every frame (plan Decisions 3, 14, 15).
    /// Kept out of <see cref="MainHudSubSystem"/>, which is at its class-size ratchet.
    /// </summary>
    public sealed class PinpointerHud
    {
        private readonly List<PinpointerReading?> _heldPinpointers = new();

        public void Refresh(Hands hands, MainHudView view)
        {
            if (view == null)
            {
                return;
            }

            _heldPinpointers.Clear();
            if (hands != null && hands.PlayerHands != null)
            {
                foreach (Hand hand in hands.PlayerHands)
                {
                    Item held = hand != null && hand.Container != null ? hand.ItemInHand : null;
                    _heldPinpointers.Add(held != null && held.TryGetComponent(out Pinpointer pinpointer)
                        ? pinpointer.ClientReading
                        : null);
                }
            }

            PinpointerReading? reading = PinpointerRules.ChipReading(_heldPinpointers);
            float cameraYaw = 0f;
            if (reading != null && SubSystems.TryGet(out CameraSubSystem cameras) && cameras.PlayerCamera != null)
            {
                cameraYaw = cameras.PlayerCamera.transform.eulerAngles.y;
            }

            bool overAbilityBar = SubSystems.TryGet(out AbilitySubSystem abilities) && abilities.Slots.IsVisible;
            view.SetPinpointer(reading, cameraYaw, overAbilityBar);
        }
    }
}
