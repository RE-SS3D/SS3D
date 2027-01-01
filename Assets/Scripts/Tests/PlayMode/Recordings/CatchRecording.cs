#if UNITY_EDITOR
using System.Collections;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities;
using SS3D.Systems.Inventory.Items;
using SS3D.Tests.Recording;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Tests.Recordings
{
    /// <summary>Catching what is thrown at you (combat.md §3): a wrench, a glass, and the two times nobody catches.</summary>
    public sealed class CatchRecording : Recording.Recording
    {
        // RuntimeStation's Crew Quarters: open floor from x 5 to 15 and z -12 to -2.
        private static readonly Vector3 Mark = new(8f, 0f, -7f);
        private static readonly Shot[] Angles = { new("Side", 75f, 8f, 3.1f, 0.5f), new("Front", 30f, 14f, 2.9f, 0.2f), Shot.GameView };

        private Item _thrown;

        protected override void Script()
        {
            Scene("Catch a wrench", Mark, () => Ready(3.2f), () => Catch(Items.Wrench, "The wrench comes at you: caught"), Angles);
            Scene("Catch a glass", Mark, () => Ready(3.2f), () => Catch(Items.DrinkingGlass, "The glass is caught whole"), Angles);
            Scene("Without throw mode", Mark, () => Ready(3.2f), Hit, Angles);
            Scene("From behind", Mark, () => Ready(-3.2f), FromBehind, Angles);
        }

        private IEnumerator Ready(float thrower)
        {
            yield return SetIntent(IntentType.Help);
            UseRightHand();
            if (_thrown != null)
            {
                ItemLifecycle.ServerDelete(_thrown);
            }

            _thrown = null;
            Entity person = Person(thrower);
            person.transform.rotation = Quaternion.LookRotation(Forward * -Mathf.Sign(thrower));
            Player.Aim = () => Body.transform.position + (Forward * 2f) + (Vector3.up * 1.2f);
        }

        private IEnumerator Catch(string item, string caught)
        {
            Say("Throw mode on (R), with an empty hand");
            yield return Player.Tap(Key.R);
            yield return Hold(1f);
            Say(caught, replay: true);
            Launch(item, 1f);
            yield return Hold(1.6f);
            Say("Catching ends throw mode");
            yield return Hold(1f);
        }

        private IEnumerator Hit()
        {
            yield return Hold(0.4f);
            Say("Without throw mode it hits you", replay: true);
            Launch(Items.Wrench, 1f);
            yield return Hold(2f);
        }

        private IEnumerator FromBehind()
        {
            Say("Throw mode on (R), with an empty hand");
            yield return Player.Tap(Key.R);
            yield return Hold(1f);
            Say("From behind it hits you anyway", replay: true);
            Launch(Items.Wrench, -1f);
            yield return Hold(2f);
            yield return Player.Tap(Key.R);
        }

        /// <summary>Nobody else can throw in a round of one: it is sent off as the server does it, from just before the person.</summary>
        private void Launch(string id, float side)
        {
            Vector3 from = Body.transform.position + (Forward * (2.6f * side)) + (Vector3.up * 1.5f);
            Vector3 chest = Body.transform.position + (Vector3.up * 1.25f);
            _thrown = SubSystems.Get<ItemSubSystem>().SpawnItemAtRest(id, from);
            _thrown.transform.SetPositionAndRotation(from, ItemPlacement.WorldRotation(_thrown, ItemPlacement.YawOf(Forward * -side)));
            _thrown.ServerLaunch(ThrowRules.LaunchVelocity(from, chest, Physics.gravity, 0.35f), Vector3.Cross(Vector3.up, Forward * -side) * 6f, continuous: true);
            ThrownItem.ServerBegin(_thrown, null, null);
        }
    }
}
#endif
