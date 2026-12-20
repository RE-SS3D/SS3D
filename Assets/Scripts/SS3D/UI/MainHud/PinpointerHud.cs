using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Gamemodes;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Screens;

namespace SS3D.UI.MainHud
{
    /// <summary>
    /// Drives the disk pinpointer chip (MVP1 M14): shown while a <see cref="Pinpointer"/> sits in one of the local body's
    /// own slots (a hand, a pocket, the belt, suit storage; not inside a bag), as in /tg/ (owner, 2026-12-20),
    /// with its last server reading; the arrow is turned for the camera every frame (plan Decisions 3, 14, 15).
    /// Kept out of <see cref="MainHudSubSystem"/>, which is at its class-size ratchet.
    /// </summary>
    public sealed class PinpointerHud
    {
        private readonly List<PinpointerReading?> _heldPinpointers = new();

        public void Refresh(HumanInventory inventory, MainHudView view)
        {
            if (view == null)
            {
                return;
            }

            _heldPinpointers.Clear();
            IReadOnlyList<AttachedContainer> slots = inventory != null ? inventory.ContainersOnPlayer : null;
            for (int i = 0; slots != null && i < slots.Count; i++)
            {
                AttachedContainer slot = slots[i];
                if (slot == null)
                {
                    continue;
                }

                foreach (Item carried in slot.Items)
                {
                    if (carried != null && carried.TryGetComponent(out Pinpointer pinpointer))
                    {
                        _heldPinpointers.Add(pinpointer.ClientReading);
                    }
                }
            }

            PinpointerReading? reading = PinpointerRules.ChipReading(_heldPinpointers);
            float cameraYaw = 0f;
            if (reading != null && SubSystems.TryGet(out CameraSubSystem cameras) && cameras.PlayerCamera != null)
            {
                cameraYaw = cameras.PlayerCamera.transform.eulerAngles.y;
            }

            view.SetPinpointer(reading, cameraYaw);
        }
    }
}
