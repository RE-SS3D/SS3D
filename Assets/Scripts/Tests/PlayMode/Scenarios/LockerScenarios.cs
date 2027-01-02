using System.Collections;
using System.Collections.Generic;
using System.Linq;
using FishNet.Object;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Entities.Shoving;
using SS3D.Systems.Furniture;
using SS3D.Systems.Furniture.LockerHiding;
using SS3D.Systems.Health;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Items.Generic;
using SS3D.Systems.Inventory.Restraints;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: nothing comes out of a shut locker; an open one shows its items in a heap, all at once even when packed, what a hand puts
    // in drops onto it and what it clicks comes out; a body walking into the open door shuts it and the items go out of sight; dragged
    // open it loses its items to the map, dragged shut it keeps them; what a packed one shows smaller falls out small and ends up at its
    // own size, on the floor or in a hand · Not cheaper because: the container's replicated callbacks, the interaction's server path,
    // the body against the swinging door and the drag's furniture move only meet on spawned, networked objects
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Drag)]
    public class LockerScenarios : ScenarioFixture
    {
        private static readonly Vector3 LockerCell = new(1f, 0f, -2f);

        private Locker _locker;
        private LockerDoor _door;
        private LockerContents _contents;
        private AttachedContainer _storage;

        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        private Vector3 Front => _locker.transform.forward;

        [UnityTest]
        public IEnumerator Toolbox_SecondViewClickClosesPanelAndLid()
        {
            Item toolbox = SubSystems.Get<ItemSubSystem>().SpawnItemAtRest(Items.ToolboxBlue, Body.transform.position + Vector3.back, 0f);
            yield return WaitFor(() => toolbox.NetworkObject.IsClientInitialized, "the toolbox spawns");
            AttachedContainer storage = toolbox.GetComponentInChildren<AttachedContainer>();
            ContainerViewer viewer = Body.GetComponent<ContainerViewer>();
            string view = "View:" + storage.ContainerName;

            Assert.IsNull(Run(toolbox.gameObject, view));
            yield return WaitFor(() => viewer.HasContainer(storage), "the first click opens the toolbox panel");
            Assert.IsTrue(storage.ContainerInteractive.IsOpen());

            Assert.IsNull(Run(toolbox.gameObject, view));
            yield return WaitFor(() => !viewer.HasContainer(storage), "the second click closes the toolbox panel");
            Assert.IsFalse(storage.ContainerInteractive.IsOpen());
        }

        [UnityTest]
        public IEnumerator ArmoryLocker_StartsLocked_AndRequiresArmoryAccess()
        {
            yield return PlaceLockerVariant("LockerArmory");
            Assert.IsTrue(_locker.IsLocked.Value, "The armory locker starts locked");

            HumanInventory inventory = Body.GetComponent<HumanInventory>();
            while (AccessCredentialResolver.TryResolveBoundRecord(inventory, out _, out IDCard jobCard))
            {
                jobCard.Delete();
            }

            IDCard card = InHand(Items.IDCard).GetComponent<IDCard>();
            IdAccessSubSystem access = SubSystems.Get<IdAccessSubSystem>();
            CrewRecord record = access.CreateCrewRecord("Scenario", "Officer", Department.Security, new AccessMask(AccessLevel.Security));
            access.BindIdCard(card, record.Id);
            Assert.IsNotNull(Run(_locker.gameObject, "UnlockLockerInteraction"), "Security access alone cannot unlock the armory");
            Assert.IsTrue(_locker.IsLocked.Value);

            yield return Console.Expect("accessgrant me Armory", "Granted");
            Assert.IsNull(Run(_locker.gameObject, "UnlockLockerInteraction"), "An Armory credential can unlock it");
            yield return WaitFor(() => !_locker.IsLocked.Value, "the lock releases");
            yield return Open();
        }

        [UnityTest]
        public IEnumerator OpenLocker_PilesUpWhatIsPutIn_AndAClickTakesItOut()
        {
            yield return PlaceLocker(Items.Medkit, Items.BikeHorn);
            Item medkit = _storage.Items.First();
            Assert.IsFalse(Shows(medkit), "Behind a shut door nothing shows");
            Assert.IsNotNull(Run(medkit.gameObject, "PickupInteraction"), "and nothing can be picked up");
            yield return Hold(0.5f);
            Assert.IsTrue(_storage.Items.Contains(medkit), "It is still stored");

            yield return Open();
            Assert.AreEqual(2, _contents.ShownCount, "Open, it shows both items");
            Assert.IsTrue(_storage.Items.All(Shows), "Both can be seen");

            Item crowbar = InHand(Items.Crowbar);
            Assert.IsNull(Run(_locker.gameObject, "Store:Storage"), "The hand puts its item in the locker");
            yield return WaitFor(() => _contents.ShownCount == 3, "the item joins the heap");
            yield return WaitFor(() => !_contents.IsMoving, "the heap comes to rest", 10f);
            AssertHeap(3);

            EmptyHands(Body);
            Hand hand = Body.GetComponent<Hands>().SelectedHand;
            Assert.IsNull(Run(medkit.gameObject, "PickupInteraction"), "A click on an item in the heap picks it up");
            yield return WaitFor(() => hand.ItemInHand == medkit, "the item is in the hand");
            Assert.IsTrue(Shows(medkit), "It shows in the hand");
            Assert.That(medkit.transform.lossyScale.x, Is.EqualTo(1f).Within(0.02f), "at its own size");
            yield return WaitFor(() => !_contents.IsMoving, "the rest slumps and comes to rest", 10f);
            AssertHeap(2);

            Assert.IsNull(Run(crowbar.gameObject, "Store:Storage"), "With something in hand, a click on the heap puts it in");
            yield return WaitFor(() => _contents.ShownCount == 3, "the item is back in the heap");
        }

        [UnityTest]
        public IEnumerator PackedLocker_ShowsItsWholeHeapAtOnce_EvenWhenItTakesAFewFrames()
        {
            yield return PlaceLocker(Enumerable.Repeat(new[] { Items.Medkit, Items.BikeHorn, Items.Crowbar, Items.Medkit }, 4)
                .SelectMany(items => items).ToArray());
            Assert.AreEqual(16, _storage.ItemCount, "The locker is full");
            Assert.IsNull(Run(_locker.gameObject, "LockerDoorInteraction"), "A click opens the locker");
            yield return WaitFor(() => _locker.IsOpen.Value, "the locker opens");

            // Shut and opened again before the heap is there: the door waits for it this time too.
            _locker.ServerSetOpen(false);
            _locker.ServerSetOpen(true);
            int frames = 0;
            while (_contents.ShownCount == 0 && frames < 120)
            {
                Assert.IsTrue(_contents.IsMoving, "The heap is on its way");
                Assert.IsFalse(_storage.Items.Any(Shows), "Until it is there, nothing shows");
                if (frames < 15)
                {
                    Assert.AreEqual(0f, _door.Angle, "and the door waits for it, so nothing pops in behind it");
                }

                frames++;
                yield return null;
            }

            Assert.AreEqual(16, _contents.ShownCount, "Then all of it does");
            yield return WaitFor(() => !_contents.IsMoving, "the heap comes to rest", 10f);
            AssertHeap(16);

            // As in SS13, what no longer fits goes down before it and the door stays open: a click on its body or on its heap,
            // and one from behind, where the locker is in the way.
            GameObject onHeap = _storage.Items.First().gameObject;
            foreach ((GameObject clicked, bool behind) in new[] { (_locker.gameObject, false), (onHeap, false), (_locker.gameObject, true) })
            {
                if (behind)
                {
                    Teleport(Body, OnDeck(_locker.transform.position - (Front * 0.8f)));
                    Body.transform.rotation = Quaternion.LookRotation(Front);
                    yield return Hold(0.2f);
                }

                Item extra = InHand(Items.Medkit);
                Assert.AreEqual(nameof(PutDownByLockerInteraction),
                    Body.GetComponent<InteractionController>().ClickForTesting(clicked, clicked.transform.position), "A click puts the item down");
                Assert.IsNull(Run(clicked, nameof(PutDownByLockerInteraction)));
                yield return WaitFor(() => !extra.IsInContainer(), "the item leaves the hand");
                yield return Hold(1f);
                Assert.IsTrue(_locker.IsOpen.Value, "The locker stays open");
                Assert.AreEqual(16, _storage.ItemCount, "with what it had");
                Assert.Less(Vector3.Distance(OnDeck(extra.transform.position), OnDeck(_locker.transform.position + (Front * 0.5f))), 0.8f,
                    "and the item lies before it");
                Assert.Greater(Vector3.Dot(extra.transform.position - _locker.transform.position, Front), 0.25f, "not behind or beside it");
                extra.Delete();
            }

            StandInFront(0.8f);

            // Out and back in at once, and shut while the heap may still be worked out.
            _locker.ServerSetOpen(false);
            yield return WaitFor(() => _door.IsShut, "the door shuts");
            Item first = _storage.Items.First();
            _locker.ServerSetOpen(true);
            ItemLifecycle.ServerReleaseInPlace(first);
            yield return WaitFor(() => _contents.ShownCount == 15, "the heap shows without the item just taken");
            Assert.IsTrue(Shows(first), "which shows outside");
            _locker.ServerSetOpen(false);
            yield return WaitFor(() => _door.IsShut, "the door shuts again");
            Assert.IsFalse(_storage.Items.Any(Shows), "Shut, nothing shows");
            first.Delete();
        }

        // Guards: an open locker is walked into at the front only, and whoever stands in it is in plain view; shutting it takes them and a
        // loose item in, out of sight, but not the one before it; they go where the locker goes, can't push a locked door open and break its
        // lock instead, and still stand in it then; one shoved in goes down in there and falls out · Not cheaper because: the synced
        // occupants, the stow, the way in while the door waits, the resist key's timed step and the movement step's position only meet on spawned bodies and lockers
        [UnityTest]
        public IEnumerator SomebodyInAnOpenLocker_IsShutIn_GoesWithIt_AndBreaksOutOnceLockedIn()
        {
            yield return PlaceLockerVariant("SecurityLocker");
            _locker.ServerSetLocked(false);
            yield return Open();
            Vector3 stand = OnDeck(_locker.transform.TransformPoint(LockerHideRules.Stand));
            Vector3 right = _locker.transform.right;
            StandInFront(0.7f);
            yield return Hold(0.1f);
            Assert.IsTrue(CanWalk(stand + Front, stand), "There is a way in at the front");
            Assert.IsFalse(CanWalk(stand + right, stand) || CanWalk(stand - right, stand) || CanWalk(stand - Front, stand), "and none through the sides or the back");
            _locker.ServerSetOpen(false);
            yield return Hold(0.6f);
            Assert.IsFalse(StowRegistry.IsStowed(Body.gameObject), "Shut from before it, it takes in nobody");
            Assert.IsFalse(CanWalk(stand + Front, stand), "and is solid again");
            yield return Open();

            Teleport(Body, stand);
            Item loose = SubSystems.Get<ItemSubSystem>().SpawnItemAtRest(Items.Crowbar, stand, _locker.transform.eulerAngles.y);
            yield return Hold(0.5f);
            Assert.Less(Flat(Body.transform.position - stand), 0.1f, "A body can stand in it");
            Assert.IsTrue(!StowRegistry.IsStowed(Body.gameObject) && IsDrawn(Body), "where everyone sees it");
            yield return WaitFor(() => Body.TryGetComponent(out LockerArms arms) && arms.Weight >= 1f, "with its arms drawn in");
            Assert.IsNull(Run(_locker.gameObject, "LockerDoorInteraction"), "It can pull the door shut on itself");
            for (float until = Time.time + 2f; _locker.IsOpen.Value && Time.time < until;)
            {
                Assert.AreEqual(0f, Body.GetComponent<ProceduralGameBody>().Procedural.ActionWeight, "with no reach for it, which would go through the side");
                yield return null;
            }

            Assert.IsTrue(StowRegistry.IsHidden(Body.gameObject), "Whoever shuts it shuts the body in");
            Assert.IsTrue(_storage.Items.Contains(loose), "and what lies in it");
            yield return SeeGoIn(Body);
            AssertArmsFit(Body);
            Assert.Greater(Vector3.Dot(Body.transform.forward, Front), 0.95f, "It turned round to the door");
            yield return WaitFor(() => _door.IsShut, "the door falls on its frame");
            yield return null;
            yield return null;
            Assert.IsFalse(IsDrawn(Body), "and gone once it has shut");
            Assert.IsTrue(Body.GetComponent<BodyDraggable>().OutOfReach, "Nobody reaches it in there");

            _locker.transform.position += Front * 0.7f;
            yield return WaitFor(() => Mathf.Abs(Ahead(Body) - LockerHideRules.Stand.z) < 0.05f, "the body goes where the locker goes");

            _locker.ServerSetLocked(true);
            Assert.IsTrue(StowRegistry.TryGet(Body.gameObject, out IBodyStow stow));
            stow.OwnerInput(true, false, 0.1f);
            yield return Hold(0.3f);
            Assert.IsTrue(StowRegistry.IsHidden(Body.gameObject), "Moving doesn't open a locked door");

            // Somebody stands at the door as it opens: that is no reason to put the body out.
            Entity other = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(OnDeck(_locker.transform.position + (Front * 0.6f)),
                Quaternion.LookRotation(-Front));
            _locker.People.LockedSeconds = 1f;
            Assert.IsTrue(Body.GetComponent<BodyRestraint>().RequestResist(), "The resist key goes at the door");
            yield return WaitFor(() => _locker.IsOpen.Value, "the door gives way", 4f);
            Assert.AreEqual(1f, Body.GetComponent<LockerArms>().Weight, "The arms are still drawn in as it does");
            Assert.IsFalse(_locker.IsLocked.Value || _locker.Lockable.Value, "The lock is broken for good");
            yield return WaitFor(() => !StowRegistry.IsStowed(Body.gameObject), "nothing holds the body");
            yield return Hold(0.3f);
            Assert.IsTrue(Ahead(Body) < 0.2f && IsDrawn(Body), "It still stands in the open locker, in sight");

            Teleport(other, OnDeck(_locker.transform.position + (Front * 0.65f)));
            Teleport(Body, OnDeck(_locker.transform.position + (Front * 1.5f)));
            yield return Hold(0.3f);
            new BodyShove(other.GetComponent<BodyDraggable>()).ServerShove(Body.transform, -Front);
            yield return WaitFor(() => _locker.People.Holds(other.gameObject), "a shove puts someone in");
            Assert.IsFalse(_locker.IsOpen.Value);
            yield return SeeGoIn(other);
            yield return WaitFor(() => other.GetComponent<Ragdoll>().IsKnockedDown, "They go down in there");
            Assert.IsTrue(_door.IsShut && !IsDrawn(other), "once nobody sees it");
            yield return Hold(0.3f);
            _locker.ServerSetOpen(true);
            yield return WaitFor(() => !StowRegistry.IsStowed(other.gameObject) && Ahead(other) > 0.4f, "whoever opens it finds them: they fall out");

            // Still down, they are put back in: tipped upright on the way, as they don't fit in it lying.
            yield return Hold(0.6f);
            Ragdoll limp = other.GetComponent<Ragdoll>();
            limp.ServerKnockdownAtLeast(20f, _locker.transform.position);
            Assert.IsTrue(_locker.People.ServerTryShutIn(other.gameObject));
            yield return SeeGoIn(other);
            Animator bones = other.GetComponent<Animator>();
            Vector3 spine = bones.GetBoneTransform(HumanBodyBones.Head).position - bones.GetBoneTransform(HumanBodyBones.Hips).position;
            Assert.Greater(Vector3.Dot(spine.normalized, Vector3.up), 0.9f, "Upright");
            AssertArmsFit(other);
            yield return WaitFor(() => _door.IsShut, "the door falls on its frame");
            _locker.ServerSetOpen(true);
            yield return WaitFor(() => !StowRegistry.IsStowed(other.gameObject) && Ahead(other) > 0.4f, "and out they fall again");
        }

        // Guards: someone Downed is tipped upright on the way in and falls out before the locker, though they are awake and no longer
        // knocked down; whoever is shut in lets go of the one they dragged; what they do in there names them to nobody outside · Not
        // cheaper because: health's Downed, the stow, the rope and the server's lines only meet on spawned bodies
        [UnityTest]
        public IEnumerator SomeoneDowned_FallsOutBeforeIt_AndWhoeverIsShutInDragsAndTellsNothing()
        {
            yield return PlaceLocker();
            yield return Open();
            Entity other = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(OnDeck(_locker.transform.position + (Front * 0.9f)),
                Quaternion.LookRotation(-Front));
            Ragdoll ragdoll = other.GetComponent<Ragdoll>();
            HumanHealthController health = other.GetComponentInChildren<HumanHealthController>();
            BodyDraggable draggable = other.GetComponent<BodyDraggable>();
            // Bare, as clothes take some of it.
            yield return Hold(0.5f);
            foreach (Item worn in other.GetComponent<HumanInventory>().Containers
                .Where(container => container.ContainerType == ContainerType.Jumpsuit).SelectMany(container => container.Items).ToList())
            {
                worn.Delete();
            }

            // Shock builds over a few seconds, so all at once: more rounds while it does would leave them Critical.
            yield return Hold(0.3f);
            for (int round = 0; round < 7; round++)
            {
                RangedHitEffects.ServerApplyLivingHit(RangedWeaponProfile.M4, health, round % 2 == 0 ? BodyZone.Chest : BodyZone.Groin);
            }

            yield return WaitFor(() => health.Snapshot.State == HealthState.Downed, "they are Downed", 6f);
            yield return WaitFor(() => ragdoll.IsDowned && !ragdoll.IsFallingDowned, "and lie there", 12f);
            Assert.IsTrue(_locker.People.ServerTryShutIn(other.gameObject), "They are put in");
            Assert.IsTrue(ragdoll.IsKnockedDown, "limp, so that they can be tipped upright");
            yield return SeeGoIn(other);
            Animator bones = other.GetComponent<Animator>();
            Vector3 spine = bones.GetBoneTransform(HumanBodyBones.Head).position - bones.GetBoneTransform(HumanBodyBones.Hips).position;
            Assert.Greater(Vector3.Dot(spine.normalized, Vector3.up), 0.9f, "Upright");
            yield return WaitFor(() => _door.IsShut, "the door falls on its frame");
            yield return WaitFor(() => ragdoll.IsDowned && !ragdoll.IsFallingDowned, "they come round in there", 6f);
            _locker.ServerSetOpen(true);
            yield return WaitFor(() => !StowRegistry.IsStowed(other.gameObject) && Ahead(other) > 0.4f, "whoever opens it finds them before it");
            yield return Hold(0.5f);
            Assert.Greater(Ahead(other), 0.4f, "and there they stay");

            Assert.IsNull(Run(other.gameObject, "DragInteraction"), "The player drags them");
            yield return WaitFor(() => draggable.Dragged, "the drag starts");
            Assert.IsTrue(_locker.People.ServerTryShutIn(Body.gameObject), "and is shut in");
            yield return WaitFor(() => !draggable.Dragged, "nobody unseen drags anyone", 1f);

            // The player is outside now, and hears of whoever is in there only by name.
            _locker.ServerSetOpen(true);
            yield return Hold(0.3f);
            StandInFront(1f);
            ActionMessageSubSystem messages = SubSystems.Get<ActionMessageSubSystem>();
            int lines = 0;
            void Count(ActionLine line) => lines++;
            messages.ClientLineReceived += Count;
            try
            {
                NetworkObject actor = other.NetworkObject;
                Assert.IsTrue(_locker.People.ServerTryShutIn(other.gameObject));
                messages.Narrate(StruggleInteraction.Trying, actor, actor, null, ActionVisibility.Public);
                yield return Hold(0.5f);
                Assert.AreEqual(0, lines, "Nobody outside reads who works at their cuffs in there");
                _locker.ServerSetOpen(true);
                yield return Hold(0.3f);
                Teleport(other, OnDeck(_locker.transform.position + (Front * 1.4f)));
                Body.transform.rotation = Quaternion.LookRotation(Front);
                yield return Hold(0.3f);
                messages.Narrate(StruggleInteraction.Trying, actor, actor, null, ActionVisibility.Public);
                yield return WaitFor(() => lines == 1, "and in the open they do");
            }
            finally
            {
                messages.ClientLineReceived -= Count;
            }
        }

        [UnityTest]
        public IEnumerator ASkeleton_IsShutInLikeACorpse_AndSomeoneDustedInThere_LeavesAsh()
        {
            yield return PlaceLocker();
            yield return Open();
            EntitySubSystem entities = SubSystems.Get<EntitySubSystem>();
            Entity first = entities.ServerSpawnCombatDummy(OnDeck(_locker.transform.position), Quaternion.LookRotation(Front));
            yield return Hold(0.5f);
            Assert.IsTrue(first.TryServerDust(out string refusal), refusal);
            HumanSkeleton skeleton = Object.FindObjectsByType<HumanSkeleton>(FindObjectsSortMode.None).Single();
            yield return WaitFor(() => !skeleton.IsStanding, "it drops in the open locker", 3f);
            yield return Hold(1.5f);
            _locker.ServerSetOpen(false);
            yield return WaitFor(() => _door.IsShut && StowRegistry.IsHidden(skeleton.gameObject), "the door shuts on it", 5f);
            _locker.ServerSetOpen(true);
            yield return WaitFor(() => !StowRegistry.IsStowed(skeleton.gameObject), "whoever opens it finds it");

            Entity second = entities.ServerSpawnCombatDummy(OnDeck(_locker.transform.position + (Front * 0.9f)), Quaternion.LookRotation(-Front));
            yield return Hold(0.5f);
            ActionMessageSubSystem messages = SubSystems.Get<ActionMessageSubSystem>();
            string told = null;
            void Read(ActionLine line) => told = line.Text;
            messages.ClientLineReceived += Read;
            messages.Narrate(ActionMessageKeys.LockerPut, second.NetworkObject, skeleton.NetworkObject, _locker.NetworkObject, ActionVisibility.Public);
            yield return Hold(0.3f);
            messages.ClientLineReceived -= Read;
            StringAssert.Contains(" puts the human skeleton into the ", told, "The feed names it as a thing, not as a person");
            skeleton.NetworkObject.Despawn();
            Assert.IsTrue(_locker.People.ServerTryShutIn(second.gameObject), "Someone else is put in");
            yield return WaitFor(() => StowRegistry.IsHidden(second.gameObject), "out of sight", 5f);
            int ashBefore = Ash();
            Assert.IsTrue(second.TryServerDust(out refusal), refusal);
            yield return Hold(0.5f);
            Assert.IsEmpty(Object.FindObjectsByType<HumanSkeleton>(FindObjectsSortMode.None), "No skeleton stands through the locker");
            Assert.AreEqual(ashBefore + 1, Ash(), "Only ash is left");

            static int Ash() => Object.FindObjectsByType<Item>(FindObjectsSortMode.None).Count(item => item.name.StartsWith("AshPile"));
        }

        [UnityTest]
        public IEnumerator WalkingIntoTheOpenDoor_ShutsIt()
        {
            yield return PlaceLocker(Items.Medkit);
            yield return Open();
            yield return Hold(1f);
            Assert.That(_door.Angle, Is.EqualTo(LockerDoorRules.OpenAngle).Within(8f), "The door stands open");

            // From beyond the door's outside, around and across the front.
            Vector3 hinge = _locker.transform.TransformPoint(new Vector3(0.256f, 0f, 0.251f));
            Vector3 right = _locker.transform.right;
            Teleport(Body, OnDeck(hinge + (right * 0.75f) + (Front * 0.2f)));
            yield return Hold(0.2f);
            Assert.IsTrue(_locker.IsOpen.Value, "Standing beside the door leaves it be");
            yield return WalkTo(hinge + (right * 0.45f) + (Front * 0.55f));
            yield return WalkTo(hinge - (right * 0.4f) + (Front * 0.6f));
            yield return WaitFor(() => !_locker.IsOpen.Value, "the body pushes the door shut");
            yield return WaitFor(() => _door.IsShut, "the door falls on its frame");
            Assert.AreEqual(0, _contents.ShownCount, "Shut, the heap is gone");
            Assert.IsFalse(_storage.Items.Any(Shows), "and nothing inside shows");
            Assert.AreEqual(1, _storage.ItemCount, "but it is still stored");
        }

        // Guards: a dedicated server's locker finds people too: the list a client keeps of the bodies it sees is empty there, so whoever
        // isn't on it is still shut in and still pushes the door shut · Not cheaper because: the synced door, the stow and the server's
        // own list of bodies only meet on spawned bodies and lockers
        [UnityTest]
        public IEnumerator SomeoneNotOnTheClientsList_IsShutInToo_AndPushesTheDoorShut()
        {
            yield return PlaceLocker();
            yield return Open();
            Vector3 right = _locker.transform.right;
            Teleport(Body, OnDeck(_locker.transform.position + (Front * 2f) - right));
            Entity other = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(OnDeck(_locker.transform.TransformPoint(LockerHideRules.Stand)),
                Quaternion.LookRotation(Front));
            yield return Hold(0.5f);
            SceneRegistry<Entity>.Unregister(other);
            _locker.ServerSetOpen(false);
            Assert.IsTrue(_locker.People.Holds(other.gameObject), "The shutting door takes in whoever stands in it");
            yield return WaitFor(() => _door.IsShut, "the door falls on its frame");

            _locker.ServerSetOpen(true);
            yield return WaitFor(() => !StowRegistry.IsStowed(other.gameObject), "opening it lets them go");
            Vector3 hinge = _locker.transform.TransformPoint(new Vector3(0.256f, 0f, 0.251f));
            Teleport(other, OnDeck(hinge + (Front * 1.4f)));
            yield return Hold(1f);
            Teleport(other, OnDeck(hinge + (right * 0.75f) + (Front * 0.2f)));
            yield return Hold(0.2f);
            Assert.IsTrue(_locker.IsOpen.Value, "Standing beside the door leaves it be");
            yield return WalkTo(hinge + (right * 0.45f) + (Front * 0.55f), who: other);
            yield return WalkTo(hinge - (right * 0.4f) + (Front * 0.6f), who: other);
            yield return WaitFor(() => !_locker.IsOpen.Value, "and walking into it they push it shut");
        }

        [UnityTest]
        public IEnumerator DraggedShut_KeepsItsItems_DraggedOpen_LosesThem()
        {
            ChangesRoom = true;
            yield return PlaceLocker(Items.Medkit, Items.BikeHorn, Items.Crowbar);
            List<Item> items = _storage.Items.ToList();

            StandInFront(1f);
            yield return Hold(0.3f);
            Assert.IsNull(Run(_locker.gameObject, "DragInteraction"), "An empty hand drags the locker");
            yield return WalkTo(Body.transform.position + (Vector3.left * 1.5f));
            Assert.AreEqual(3, _storage.ItemCount, "Dragged shut, it keeps everything");
            Body.GetComponent<HumanoidLivingController>().CmdReleaseDrag();
            yield return Hold(0.3f);

            yield return Open();
            yield return Hold(0.6f);
            Assert.AreEqual(3, _storage.ItemCount, "Standing open, it keeps everything");
            Assert.IsNull(Run(_locker.gameObject, "DragInteraction"), "The open locker can be dragged");
            yield return WalkTo(Body.transform.position + (Front * 2f));
            yield return WaitFor(() => _storage.ItemCount == 0, "dragged open, everything falls out");
            yield return AssertSpilled(items);
        }

        [UnityTest]
        public IEnumerator PackedLocker_DraggedOpen_LosesItsItemsAtTheirOwnSize()
        {
            yield return PlaceLocker(Enumerable.Repeat(new[] { Items.Medkit, Items.BikeHorn, Items.Crowbar, Items.Medkit }, 2)
                .SelectMany(items => items).ToArray());
            List<Item> items = _storage.Items.ToList();
            StandInFront(1f);
            yield return Open();
            yield return WaitFor(() => !_contents.IsMoving, "the heap comes to rest", 10f);
            Assert.IsTrue(items.All(IsSmall), "Packed this full, it shows everything smaller");
            Assert.IsNull(Run(_locker.gameObject, "DragInteraction"), "The open locker can be dragged");

            // One is picked up while it is still small, with the hand that doesn't drag.
            Hands hands = Body.GetComponent<Hands>();
            Hand spare = hands.PlayerHands.First(hand => hand != hands.SelectedHand);
            Item caught = null;
            yield return WalkTo(Body.transform.position + (Front * 2f) - (_locker.transform.right * 2f), () =>
            {
                Item falling = caught == null ? items.FirstOrDefault(item => !item.IsInContainer() && IsSmall(item)) : null;
                if (falling != null)
                {
                    caught = falling;
                    Assert.IsNotNull(OnMap(caught), "The map knows an item as soon as it falls out");
                    Assert.IsTrue(spare.Container.AddItem(caught), "The spare hand takes it");
                }
            });
            yield return WaitFor(() => _storage.ItemCount == 0, "dragged open, everything falls out");
            Assert.IsNotNull(caught, "Items fall out as small as the heap showed them");
            items.Remove(caught);
            yield return AssertSpilled(items, jammed: 2);

            Assert.AreEqual(caught, spare.ItemInHand, "The one picked up stays in the hand");
            Assert.That(caught.transform.lossyScale.x, Is.EqualTo(1f).Within(0.02f), "at its own size");
            Assert.IsNull(OnMap(caught), "The map forgets it, so a save doesn't keep it on the floor too");
        }

        private static bool IsSmall(Item item) => item.transform.lossyScale.x < 0.97f;

        /// <summary>What fell out lies loose on the floor outside the locker, at its own size, and the map has it there.</summary>
        /// <param name="jammed">
        /// How many may be back in the locker: what the pile before it holds in its doorway is stored again (LockerSpill).
        /// </param>
        private IEnumerator AssertSpilled(List<Item> items, int jammed = 0)
        {
            // The heap comes out against the legs of who drags it, and some lands on them: they let go and step aside.
            Body.GetComponent<HumanoidLivingController>().CmdReleaseDrag();
            yield return Hold(0.3f);
            Teleport(Body, Body.transform.position + (_locker.transform.right * 1.5f));
            yield return Hold(2f);
            Bounds solid = _locker.GetComponent<Collider>().bounds;
            Assert.That(_storage.ItemCount, Is.LessThanOrEqualTo(jammed), "Nearly everything stays out of the locker");
            items = items.Where(item => !_storage.Items.Contains(item)).ToList();
            foreach (Item item in items)
            {
                Assert.IsFalse(item.IsInContainer(), $"{item.Name} lies loose");
                Assert.IsTrue(Shows(item), $"{item.Name} can be seen");
                Assert.IsFalse(solid.Contains(item.transform.position), $"{item.Name} is out of the locker");
                Assert.IsTrue(Rests(item, items), $"{item.Name} lies on the floor or on what fell before it, not in the air");
                Assert.That(item.transform.lossyScale.x, Is.EqualTo(1f).Within(0.02f), $"{item.Name} is its own size");
                Assert.IsNotNull(OnMap(item), $"The map knows {item.Name}, so a save keeps it");
            }

            yield return WaitFor(() => items.All(item => OnMap(item) is { } placed
                && Vector3.Distance(placed.Save().worldPosition, item.transform.position) < 0.05f),
                "a save keeps each item where it lies");
        }

        private static bool Rests(Item item, List<Item> spilled)
        {
            const float Slack = 0.05f;
            Bounds bounds = Solid(item);
            bounds.Expand(Slack);
            return bounds.min.y < Slack || spilled.Any(other => other != item && bounds.Intersects(Solid(other)));
        }

        private static Bounds Solid(Item item)
        {
            List<Collider> colliders = item.GetComponentsInChildren<Collider>().Where(c => c.enabled && !c.isTrigger).ToList();
            Bounds bounds = colliders[0].bounds;
            colliders.ForEach(c => bounds.Encapsulate(c.bounds));
            return bounds;
        }

        private static PlacedItemObject OnMap(Item item) =>
            Tiles.CurrentMap.PlacedItems.FirstOrDefault(known => known != null && known.gameObject == item.gameObject);

        private IEnumerator PlaceLocker(params string[] contents) => PlaceLockerVariant("Locker", contents);

        private IEnumerator PlaceLockerVariant(string name, params string[] contents)
        {
            TileObjectSo tile = (TileObjectSo)Tiles.GetAsset(name);
            ChangesRoom = true;
            Assert.IsTrue(Tiles.CurrentMap.PlaceTileObject(tile, LockerCell, Direction.North, true, false, false, out GameObject placed),
                "The locker places");
            _locker = placed.GetComponent<Locker>();
            _door = placed.GetComponent<LockerDoor>();
            _contents = placed.GetComponentInChildren<LockerContents>();
            _storage = _contents.GetComponent<AttachedContainer>();
            foreach (string item in contents)
            {
                Assert.IsNotNull(SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(item, _storage), "The item goes in the locker");
            }

            EmptyHands(Body);
            StandInFront(0.8f);
            yield return Hold(0.3f);
        }

        private IEnumerator Open()
        {
            Assert.IsNull(Run(_locker.gameObject, "LockerDoorInteraction"), "A click opens the locker");
            yield return WaitFor(() => _locker.IsOpen.Value, "the locker opens");
            yield return WaitFor(() => _contents.ShownCount == _storage.ItemCount, "its heap shows");
        }

        private Item InHand(string asset)
        {
            Item item = SubSystems.Get<ItemSubSystem>().SpawnItem(asset, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(Body.GetComponent<Hands>().SelectedHand.Container.AddItem(item), "The hand takes the item");
            return item;
        }

        /// <summary>Every item lies inside the locker, at a place of its own, seen.</summary>
        private void AssertHeap(int count)
        {
            Bounds inside = LockerContents.Inside;
            inside.Expand(0.02f);
            List<Item> items = _storage.Items.ToList();
            Assert.AreEqual(count, items.Count, "Every item is stored");
            Assert.AreEqual(count, _contents.ShownCount, "and in the heap");
            for (int i = 0; i < items.Count; i++)
            {
                Assert.IsTrue(Shows(items[i]), $"{items[i].Name} can be seen");
                Assert.IsTrue(inside.Contains(_locker.transform.InverseTransformPoint(Middle(items[i]))), $"{items[i].Name} lies inside");
                for (int j = 0; j < i; j++)
                {
                    Assert.That(Vector3.Distance(Middle(items[i]), Middle(items[j])), Is.GreaterThan(0.03f), "No two items share a place");
                }
            }
        }

        private static Vector3 Middle(Item item)
        {
            List<Renderer> renderers = item.GetComponentsInChildren<MeshRenderer>().Where(r => r.GetComponentInParent<Item>() == item)
                .Cast<Renderer>().ToList();
            Bounds bounds = renderers[0].bounds;
            renderers.ForEach(r => bounds.Encapsulate(r.bounds));
            return bounds.center;
        }

        private static bool Shows(Item item) => item.GetComponentsInChildren<Renderer>().Any(r => r.enabled && !r.forceRenderingOff
            && !InteractionOutlineView.IsOutlineRenderer(r) && r.GetComponentInParent<Item>() == item);

        /// <summary>Whether a body can walk straight from one spot to the other, for all that stands there but itself.</summary>
        private bool CanWalk(Vector3 from, Vector3 to)
        {
            CharacterController body = Body.GetComponent<CharacterController>();
            Vector3 low = Vector3.up * (body.radius + body.stepOffset);
            Vector3 high = Vector3.up * (body.center.y + (body.height * 0.5f) - body.radius);
            Physics.SyncTransforms();
            return !Physics.CapsuleCastAll(from + low, from + high, body.radius - 0.01f, (to - from).normalized, (to - from).magnitude, ~0, QueryTriggerInteraction.Ignore)
                .Any(hit => hit.collider.transform.IsChildOf(_locker.transform));
        }

        /// <summary>Taken in already, but seen to move in a bit at a time, while the door waits for them.</summary>
        private IEnumerator SeeGoIn(Entity who)
        {
            Vector3 last = who.GetComponent<BodyDraggable>().BodyPosition;
            float start = Time.time;
            int seen = 0;
            while (_door.Angle > LockerDoorRules.OpenAngle - 25f && Time.time < start + 2f)
            {
                Vector3 at = who.GetComponent<BodyDraggable>().BodyPosition;
                Assert.Less(Vector3.Distance(at, last), 0.35f, "They don't jump");
                Assert.IsTrue(IsDrawn(who), "In sight all the way in");
                last = at;
                seen++;
                yield return null;
            }

            Assert.Greater(seen, 3, "The door waits for them");
            Assert.Less(Time.time - start, 1.3f, "but not for long");
            Assert.Less(Flat(last - _locker.transform.TransformPoint(LockerHideRules.Stand)), 0.12f, "They are in as it swings");
        }

        /// <summary>The wrists and elbows are under the locker's top and between its two sides, which aren't quite centred on it.</summary>
        private void AssertArmsFit(Entity who)
        {
            BoxCollider box = _locker.GetComponent<BoxCollider>();
            float half = (box.size.x * 0.5f) - 0.02f;
            Animator animator = who.GetComponent<Animator>();
            foreach (HumanBodyBones bone in new[] { HumanBodyBones.LeftHand, HumanBodyBones.RightHand, HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm })
            {
                Vector3 at = _locker.transform.InverseTransformPoint(animator.GetBoneTransform(bone).position);
                Assert.That(at.x, Is.InRange(box.center.x - half, box.center.x + half), bone + " is in the locker");
                Assert.Less(at.y, box.center.y + (box.size.y * 0.5f) - 0.05f, bone + " is under its top");
            }
        }

        private static bool IsDrawn(Entity body) => body.GetComponentsInChildren<SkinnedMeshRenderer>().Any(part => part.enabled && !part.forceRenderingOff);

        private static float Flat(Vector3 offset) => new Vector2(offset.x, offset.z).magnitude;

        /// <summary>How far before the locker a body is, a lying one by its hips.</summary>
        private float Ahead(Entity body) =>
            Vector3.Dot(body.GetComponent<BodyDraggable>().BodyPosition - _locker.transform.position, Front);

        private Vector3 OnDeck(Vector3 point) => new(point.x, Body.transform.position.y, point.z);

        private void StandInFront(float distance)
        {
            Teleport(Body, OnDeck(_locker.transform.position + (Front * (0.3f + distance)) - (_locker.transform.right * 0.2f)));
            Body.transform.rotation = Quaternion.LookRotation(-Front);
        }

        /// <summary>Walks the player's body there, or <paramref name="who"/>.</summary>
        private IEnumerator WalkTo(Vector3 to, System.Action eachStep = null, Entity who = null)
        {
            Entity walker = who != null ? who : Body;
            Vector3 from = walker.transform.position;
            to.y = from.y;
            float length = Vector3.Distance(from, to);
            for (float walked = 0f; walked < length; walked += 1.4f * Time.deltaTime)
            {
                Teleport(walker, Vector3.Lerp(from, to, walked / length));
                yield return null;
                eachStep?.Invoke();
            }

            Teleport(walker, to);
            yield return null;
        }

        private string Run(GameObject target, string genericName) =>
            Body.GetComponent<InteractionController>()
                .RunInteractionForTesting(target, target.transform.position, genericName, IntentType.Help);
    }
}
