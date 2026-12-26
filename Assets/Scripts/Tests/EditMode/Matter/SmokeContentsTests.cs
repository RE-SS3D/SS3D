using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems;
using SS3D.Systems.Entities;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Smoking;
using SS3D.Systems.Substances;
using SS3D.Tests;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>What is in the shipped smokes, what they soak up and what reaches a smoker's blood (smoking.md §2a, §2b), through a server's ledger.</summary>
    public sealed class SmokeContentsTests
    {
        private const string Folder = "Assets/Content/WorldObjects/Items/Consumable/Chemical/Drugs/";
        private const string RegistryPath = "Assets/Content/Systems/Substances/CoreReagentRegistry.asset";
        private const float Room = 293.15f;

        private readonly List<GameObject> _objects = new();
        private SubstancesSubSystem _substances;

        [SetUp]
        public void SetUp()
        {
            var holder = new GameObject("Substances");
            _objects.Add(holder);
            _substances = holder.AddComponent<SubstancesSubSystem>();
            var serialized = new SerializedObject(_substances);
            serialized.FindProperty("_registry").objectReferenceValue = AssetDatabase.LoadAssetAtPath<ReagentRegistry>(RegistryPath);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            SubSystems.Register(_substances);
            _substances.RebuildResolver();
            _substances.OnStartServer();
        }

        [TearDown]
        public void TearDown()
        {
            _substances.OnStopServer();
            SubSystems.Unregister(_substances);
            foreach (GameObject go in _objects)
            {
                if (go != null)
                {
                    Object.DestroyImmediate(go);
                }
            }

            _objects.Clear();
        }

        [TestCase("Cigarette", 15f, 0f, 0.5f, 10f, 15f)]
        [TestCase("Cigar", 25f, 0f, 0.5f, 20f, 15f)]
        [TestCase("SyndicateCigarette", 10f, 15f, 1f, 10f, 15f)]
        public void EachSmoke_HoldsItsMix_WithRoomToDipIt(string prefab, float nicotine, float omnizine, float inhaled, float wear, float room)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + prefab + ".prefab");
            var contents = new SerializedObject(asset.GetComponent<SubstanceContainer>());
            var held = new Dictionary<string, float>();
            SerializedProperty mix = contents.FindProperty("_initialMixture");
            for (int i = 0; i < mix.arraySize; i++)
            {
                held[mix.GetArrayElementAtIndex(i).FindPropertyRelative("ReagentId").stringValue] =
                    mix.GetArrayElementAtIndex(i).FindPropertyRelative("VolumeMl").floatValue;
            }

            Assert.AreEqual(nicotine, held["nicotine"]);
            Assert.AreEqual(omnizine, held.TryGetValue("omnizine", out float ml) ? ml : 0f);
            Assert.AreEqual(nicotine + omnizine + room, contents.FindProperty("_defaultVolumeMl").floatValue);
            foreach (string verb in new[] { "_poursByHand", "_refillable", "_drainable", "_startsOpen" })
            {
                Assert.IsFalse(contents.FindProperty(verb).boolValue, verb);
            }

            var smoke = new SerializedObject(asset.GetComponent<Smokable>());
            Assert.AreEqual(inhaled, smoke.FindProperty("_inhaledShare").floatValue);
            Assert.AreEqual(wear, smoke.FindProperty("_lungWear").floatValue);
        }

        [Test]
        public void ADippedSmoke_SoaksUpWhatItHasRoomFor_AndNoMore()
        {
            Smokable smoke = Smoke(30f, ("nicotine", 15f));
            SubstanceContainer cup = Vessel(100f, ("water", 50f));

            Assert.AreEqual(15f, smoke.ServerSoak(cup), 0.01f);
            Assert.AreEqual(35f, cup.CurrentVolumeMl, 0.01f);
            Assert.AreEqual(15f, smoke.Contents.GetVolume(Index("water")), 0.01f);
            Assert.AreEqual(0f, smoke.ServerSoak(cup), 0.01f, "full");
        }

        [Test]
        public void AnOpenVesselWithSomethingInIt_OffersToDipTheSmokeInTheHand([Values] bool fromTheHand)
        {
            // A click in the world acts from the smoke; one on the slot of the hand with the cup acts from the hand.
            Smokable smoke = Smoke(30f, ("nicotine", 15f));
            smoke.gameObject.AddComponent<Item>().Init("Cigarette", 1f, new List<Trait>());
            Hand hand = HandWith(smoke.Item);
            IInteraction OfferedBy(SubstanceContainer vessel) => Offered(vessel, fromTheHand ? hand : smoke.Item);
            SubstanceContainer cup = Vessel(100f, ("water", 50f));
            SubstanceContainer empty = Vessel(100f);
            SubstanceContainer sealedCan = Vessel(100f, ("water", 50f));
            PrivateFields.Set(sealedCan, "_isOpen", false);

            Assert.IsInstanceOf<DipSmokeInteraction>(OfferedBy(cup));
            Assert.IsNull(OfferedBy(empty), "empty");
            Assert.IsNull(OfferedBy(sealedCan), "sealed");
            Assert.IsNull(OfferedBy(smoke.Contents), "itself");

            PrivateFields.Set(smoke, "_isLit", true);
            Assert.IsNull(OfferedBy(cup), "lit");
        }

        [Test]
        public void ALitSmoke_SoaksUpNothing()
        {
            Smokable smoke = Smoke(30f, ("nicotine", 15f));
            PrivateFields.Set(smoke, "_isLit", true);
            Assert.AreEqual(0f, smoke.ServerSoak(Vessel(100f, ("water", 50f))));
        }

        [Test]
        public void HalfOfWhatIsPulledOn_ReachesTheBlood_TheRestIsLost([Values(false, true)] bool isPulled)
        {
            Smokable smoke = Smoke(30f, ("nicotine", 15f));
            BodyReagents smoker = Body();
            PrivateFields.Set(smoke, "_smoker", smoker.GetComponent<SS3D.Systems.Entities.Entity>());
            var dose = (SmokeDose)PrivateFields.Get(smoke, "_dose");
            for (int i = 0; i < 20; i++)
            {
                dose.Burn(0.05f, isPulled);
                typeof(Smokable).GetMethod("ServerGiveOff", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(smoke, new object[] { Vector3.zero });
            }

            Assert.AreEqual(0f, smoke.Contents.CurrentVolumeMl, 0.02f);
            Assert.AreEqual(isPulled ? 7.5f : 0f, MixtureOperations.TotalVolumeMl(smoker.Blood), 0.05f);
            Assert.AreEqual(isPulled ? 10f : 0f, (float)PrivateFields.Get(smoker, "_lungWear"), 0.05f);
        }

        [Test]
        public void OnlyASmokeSoakedInWhatBurns_GoesOff()
        {
            Assert.Less(SmokeDose.FlammableMl(Smoke(30f, ("nicotine", 15f), ("water", 15f)).Contents.Entries, _substances.Registry), SmokeDose.GoesOffFromMl);
            Assert.Less(SmokeDose.FlammableMl(Smoke(30f, ("nicotine", 15f), ("welding_fuel", 4f)).Contents.Entries, _substances.Registry), SmokeDose.GoesOffFromMl);
            Assert.GreaterOrEqual(SmokeDose.FlammableMl(Smoke(30f, ("nicotine", 15f), ("welding_fuel", 6f)).Contents.Entries, _substances.Registry), SmokeDose.GoesOffFromMl);
        }

        [Test]
        public void ASoakedSmokeHeldIntoAWall_GoesOffOnItsHoldersTile()
        {
            Smokable smoke = Smoke(30f, ("nicotine", 15f), ("welding_fuel", 6f));
            smoke.gameObject.AddComponent<Item>().Init("Cigarette", 1f, new List<Trait>());
            GameObject holder = HandWith(smoke.Item).HandsController.gameObject;
            if (!holder.TryGetComponent(out Entity _))
            {
                holder.AddComponent<Entity>();
            }

            holder.transform.position = new Vector3(2f, 0f, 3f);
            smoke.transform.position = new Vector3(2.7f, 1.2f, 3f);
            var blasts = new List<Vector3>();
            void Note(SubstanceContainer container, HazardKind hazard, Vector3 position)
            {
                Assert.AreEqual(HazardKind.SmallBlast, hazard);
                blasts.Add(position);
            }

            SubstanceContainer.HazardOccurred += Note;
            try
            {
                Assert.IsFalse(smoke.ServerLight(null));
            }
            finally
            {
                SubstanceContainer.HazardOccurred -= Note;
            }

            Assert.AreEqual(1, blasts.Count);
            Assert.Less(Vector3.Distance(blasts[0], new Vector3(2f, 1.2f, 3f)), 0.001f, "Inside the wall it would shield them");
            Assert.IsTrue(smoke == null, "nothing is left of it");
        }

        // The dip among what the pipeline finds, as the client and the server both ask it.
        private static IInteraction Offered(SubstanceContainer vessel, IInteractionSource source)
        {
            // The held item's other verbs look up their icons, which aren't loaded here (as in SmokeLightingTests).
            LogAssert.ignoreFailingMessages = true;
            var click = new InteractionEvent(source, vessel, Vector3.zero, Vector3.up);
            InteractionEntry[] dips = InteractionPipeline.Discover(source, new List<IInteractionTarget> { vessel }, click)
                .Where(entry => entry.Interaction is DipSmokeInteraction && entry.Interaction.CanInteract(click)).ToArray();
            Assert.LessOrEqual(dips.Length, 1, "offered once");
            return dips.Length > 0 ? dips[0].Interaction : null;
        }

        private Hand HandWith(Item item)
        {
            var body = new GameObject("Body");
            _objects.Add(body);
            Hands hands = body.AddComponent<Hands>();
            var holder = new GameObject("Hand");
            holder.transform.SetParent(body.transform);
            AttachedContainer container = holder.AddComponent<AttachedContainer>();
            container.Init(new Vector2Int(1, 1), null);
            PrivateFields.Set(container, "_type", ContainerType.Hand);
            Hand hand = holder.AddComponent<Hand>();
            PrivateFields.Set(hand, "_interactionOrigin", hand.transform);
            hand.Container = container;
            hand.HandsController = hands;
            hands.PlayerHands = new List<Hand> { hand };
            PrivateFields.Set(hands, "_selectedHand", hand);
            container.AddItem(item);
            item.Source = hand;
            return hand;
        }

        private Smokable Smoke(float capacityMl, params (string Id, float Ml)[] mix) => Vessel(capacityMl, mix).gameObject.AddComponent<Smokable>();

        private BodyReagents Body()
        {
            var body = new GameObject("Smoker");
            _objects.Add(body);
            body.AddComponent<SS3D.Systems.Entities.Entity>();
            body.AddComponent<HumanHealthController>();
            BodyReagents reagents = body.AddComponent<BodyReagents>();
            // EditMode doesn't run Awake on AddComponent; it makes the body's ledger sites.
            typeof(BodyReagents).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(reagents, null);
            return reagents;
        }

        private SubstanceContainer Vessel(float capacityMl, params (string Id, float Ml)[] mix)
        {
            var go = new GameObject("Vessel");
            _objects.Add(go);
            SubstanceContainer container = go.AddComponent<SubstanceContainer>();
            container.Init(capacityMl, false);
            _substances.RegisterContainer(container);
            foreach ((string id, float ml) in mix)
            {
                Assert.AreEqual(ml, container.Add(MatterAccount.Supply, Index(id), ml, Room), 0.01f, id);
            }

            return container;
        }

        private ushort Index(string reagentId) => _substances.Registry.IndexOf(reagentId);
    }
}
