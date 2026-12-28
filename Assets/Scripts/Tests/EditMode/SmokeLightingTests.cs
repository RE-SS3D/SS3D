using System.Collections.Generic;
using System.Linq;
using FishNet.Object.Synchronizing;
using NUnit.Framework;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems;
using SS3D.Systems.Construction;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Smoking;
using SS3D.Systems.Tile.Connections;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// What a click and the menu offer on smokes, lighters and packs (smoking.md §3, §5): the selected hand uses the light on the
    /// smoke or the smoke on the light, wherever the smoke is; a smoke used on itself and an empty hand light nothing. The use key
    /// and a hand well act from the hand; a click in the world acts from what the hand holds.
    /// </summary>
    public sealed class SmokeLightingTests
    {
        public enum From
        {
            Hand,
            HeldItem,
        }

        private sealed class Ride : IBodyStow
        {
            public bool InPipe { get; set; }

            public bool InTheOpen => false;

            public bool Stasis => false;

            public bool UnderCover => false;

            public Vector3 Position => Vector3.zero;

            public void OwnerInput(bool moving, bool runHeld, float deltaTime)
            {
            }
        }

        private readonly List<GameObject> _spawned = new();
        private Hand _left;
        private Hand _right;
        private AttachedContainer _mouth;
        private Entity _other;
        private Hand _othersHand;
        private AttachedContainer _othersMouth;
        private Smokable _smoke;
        private Lighter _lighter;
        private CigarettePack _pack;

        [SetUp]
        public void SetUp()
        {
            CreateBody("Body", out _left, out _right, out _mouth);
            _other = CreateBody("Other", out _, out _othersHand, out _othersMouth);
            _other.transform.position = Vector3.forward;
            _smoke = CreateItem("Cigar").AddComponent<Smokable>();
            _lighter = CreateItem("Zippo").AddComponent<Lighter>();
            _pack = CreateItem("Pack").AddComponent<CigarettePack>();
        }

        [TearDown]
        public void TearDown()
        {
            StowRegistry.Clear(_other.gameObject);
            foreach (GameObject spawned in _spawned)
            {
                Object.DestroyImmediate(spawned);
            }

            _spawned.Clear();
        }

        [Test]
        public void ABurningLighterInTheSelectedHand_LightsTheSmoke([Values] From from, [Values] bool inMouth, [Values] bool clicksSmoke)
        {
            Hold(_right, _lighter);
            Put(_smoke, inMouth ? _mouth : _left.Container);
            PrivateFields.Set(_lighter, "_isLit", true);

            Assert.IsInstanceOf<LightSmokeInteraction>(Click(clicksSmoke ? _smoke : _lighter, from));
        }

        [Test]
        public void ASmokeInTheSelectedHand_IsLitOnTheOthersLighter_NeverOnItself([Values] From from)
        {
            Hold(_right, _smoke);
            Put(_lighter, _left.Container);
            PrivateFields.Set(_lighter, "_isLit", true);

            Assert.IsInstanceOf<LightSmokeInteraction>(Click(_lighter, from));
            Assert.IsInstanceOf<SmokeToMouthInteraction>(Click(_smoke, from));
            Assert.IsFalse(Offered(_smoke, from).Any(interaction => interaction is LightSmokeInteraction), "Not in its menu either");
        }

        [Test]
        public void ASmokeInTheSelectedHand_IsLitOnALitWelderOrSmoke([Values] From from, [Values] bool onWelder)
        {
            Hold(_right, _smoke);
            Component light = CreateItem("Light").AddComponent(onWelder ? typeof(WeldingTool) : typeof(Smokable));
            Put(light, _left.Container);
            Assert.IsNotInstanceOf<LightSmokeInteraction>(Click((IInteractionTarget)light, from), "Not while it is out");

            PrivateFields.Set(light, "_isLit", true);

            Assert.IsInstanceOf<LightSmokeInteraction>(Click((IInteractionTarget)light, from));
        }

        [Test]
        public void ALitSmokeUsedOnItself_IsPuffedOn_NotHeldToTheOneInTheMouth()
        {
            Smokable lit = CreateItem("Lit").AddComponent<Smokable>();
            PrivateFields.Set(lit, "_isLit", true);
            Hold(_right, lit);
            Put(_smoke, _mouth);

            Assert.IsFalse(Offered(lit, From.Hand).Any(interaction => interaction is LightSmokeInteraction));
            Assert.IsInstanceOf<LightSmokeInteraction>(Click(_smoke, From.Hand), "Used on the other one it lights it");
        }

        [TestCase(1f, 180f, false, true)]
        [TestCase(1f, 180f, true, false)]
        [TestCase(1f, 0f, false, false)]
        [TestCase(2f, 180f, false, false)]
        public void ABigBreath_GoesInTheFaceOfOneWhoFacesYou_NotThroughAWall(float metres, float turned, bool hasWall, bool isInFace)
        {
            Transform smoker = _left.GetComponentInParent<Entity>().transform;
            _other.transform.SetPositionAndRotation(smoker.position + (Vector3.forward * metres), Quaternion.Euler(0f, turned, 0f));
            if (hasWall)
            {
                GameObject wall = Spawn("Wall");
                wall.layer = VisionOccluder.Layer;
                wall.transform.position = smoker.position + new Vector3(0f, 1.25f, metres * 0.5f);
                wall.AddComponent<BoxCollider>().size = new Vector3(2f, 2.5f, 0.2f);
            }

            Physics.SyncTransforms();

            Assert.AreEqual(isInFace, SmokerBody.AreFaceToFace(smoker, _other.transform));
        }

        [TestCase(true, BodyPresentationState.Locomotion, true)]
        [TestCase(false, BodyPresentationState.Locomotion, false)]
        [TestCase(true, BodyPresentationState.Downed, false)]
        [TestCase(true, BodyPresentationState.Collapsed, false)]
        [TestCase(false, BodyPresentationState.Collapsed, false)]
        [TestCase(false, BodyPresentationState.Dead, false)]
        public void OnlySomeoneAwakeAndUp_HasAFaceToBlowSmokeIn(bool isConscious, BodyPresentationState presentation, bool isUp)
        {
            Assert.AreEqual(isUp, SmokerBody.IsUp(isConscious, presentation));
            Assert.IsFalse(SmokerBody.IsUp(_other), "nor one that has no health at all");
        }

        [Test]
        public void ACarriedFlame_HeatsNothing_WhileItsHolderRidesADisposalPipe([Values] bool inPipe)
        {
            Put(_smoke, _othersMouth);
            StowRegistry.Set(_other.gameObject, new Ride { InPipe = inPipe });

            Assert.AreEqual(!inPipe, CarriedFlame.IsInTheOpen(_smoke.Item, out _), "a rider still in the unit is in the room's air");
            Assert.AreEqual(inPipe, CarriedFlame.IsInPipe(_smoke.Item));

            StowRegistry.Clear(_other.gameObject);
            Assert.IsTrue(CarriedFlame.IsInTheOpen(_smoke.Item, out _));
        }

        [Test]
        public void ALitSmokeThatWentDownTheDisposalByItself_HeatsNothing([Values] bool inABag)
        {
            Item flushed = _smoke.Item;
            if (inABag)
            {
                // A bag, and in it something that would leave the flame in the open.
                flushed = CreateItem("Bag").GetComponent<Item>();
                Put(_smoke, CreateContainer(flushed.gameObject, "Inside", ContainerType.Hand));
            }

            Assert.IsFalse(CarriedFlame.IsInPipe(_smoke.Item));
            Assert.IsTrue(CarriedFlame.IsInTheOpen(_smoke.Item, out _));

            flushed.SetHolder(ItemHolder.Transit);
            Assert.IsTrue(CarriedFlame.IsInPipe(_smoke.Item));
            Assert.IsFalse(CarriedFlame.IsInTheOpen(_smoke.Item, out _));
        }

        [Test]
        public void ACarriedFlame_BurnsOnItsHoldersTile_AtItsOwnHeight_AndNotWhenPutAway()
        {
            Item lighter = _lighter.GetComponent<Item>();
            lighter.transform.position = new Vector3(5f, 0.1f, 5f);
            Assert.IsTrue(CarriedFlame.IsInTheOpen(lighter, out Vector3 at));
            Assert.AreEqual(lighter.transform.position, at);

            _other.transform.position = new Vector3(2f, 0f, 3f);
            Put(_lighter, _othersHand.Container);
            lighter.transform.position = new Vector3(2.7f, 1.2f, 3f);
            Assert.IsTrue(CarriedFlame.IsInTheOpen(lighter, out at));
            Assert.AreEqual(new Vector3(2f, 1.2f, 3f), at, "Held into a wall, it still burns in the holder's air");

            Put(_smoke, CreateContainer(_other.gameObject, "Pocket", ContainerType.Pocket));
            Assert.IsFalse(CarriedFlame.IsInTheOpen(_smoke.GetComponent<Item>(), out _));
        }

        [Test]
        public void AnEmptySelectedHand_LightsNothing([Values] bool inMouth)
        {
            if (inMouth)
            {
                Put(_smoke, _mouth);
            }

            Put(_lighter, _left.Container);
            PrivateFields.Set(_lighter, "_isLit", true);

            Assert.IsNotInstanceOf<LightSmokeInteraction>(Click(_smoke, From.Hand), "It is picked up or taken out instead");
        }

        [Test]
        public void AShutLighter_LightsNothing_AndOpensFirst([Values] From from)
        {
            Hold(_right, _lighter);
            Put(_smoke, _mouth);

            Assert.IsNull(Click(_smoke, from));
            Assert.IsInstanceOf<ToggleInteraction>(Click(_lighter, From.Hand));
        }

        [Test]
        public void AShutLighter_IsOfferedToBeLit_OnlyInTheOpen([Values] bool inPocket)
        {
            LeaveIn(_lighter, inPocket);

            Assert.AreEqual(!inPocket, Offered(_lighter, From.Hand).Any(interaction => interaction is ToggleInteraction));
            _lighter.Toggle();
            Assert.AreEqual(!inPocket, _lighter.IsBurning, "nor does it light when asked to");
        }

        [Test]
        public void ABurningLighterPutAway_CanStillBeShut()
        {
            LeaveIn(_lighter, true);
            PrivateFields.Set(_lighter, "_isLit", true);

            Assert.IsTrue(Offered(_lighter, From.Hand).Any(interaction => interaction is ToggleInteraction));
            _lighter.Toggle();
            Assert.IsFalse(_lighter.IsBurning);
        }

        [Test]
        public void ASmokeInAPocketOrLyingAbout_IsLit([Values] From from, [Values] bool inPocket)
        {
            Hold(_right, _lighter);
            LeaveIn(_smoke, inPocket);
            PrivateFields.Set(_lighter, "_isLit", true);

            LightSmokeInteraction light = Click(_smoke, from) as LightSmokeInteraction;

            Assert.IsNotNull(light);
            Assert.AreEqual(inPocket ? InteractionClip.Reach : InteractionClip.PickUp, light.Clip);
        }

        [Test]
        public void ASmokeInAnothersPocket_IsNotOffered([Values] bool withLighter)
        {
            if (withLighter)
            {
                Hold(_right, _lighter);
                PrivateFields.Set(_lighter, "_isLit", true);
            }

            Put(_smoke, CreateContainer(_other.gameObject, "Pocket", ContainerType.Pocket));

            Assert.IsEmpty(Offered(_smoke, From.Hand));
        }

        [Test]
        public void SomeoneElsesSmoke_IsLit_ReachingOutToIt([Values] From from, [Values] bool inMouth)
        {
            HoldABurningLighter();
            Put(_smoke, inMouth ? _othersMouth : _othersHand.Container);
            _smoke.transform.position = _other.transform.position;

            LightSmokeInteraction light = Click(_smoke, from) as LightSmokeInteraction;

            Assert.IsNotNull(light);
            Assert.AreEqual(InteractionClip.HoldOut, light.Clip, "The lighting gestures are for one's own");
            AssertHeldOutTo(_smoke, light);
        }

        [Test]
        public void ClickingSomeone_LightsTheSmokeInTheirMouth_WhereverTheyAreClicked()
        {
            HoldABurningLighter();
            Put(_smoke, _othersMouth);
            _smoke.transform.position = _other.transform.position + (Vector3.up * 0.5f);

            LightSmokeInteraction light = LightOffered(_other.gameObject);

            Assert.IsNotNull(light);
            AssertHeldOutTo(_smoke, light);
        }

        [Test]
        public void SomeoneOutOfReach_OrWithALitSmoke_IsNotOffered([Values] bool isLit)
        {
            HoldABurningLighter();
            Put(_smoke, _othersMouth);
            _other.transform.position = isLit ? Vector3.forward : Vector3.forward * 6f;
            _smoke.transform.position = _other.transform.position;
            PrivateFields.Set(_smoke, "_isLit", isLit);

            Assert.IsNull(LightOffered(_other.gameObject));
            Assert.IsFalse(Offered(_smoke, From.HeldItem).Any(interaction => interaction is LightSmokeInteraction));
        }

        [Test]
        public void OnesOwnSmoke_IsLitWithItsGesture([Values] bool inMouth)
        {
            HoldABurningLighter();
            Put(_smoke, inMouth ? _mouth : _left.Container);

            LightSmokeInteraction light = (LightSmokeInteraction)Click(_smoke, From.HeldItem);

            Assert.AreEqual(inMouth ? InteractionClip.LightMouth : InteractionClip.LightHeld, light.Clip);
            Assert.IsNull(light.HoldOutPoint);
        }

        [Test]
        public void AnEmptyHand_CanPutASmokeInTheMouth_FromAPocketOrTheFloor([Values] bool inPocket)
        {
            LeaveIn(_smoke, inPocket);

            Assert.IsTrue(Offered(_smoke, From.Hand).Any(interaction => interaction is SmokeToMouthInteraction));
        }

        [Test]
        public void AFullMouth_TakesNoSecondSmoke()
        {
            Put(CreateItem("Cigarette").AddComponent<Smokable>(), _mouth);

            Assert.IsFalse(Offered(_smoke, From.Hand).Any(interaction => interaction is SmokeToMouthInteraction));
        }

        [Test]
        public void AnEmptyHand_CanTakeACigarette_WhereverThePackIs([Values("Floor", "Pocket", "OtherHand")] string where)
        {
            if (where == "OtherHand")
            {
                Put(_pack, _left.Container);
            }
            else
            {
                LeaveIn(_pack, where == "Pocket");
            }

            Assert.IsTrue(Offered(_pack, From.Hand).Any(interaction => interaction is TakeCigaretteInteraction));
        }

        [Test]
        public void AFullHand_TakesNoCigarette_ButTheHandWithThePackDoes([Values] From from)
        {
            Hold(_right, _lighter);
            Assert.IsEmpty(Offered(_pack, from));

            _right.Container.RemoveItem(_lighter.GetComponent<Item>());
            Hold(_right, _pack);
            Assert.IsInstanceOf<TakeCigaretteInteraction>(Click(_pack, from));
        }

        [Test]
        public void OutOfReach_NothingIsOffered([Values] bool pack)
        {
            Component thing = pack ? _pack : _smoke;
            thing.transform.position = new Vector3(6f, 0f, 0f);

            Assert.IsEmpty(Offered((IInteractionTarget)thing, From.Hand));
        }

        [Test]
        public void OnTheFloor_PickingUpStillComesFirst([Values] bool pack)
        {
            Component thing = pack ? _pack : _smoke;
            IInteraction[] offered = Offered((IInteractionTarget)thing, From.Hand);

            Assert.IsNotEmpty(offered);
            Assert.Less(offered.Max(interaction => interaction.Priority), PickupInteraction.PickupPriority);
        }

        [Test]
        public void ALitSmoke_IsNeverPutOutByAClick([Values] From from)
        {
            Hold(_right, _lighter);
            Put(_smoke, _left.Container);
            PrivateFields.Set(_smoke, "_isLit", true);

            Assert.IsNull(Click(_smoke, from));
        }

        [Test]
        public void WhatTheBodyCarries_GivesItNoDirectionToTurnTo([Values] From from,
            [Values("SelectedHand", "OtherHand", "Mouth", "Pocket")] string where)
        {
            if (where != "SelectedHand")
            {
                Hold(_right, _lighter);
            }

            Put(_smoke, where switch
            {
                "SelectedHand" => _right.Container,
                "OtherHand" => _left.Container,
                "Mouth" => _mouth,
                _ => CreateContainer(_left.transform.parent.gameObject, "Pocket", ContainerType.Pocket),
            });
            _smoke.GetComponent<Item>().Source = _right;

            Assert.IsTrue(InteractionFacing.ActsOnCarriedItem(ClickOn(_smoke, from)), "Each puff would turn it further");
        }

        [Test]
        public void WhatLiesAboutOrAnotherCarries_IsTurnedTo([Values] From from, [Values] bool inAnothersMouth)
        {
            Hold(_right, _lighter);
            if (inAnothersMouth)
            {
                Put(_smoke, _othersMouth);
            }

            Assert.IsFalse(InteractionFacing.ActsOnCarriedItem(ClickOn(_smoke, from)));
        }

        // What a plain click runs: the pipeline's default among what the clicked thing itself offers.
        private IInteraction Click(IInteractionTarget target, From from) =>
            Offered(target, from).Where(interaction => interaction is not IMenuOnlyInteraction)
                .OrderByDescending(interaction => interaction.Priority)
                .FirstOrDefault();

        // What its menu lists.
        private IInteraction[] Offered(IInteractionTarget target, From from)
        {
            InteractionEvent click = ClickOn(target, from);
            return target.CreateTargetInteractions(click).Where(interaction => interaction.CanInteract(click)).ToArray();
        }

        private InteractionEvent ClickOn(IInteractionTarget target, From from) =>
            new InteractionEvent(from == From.Hand ? _right : _right.ItemInHand, null, ((Component)target).transform.position, Vector3.up).WithTarget(target);

        // The light a world click on a body offers, through the lookup the click and the server share.
        private LightSmokeInteraction LightOffered(GameObject body)
        {
            // The other verbs it finds look up their icons, which aren't loaded here. Whether that is logged as an error depends on
            // an earlier test having started the log and the asset databases, so neither can be expected.
            LogAssert.ignoreFailingMessages = true;
            return InteractionDiscovery.GetViableInteractionsFromTarget(_right.ItemInHand, body, body.transform.position, IntentType.Help, out _)
                .Select(entry => entry.Interaction).OfType<LightSmokeInteraction>().FirstOrDefault();
        }

        // The hand goes to the smoke, not to what was clicked, and stops on the lighter's side of it.
        private void AssertHeldOutTo(Smokable smoke, LightSmokeInteraction light)
        {
            Vector3 hand = light.HoldOutPoint.Value;
            Vector3 end = smoke.transform.position;
            Vector3 from = _lighter.transform.position;
            Assert.Less(Vector3.Distance(hand, end), 0.2f);
            Assert.Less(Vector3.Distance(hand, from), Vector3.Distance(end, from));
        }

        private void HoldABurningLighter()
        {
            Hold(_right, _lighter);
            PrivateFields.Set(_lighter, "_isLit", true);
        }

        private void LeaveIn(Component thing, bool inPocket)
        {
            if (inPocket)
            {
                Put(thing, CreateContainer(_left.transform.parent.gameObject, "Pocket", ContainerType.Pocket));
            }
        }

        private static void Hold(Hand hand, Component thing)
        {
            Put(thing, hand.Container);
            thing.GetComponent<Item>().Source = hand;
        }

        private static void Put(Component thing, AttachedContainer container) => container.AddItem(thing.GetComponent<Item>());

        private Entity CreateBody(string name, out Hand left, out Hand right, out AttachedContainer mouth)
        {
            GameObject body = Spawn(name);
            Hands hands = body.AddComponent<Hands>();
            left = CreateHand(hands, HandSide.Left);
            right = CreateHand(hands, HandSide.Right);
            hands.PlayerHands = new List<Hand> { left, right };
            PrivateFields.Set(hands, "_selectedHand", right);
            mouth = CreateContainer(body, "Mouth", ContainerType.Mask);
            ((SyncList<AttachedContainer>)PrivateFields.Get(body.GetComponent<HumanInventory>(), "_containersOnPlayer")).Add(mouth);
            return body.TryGetComponent(out Entity entity) ? entity : body.AddComponent<Entity>();
        }

        private Hand CreateHand(Hands hands, HandSide side)
        {
            AttachedContainer container = CreateContainer(hands.gameObject, side + "Hand", ContainerType.Hand);
            Hand hand = container.gameObject.AddComponent<Hand>();
            PrivateFields.Set(hand, "_side", side);
            PrivateFields.Set(hand, "_interactionOrigin", hand.transform);
            hand.Container = container;
            hand.HandsController = hands;
            return hand;
        }

        private AttachedContainer CreateContainer(GameObject body, string name, ContainerType type)
        {
            GameObject holder = Spawn(name);
            holder.transform.SetParent(body.transform);
            AttachedContainer container = holder.AddComponent<AttachedContainer>();
            container.Init(new Vector2Int(1, 1), null);
            PrivateFields.Set(container, "_type", type);
            return container;
        }

        private GameObject CreateItem(string name)
        {
            GameObject item = Spawn(name);
            item.AddComponent<Item>().Init(name, 1f, new List<Trait>());
            return item;
        }

        private GameObject Spawn(string name)
        {
            GameObject spawned = new(name);
            _spawned.Add(spawned);
            return spawned;
        }
    }
}
