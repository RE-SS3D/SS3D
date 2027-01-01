#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Tests.Recording;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Tests.Recordings
{
    /// <summary>The quick equip, belt and backpack keys (inventory-storage.md §9).</summary>
    public sealed class QuickEquipRecording : Recording.Recording
    {
        // RuntimeStation's Crew Quarters: open floor from x 5 to 15 and z -12 to -2.
        private static readonly Vector3 Mark = new(8f, 0f, -7f);
        private static readonly Shot[] Angles = { Shot.GameView, new("Front", 30f, 10f, 2.4f, 0f), new("Side", 90f, 8f, 2.6f, 0f) };

        protected override void Script()
        {
            Scene("Put on a hat", Mark, () => Ready(Items.HardHatYellow, ContainerType.Head), PutOnHat, Angles);
            Scene("Belt key", Mark, () => Ready(Items.Toolbelt, ContainerType.Belt), Belt, Angles);
            Scene("Backpack key", Mark, () => Ready(Items.Wrench, ContainerType.Pocket), Bag, Angles);
            Scene("Nowhere to put it", Mark, () => Ready(Items.Backpack, ContainerType.Head), Nowhere, Angles);
        }

        private IEnumerator Ready(string item, ContainerType emptied)
        {
            yield return SetIntent(IntentType.Help);
            HumanInventory inventory = Body.GetComponent<HumanInventory>();
            for (int i = 0; inventory.TryGetTypeContainer(emptied, i, out AttachedContainer slot); i++)
            {
                foreach (Item worn in new List<Item>(slot.Items))
                {
                    ItemLifecycle.ServerDelete(worn);
                }
            }

            Give(item);
            Player.Aim = () => Body.transform.position + (Forward * 1.5f);
            yield return Hold(0.4f);
        }

        private IEnumerator PutOnHat()
        {
            yield return Hold(0.5f);
            Say("Y puts on what you hold", replay: true);
            yield return Player.Tap(Key.Y);
            yield return Hold(1.8f);
        }

        private IEnumerator Belt()
        {
            yield return Hold(0.5f);
            Say("U with a belt in hand puts it on");
            yield return Player.Tap(Key.U);
            yield return Hold(1.3f);
            Give(Items.Crowbar);
            yield return Hold(0.6f);
            Say("U with a tool in hand stows it in the belt", replay: true);
            yield return Player.Tap(Key.U);
            yield return Hold(1.4f);
            Say("U with an empty hand takes it back out");
            yield return Player.Tap(Key.U);
            yield return Hold(1.4f);
        }

        private IEnumerator Bag()
        {
            yield return Hold(0.5f);
            Say("I stows it in the backpack", replay: true);
            yield return Player.Tap(Key.I);
            yield return Hold(1.5f);
            Say("I with an empty hand takes the last thing back out");
            yield return Player.Tap(Key.I);
            yield return Hold(1.5f);
        }

        private IEnumerator Nowhere()
        {
            yield return Hold(0.5f);
            Say("A second backpack fits nowhere, and you are told so", replay: true);
            yield return Player.Tap(Key.Y);
            yield return Hold(2f);
        }
    }
}
#endif
