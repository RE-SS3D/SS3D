#if UNITY_EDITOR
using System.Collections;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Entities;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Tests.Recording;
using UnityEngine;

namespace SS3D.Tests.Recordings
{
    /// <summary>Holding an item out to someone and taking what is held out to you (inventory-storage.md §9).</summary>
    public sealed class OfferItemRecording : Recording.Recording
    {
        // RuntimeStation's Crew Quarters: open floor from x 5 to 15 and z -12 to -2.
        private static readonly Vector3 Mark = new(8f, 0f, -7f);
        private static readonly Shot[] Angles = { new("Side", 75f, 8f, 3f, 0.55f), new("Over the shoulder", -145f, 20f, 2.9f, 0.5f), Shot.GameView };

        private Entity _person;

        protected override void Script()
        {
            Scene("Offer an item", Mark, () => Ready(true), OfferThenTakeBack, Angles);
            Scene("Take what is offered", Mark, () => Ready(false), Take, Angles);
            Scene("Walk away from an offer", Mark, () => Ready(true), WalkAway, Angles);
        }

        private IEnumerator Ready(bool holding)
        {
            yield return SetIntent(IntentType.Help);
            UseRightHand();
            _person = Person(1.15f);
            if (holding)
            {
                Give(Items.Wrench);
            }
            else
            {
                Hand theirs = _person.GetComponent<Hands>().SelectedHand;
                SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(Items.Wrench, theirs.Container);
            }

            Player.Aim = Chest;
        }

        private IEnumerator OfferThenTakeBack()
        {
            yield return Hold(0.4f);
            Say("Click someone with an item: you hold it out to them", replay: true);
            yield return Player.Click();
            yield return Hold(2.6f);
            Say("Click again to take it back");
            yield return Player.Click();
            yield return Hold(1.4f);
        }

        private IEnumerator Take()
        {
            yield return Hold(0.4f);
            Say("They hold a wrench out to you");
            // Nobody plays the other person in a round of one: the server makes the offer, as their click does.
            _person.GetComponent<Hands>().SelectedHand.ServerOffer(Body.GetComponent<Hands>());
            yield return Hold(1.4f);
            Say("Click with an empty hand to take it", replay: true);
            yield return Player.Click();
            yield return Hold(2f);
        }

        private IEnumerator WalkAway()
        {
            yield return Hold(0.4f);
            Say("Offered");
            yield return Player.Click();
            yield return Hold(1.2f);
            Say("Two metres apart, the offer ends", replay: true);
            Player.Move = -Forward;
            yield return Hold(1f);
            Player.Move = Vector3.zero;
            yield return Hold(1.2f);
        }

        private Vector3 Chest() => _person.transform.position + (Vector3.up * 1.25f);
    }
}
#endif
