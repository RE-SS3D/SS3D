#if UNITY_EDITOR
using System;
using System.Collections;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Systems.Comms;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Furniture;
using SS3D.Systems.Furniture.LockerHiding;
using SS3D.Systems.Interactions;
using SS3D.Systems.Tile;
using SS3D.Tests.Recording;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Tests.Recordings
{
    /// <summary>People in lockers (inventory-storage.md §8): standing in an open one, being shut in, being put and shoved in, being found, breaking out of a locked one, and being heard through the door.</summary>
    public sealed class LockerHidingRecording : Recording.Recording
    {
        // RuntimeStation's Crew Quarters: open floor from x 5 to 15 and z -12 to -2, with a drain and vents in its middle, where nothing
        // else can be placed. The locker faces the body.
        private static readonly Vector3 LockerTile = new(11f, 0f, -9f);
        private static readonly Vector3 AtTheDoor = new(10f, 0f, -9f);
        private static readonly Vector3 AStepBack = new(9.3f, 0f, -9f);

        // The room is deeper than the game's view is wide, so what is heard from afar stands at its far end.
        private static readonly Vector3 FarEnd = new(11f, 0f, -3.8f);
        private static readonly Vector3 AcrossTheRoom = new(11f, 0f, -9.2f);
        private static readonly Vector3 CloseBy = new(11f, 0f, -7.4f);

        /// <summary>Two minutes in the game.</summary>
        private const float ShortBreakOut = 4f;

        private static readonly Shot[] Angles =
        {
            new("Side", 100f, 12f, 3.4f, -0.5f), new("Over the shoulder", -140f, 20f, 3.6f, -0.4f), Shot.GameView,
        };

        /// <summary>For the scenes about who stands in the open locker: into it, clear of its door.</summary>
        private static readonly Shot[] IntoIt =
        {
            new("Into the locker", 150f, 14f, 3f, -0.2f), new("Over the shoulder", -140f, 20f, 3.6f, -0.4f), Shot.GameView,
        };

        private Locker _locker;
        private Entity _person;

        protected override Transform Subject => _locker != null ? _locker.transform : Body.transform;

        protected override void Script()
        {
            Scene("Hide in a locker", AtTheDoor, () => Ready(AtTheDoor), Hide, IntoIt);
            Scene("Shut someone in", AtTheDoor, SomebodyStandingInIt, ShutThemIn, IntoIt);
            Scene("Get shut in", AtTheDoor, () => Ready(AtTheDoor), GetShutIn, IntoIt);
            Scene("Put someone in a locker", AtTheDoor, Dragging, PutIn, Angles);
            Scene("Put in someone out cold", AtTheDoor, DraggingOutCold, PutInLimp, Angles);
            Scene("Shove someone into a locker", AStepBack, () => Ready(AStepBack, () => _person = Person(1.05f)), ShoveIn, Angles);
            Scene("Find someone in a locker", AStepBack, SomebodyInside, FindThem, Angles);
            Scene("Force the door", AtTheDoor, () => LockedIn(true), Shake, Angles);
            Scene("Locked in", AtTheDoor, () => LockedIn(true), BreakOut, Angles);
            Scene("Shoved along inside", AtTheDoor, () => LockedIn(false), GoAlong, Angles);
            Scene("A voice from a locker", AcrossTheRoom, () => SomebodyTalkative(AcrossTheRoom), HearThem, Angles);
            Scene("The voice from close by", CloseBy, () => SomebodyTalkative(CloseBy), HearThemClearly, Angles);
        }

        /// <summary>The locker stands open, empty and unlocked in its place, with the body on its mark before it.</summary>
        private IEnumerator Ready(Vector3 mark, Action place = null) => Ready(mark, LockerTile, place);

        private IEnumerator Ready(Vector3 mark, Vector3 locker, Action place)
        {
            if (_locker == null)
            {
                TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
                _locker = tiles.Construction.TryPlaceTile((TileObjectSo)tiles.GetAsset("SecurityLocker"), LockerTile, Direction.West, replaceExisting: false)
                    .Instance.GetComponent<Locker>();
                yield return Hold(0.3f);
            }

            _locker.Lockable.Value = true;
            _locker.IsLocked.Value = false;
            _locker.ServerSetOpen(false);
            _locker.ServerSetOpen(true);
            _locker.People.LockedSeconds = ShortBreakOut;
            Quaternion facing = Quaternion.LookRotation(locker - mark);
            _locker.transform.SetPositionAndRotation(new Vector3(locker.x, _locker.transform.position.y, locker.z), facing * Quaternion.Euler(0f, 180f, 0f));
            yield return Hold(0.3f);
            BodyMover.ServerTeleport(Body.gameObject, mark, facing);
            place?.Invoke();
            yield return SetIntent(IntentType.Help);
            yield return Hold(0.8f);
        }

        private IEnumerator Hide()
        {
            Say("Walk into an open locker");
            yield return WalkIn();
            Player.Aim = () => Body.transform.position - (Forward * 2f);
            yield return Hold(0.5f);
            Say("While it's open, everyone sees you in it");
            yield return Hold(1.6f);
            Say("Click it: the door shuts, and you're hidden", replay: true);
            Player.Aim = Leaf;
            yield return Hold(0.2f);
            yield return Player.Click();
            yield return WaitFor(() => StowRegistry.IsHidden(Body.gameObject), "they are in");
            yield return Hold(2f);
            Say("Walk: the door opens, and you walk out");
            Player.Aim = null;
            Player.Move = -Forward;
            yield return WaitFor(() => !StowRegistry.IsStowed(Body.gameObject), "they push it open");
            yield return Hold(0.45f);
            Player.Move = Vector3.zero;
            yield return Hold(1.2f);
        }

        private IEnumerator WalkIn()
        {
            Player.Move = Forward;
            yield return WaitFor(() => Vector3.Distance(Body.transform.position, Inside()) < 0.12f, "they walk in");
            Player.Move = Vector3.zero;
        }

        private IEnumerator SomebodyStandingInIt()
        {
            yield return Ready(AtTheDoor, () => _person = Person(1f - LockerHideRules.Stand.z));
            yield return Hold(0.3f);
        }

        private IEnumerator ShutThemIn()
        {
            Say("Someone is standing in an open locker");
            Player.Aim = Lintel;
            yield return Hold(1f);
            Say("Click it, and they're shut in", replay: true);
            yield return Player.Click();
            yield return WaitFor(() => _locker.People.Holds(_person.gameObject), "they are in");
            yield return Hold(1.8f);
            Say("Open it, and there they are", replay: true);
            Player.Aim = Middle;
            yield return Hold(0.2f);
            yield return Player.Click();
            yield return WaitFor(() => _locker.IsOpen.Value, "it opens");
            yield return Hold(2f);
        }

        /// <summary>Nobody else can click in a round of one: the server shuts the door as their click would.</summary>
        private IEnumerator GetShutIn()
        {
            Say("Step into a locker...");
            yield return WalkIn();
            yield return Hold(0.8f);
            Say("...and someone shuts it on you", replay: true);
            _locker.ServerSetOpen(false);
            yield return Hold(0.6f);
            _locker.ServerPlaySound(LockerAudioTrackIds.LockToggle);
            _locker.ServerSetLocked(true);
            yield return Hold(0.5f);
            Say("If they lock it, you're trapped");
            Player.Move = -Forward;
            yield return Hold(1.2f);
            Player.Move = Vector3.zero;
            yield return Hold(1f);
        }

        private IEnumerator Dragging()
        {
            yield return Ready(AtTheDoor, () => _person = Person(-0.8f));
            _person.GetComponent<BodyDraggable>().ServerSetDrag(true, Body.transform);
            yield return WaitFor(() => _person.GetComponent<BodyDraggable>().Dragged, "they are dragged");
            yield return Hold(0.5f);
        }

        private IEnumerator PutIn()
        {
            Say("Dragging someone, click an open locker: four seconds to put them in");
            Player.Aim = Middle;
            yield return Hold(0.2f);
            yield return Player.Click();
            yield return Hold(3.8f);
            Say("In they go, and the door shuts on them", replay: true);
            yield return WaitFor(() => _locker.People.Holds(_person.gameObject), "they are in", 8f);
            yield return Hold(1.2f);
            Say("They lie down in there for four seconds: time to lock it");
            _locker.ServerPlaySound(LockerAudioTrackIds.LockToggle);
            _locker.ServerSetLocked(true);
            yield return Hold(1.4f);
        }

        private IEnumerator DraggingOutCold()
        {
            yield return Ready(AtTheDoor, () => _person = Person(-0.8f));
            _person.GetComponent<Ragdoll>().ServerKnockdownAtLeast(60f, Body.transform.position);
            yield return Hold(1.2f);
            _person.GetComponent<BodyDraggable>().ServerSetDrag(true, Body.transform);
            yield return WaitFor(() => _person.GetComponent<BodyDraggable>().Dragged, "they are dragged");
            yield return Hold(0.5f);
        }

        private IEnumerator PutInLimp()
        {
            Player.Aim = Middle;
            yield return Hold(0.2f);
            yield return Player.Click();
            yield return Hold(3.8f);
            Say("Someone out cold is lifted in", replay: true);
            yield return WaitFor(() => _locker.People.Holds(_person.gameObject), "they are in", 8f);
            yield return Hold(2f);
        }

        private IEnumerator ShoveIn()
        {
            // The chest: seen from above, the cursor would lie on their head any higher, which offers no shove.
            Player.Aim = () => _person.transform.position + (Vector3.up * 1.05f);
            yield return Hold(0.5f);
            Say("A shove (F) puts them in the open locker", replay: true);
            yield return Player.Tap(Key.F);
            yield return WaitFor(() => _locker.People.Holds(_person.gameObject), "they are in");
            yield return Hold(1.8f);
        }

        private IEnumerator SomebodyInside()
        {
            yield return Ready(AStepBack, () => _person = Person(1.05f));
            _locker.People.ServerTryShutIn(_person.gameObject);
            yield return Hold(1.4f);
            _person.GetComponent<Ragdoll>().ServerKnockdownAtLeast(30f, Body.transform.position);
            yield return Hold(0.6f);
        }

        private IEnumerator FindThem()
        {
            Player.Aim = Middle;
            yield return Hold(0.5f);
            yield return Player.Click();
            yield return Hold(0.3f);
            Say("Open a locker, and a body that was shut in it falls out", replay: true);
            yield return WaitFor(() => _locker.IsOpen.Value, "it opens");
            yield return Hold(2.2f);
        }

        private IEnumerator LockedIn(bool locked)
        {
            yield return Ready(AtTheDoor);
            _locker.People.ServerTryShutIn(Body.gameObject);
            _locker.ServerSetLocked(locked);
            yield return Hold(1.8f);
        }

        private IEnumerator Shake()
        {
            Say("Locked in, C forces the door");
            yield return Player.Tap(Key.C);
            yield return Hold(0.7f);
            Say("Everyone near sees the locker shake and hears it bang, but not who is in it", replay: true);
            yield return Hold(1.9f);
        }

        private IEnumerator BreakOut()
        {
            Say("Locked in: walking doesn't open the door");
            Player.Move = -Forward;
            yield return Hold(0.7f);
            Player.Move = Vector3.zero;
            yield return Hold(0.5f);
            Say("C: force it. Everyone near sees it shake (4 seconds here, 2 minutes in the game)");
            yield return Player.Tap(Key.C);
            yield return Hold(ShortBreakOut - 0.25f);
            Say("The lock breaks for good", replay: true);
            yield return WaitFor(() => _locker.IsOpen.Value, "the door gives way");
            yield return Hold(1.8f);
        }

        /// <summary>Nobody else can shove in a round of one: the locker is sent off as the server does it.</summary>
        private IEnumerator GoAlong()
        {
            yield return Hold(0.6f);
            Say("Someone shoves the locker: you go along, and see only a little", replay: true);
            _locker.GetComponent<Draggable>().ServerPushSlide(Vector3.forward * 5f, 3f, 5f);
            yield return Hold(1.8f);
            Say("Out where it stopped");
            Player.Move = -Forward;
            yield return WaitFor(() => !StowRegistry.IsStowed(Body.gameObject), "they come out");
            yield return Hold(0.45f);
            Player.Move = Vector3.zero;
            yield return Hold(1f);
        }

        private IEnumerator SomebodyTalkative(Vector3 listener)
        {
            yield return Ready(listener, FarEnd, () => _person = Person(1f));
            _locker.People.ServerTryShutIn(_person.gameObject);
            yield return Hold(1.8f);
        }

        private IEnumerator HearThem()
        {
            Say("Someone in the locker talks, over 5 m away: garbled by the door", replay: true);
            Talk("Don't open it, I'm hiding in here.");
            yield return Hold(2.4f);
            Player.Move = Vector3.forward;
            yield return WaitFor(() => Body.transform.position.z > FarEnd.z - 3.8f, "they walk up");
            Player.Move = Vector3.zero;
            yield return Hold(0.4f);
            Say("Closer than 5 m you make out the words", replay: true);
            Talk("Is the captain gone yet?");
            yield return Hold(2.6f);
        }

        private IEnumerator HearThemClearly()
        {
            Say("Closer than 5 m you make out the words", replay: true);
            Talk("Is the captain gone yet?");
            yield return Hold(2.4f);
        }

        private void Talk(string line) =>
            SubSystems.Get<CommsSubSystem>().HandleSpeakRequest(_person.GetComponent<LocalSpeechEmitter>(), line, SpeechMode.Speak);

        private Vector3 Middle() => _locker.transform.position + (Vector3.up * 1f) - (Forward * 0.25f);

        private Vector3 Inside() => _locker.transform.TransformPoint(LockerHideRules.Stand);

        /// <summary>The strip over the door: from no angle does anybody stand before it.</summary>
        private Vector3 Lintel() => _locker.transform.TransformPoint(new Vector3(0f, 1.66f, 0.29f));

        /// <summary>The middle of the door, wherever it has swung to: someone standing in the locker covers the rest.</summary>
        private Vector3 Leaf() => _locker.transform.Find("Door").GetComponent<Renderer>().bounds.center;
    }
}
#endif
