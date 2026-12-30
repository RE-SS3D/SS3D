#if UNITY_EDITOR
using System;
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
    /// <summary>Thrown items landing on people (combat.md §3): light and heavy ones, a glass, a miss, and being hit yourself.</summary>
    public sealed class ThrownHitRecording : Recording.Recording
    {
        // RuntimeStation's Crew Quarters: open floor from x 5 to 15 and z -12 to -2.
        private static readonly Vector3 OpenFloor = new(7f, 0f, -7f);

        // Near enough that the game view shows the thrower and whoever is hit.
        private const float Away = 2.1f;

        private Entity _person;
        private Item _thrown;
        private Light _lamp;

        protected override void Script()
        {
            Scene("Wrench thrown at someone", OpenFloor, () => Ready(Items.Wrench), () => Throw("The wrench hits them", Chest), OnThem);
            Scene("Toolbox thrown at someone", OpenFloor, () => Ready(Items.ToolboxBlue),
                () => Throw("The toolbox makes them stumble", Chest), OnThem);
            Scene("Glass thrown at someone", OpenFloor, () => Ready(Items.DrinkingGlass), () => Throw("The glass breaks on them", Chest), OnThem);
            Scene("Wrench thrown past someone", OpenFloor, () => Ready(Items.Wrench),
                () => Throw("A miss flies past", () => Chest() + (Vector3.back * 1.1f) + (Vector3.down * 1.2f)), OnThem);
            Scene("A toolbox hits you", OpenFloor, ReadyToBeHit, HitMe);
        }

        /// <summary>The camera on whoever is hit.</summary>
        private static readonly Shot[] OnThem =
        {
            new("Side", 90f, 8f, 2.8f, Away - 0.4f), new("Behind the thrower", -145f, 22f, 3.2f, Away * 0.6f), Shot.GameView,
        };

        private IEnumerator Ready(string item)
        {
            yield return SetIntent(IntentType.Help);
            ClearThrown();
            _person = Person(Away);
            _thrown = Give(item);
            Light(_person.transform.position);
        }

        private IEnumerator ReadyToBeHit()
        {
            yield return SetIntent(IntentType.Help);
            ClearThrown();
            Light(Body.transform.position);
        }

        /// <summary>What the take before threw lies too far from the mark for the studio to clear.</summary>
        private void ClearThrown()
        {
            if (_thrown != null)
            {
                ItemLifecycle.ServerDelete(_thrown);
            }

            _thrown = null;
        }

        /// <summary>The studio's own light is over the thrower.</summary>
        private void Light(Vector3 feet)
        {
            if (_lamp == null)
            {
                _lamp = new GameObject("Studio light on whoever is hit").AddComponent<Light>();
                _lamp.type = LightType.Point;
                _lamp.range = 6f;
                _lamp.intensity = 4f;
            }

            _lamp.transform.position = feet + new Vector3(-0.6f, 2.6f, -1.2f);
        }

        private IEnumerator Throw(string text, Func<Vector3> target)
        {
            Player.Aim = target;
            yield return Hold(0.3f);
            Say("Readies the throw");
            yield return Player.Tap(Key.R);
            yield return Hold(0.8f);
            yield return Player.Click();
            yield return Hold(0.2f);
            Say(text, replay: true);
            yield return Hold(2.2f);
        }

        /// <summary>Nobody else can throw in a round of one: the toolbox is sent off as the server does it.</summary>
        private IEnumerator HitMe()
        {
            yield return Hold(0.5f);
            Say("A toolbox flies at you", replay: true);
            Vector3 from = Body.transform.position + (Forward * 2.6f) + (Vector3.up * 1.5f);
            Vector3 chest = Body.transform.position + (Vector3.up * 1.25f);
            Item toolbox = _thrown = SubSystems.Get<ItemSubSystem>().SpawnItemAtRest(Items.ToolboxBlue, from);
            // Turned along its way, as out of a hand: its pivot is at one side of it.
            toolbox.transform.SetPositionAndRotation(from, ItemPlacement.WorldRotation(toolbox, ItemPlacement.YawOf(-Forward)));
            toolbox.ServerLaunch(ThrowRules.LaunchVelocity(from, chest, Physics.gravity, 0.35f), Vector3.Cross(Vector3.up, -Forward) * 6f, continuous: true);
            ThrownItem.ServerBegin(toolbox, null, null);
            yield return Hold(2.2f);
        }

        private Vector3 Chest() => _person.transform.position + (Vector3.up * 1.25f);
    }
}
#endif
