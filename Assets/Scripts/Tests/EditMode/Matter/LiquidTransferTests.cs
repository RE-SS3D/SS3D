using System.Collections.Generic;
using FishNet.Object;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Health;
using SS3D.Systems.Interactions.UI;
using SS3D.Systems.Substances;
using SS3D.UI.MachineInterface.Components;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// The liquid transfer core (liquid-transfer-foundation PR1): a pour lands as one mixture, what is frozen stays behind, the
    /// pour amount steps and labels, a drink moves matter through the ledger into the stomach, an injection into the blood, and a container that leaves
    /// with something in it leaves the census balanced. On a server's substances and ledger, with no network.
    /// </summary>
    public sealed class LiquidTransferTests
    {
        private const string RegistryPath = "Assets/Content/Systems/Substances/CoreReagentRegistry.asset";

        private readonly List<GameObject> _objects = new();
        private readonly List<HazardKind> _hazards = new();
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
            SubstanceContainer.HazardOccurred += CountHazard;
        }

        [TearDown]
        public void TearDown()
        {
            SubstanceContainer.HazardOccurred -= CountHazard;
            _hazards.Clear();
            _substances.OnStopServer();
            SubSystems.Unregister(_substances);
            _substances = null;
            foreach (GameObject made in _objects)
            {
                if (made != null)
                {
                    Object.DestroyImmediate(made);
                }
            }

            _objects.Clear();
        }

        [Test]
        public void APourOffTheRatio_ReactsWithoutAHazard_AndKeepsTheRest()
        {
            SubstanceContainer glass = Vessel(500f);
            Fill(glass, "precursor_a", 50f);
            Fill(glass, "blood", 10f);
            Fill(glass, "precursor_b", 20f);

            Assert.IsEmpty(_hazards);
            Assert.AreEqual(40f, glass.GetVolume(Index("product_c")), 0.01f);
            Assert.AreEqual(30f, glass.GetVolume(Index("precursor_a")), 0.01f);
            Assert.AreEqual(10f, glass.GetVolume(Index("blood")), 0.01f);
        }

        [Test]
        public void ACubaLibre_MixesInARealGlass_OnePourAtATime()
        {
            SubstanceContainer glass = Vessel(250f);
            Fill(glass, "rum", 30f);
            Fill(glass, "space_cola", 60f);
            Assert.AreEqual(90f, glass.CurrentVolumeMl, 0.01f);
            Assert.AreEqual(0f, glass.GetVolume(Index("rum")), 0.01f, "the rum went into a rum and coke");

            Fill(glass, "lime_juice", 30f);

            Assert.AreEqual(120f, glass.GetVolume(Index("cuba_libre")), 0.01f);
            Assert.AreEqual(120f, glass.CurrentVolumeMl, 0.01f, "and nothing is left over");
            Assert.IsEmpty(_hazards);
        }

        [Test]
        public void ACubaLibre_PouredAllAtOnce_ChainsToTheSameDrink()
        {
            SubstanceContainer glass = Vessel(250f);
            using (glass.BatchPut())
            {
                Fill(glass, "lime_juice", 30f);
                Fill(glass, "space_cola", 60f);
                Fill(glass, "rum", 30f);
            }

            Assert.AreEqual(120f, glass.GetVolume(Index("cuba_libre")), 0.01f);
        }

        [Test]
        public void ABatch_IsJudgedOnceItIsAllIn()
        {
            SubstanceContainer glass = Vessel(500f);
            using (glass.BatchPut())
            {
                Fill(glass, "precursor_a", 50f);
                Fill(glass, "precursor_b", 50f);
                Assert.AreEqual(50f, glass.GetVolume(Index("precursor_a")), 0.01f, "nothing reacts while the pour is coming in");
            }

            Assert.AreEqual(100f, glass.GetVolume(Index("product_c")), 0.01f);
        }

        [Test]
        public void APour_MovesTheLeastOfTheAmountWhatPoursAndTheRoom()
        {
            SubstanceContainer bucket = Vessel(1000f);
            Fill(bucket, "water", 600f);
            SubstanceContainer mug = Vessel(100f);

            Assert.AreEqual(25f, bucket.TransferVolume(mug, 25f), 0.01f, "the amount");
            Assert.AreEqual(75f, bucket.TransferVolume(mug, 250f), 0.01f, "the room left");
            Assert.AreEqual(0f, bucket.TransferVolume(mug, 25f), 0.01f, "full");
            Assert.AreEqual(100f, mug.TransferVolume(Vessel(1000f), 5000f), 0.01f, "what it holds");
            Assert.AreEqual(500f, bucket.CurrentVolumeMl, 0.01f);
        }

        [Test]
        public void WhatIsFrozen_StaysBehind()
        {
            // Water freezes at 273 K, welding fuel at 230 K: between them only the fuel pours.
            SubstanceContainer jug = Vessel(1000f);
            Fill(jug, "water", 300f, 225f);
            Fill(jug, "welding_fuel", 300f, 225f);
            Assume.That(jug.TemperatureKelvin, Is.InRange(231f, 272f), "both frozen or both loose: the cold fill missed its window");

            Assert.AreEqual(300f, jug.LooseVolumeMl, 0.5f);
            SubstanceContainer cup = Vessel(1000f);
            float moved = jug.TransferVolume(cup, 1000f);
            Assert.AreEqual(300f, moved, 0.5f, "the fuel");
            Assert.AreEqual(0f, cup.GetVolume(Index("water")), 0.01f, "the ice stays");
            Assert.IsFalse(jug.HasLoose, "all that is left is frozen");
            Assert.AreEqual(0f, jug.TransferVolume(cup, 1000f), 0.01f, "and nothing pours from it");
        }

        [Test]
        public void ADrink_GoesToTheStomachThroughTheLedger()
        {
            SubstanceContainer mug = Vessel(100f);
            Fill(mug, "space_cola", 100f);
            var body = new GameObject("Body");
            _objects.Add(body);
            BodyReagents reagents = body.AddComponent<BodyReagents>();
            // EditMode doesn't run Awake on AddComponent; it makes the body's ledger sites.
            typeof(BodyReagents).GetMethod("Awake", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(reagents, null);
            IIngestor stomach = reagents;
            ushort cola = Index("space_cola");
            double census = _substances.Ledger.Census(cola);

            float drunk = stomach.ServerIngestFrom(mug, 25f);

            Assert.AreEqual(25f, drunk, 0.01f);
            Assert.AreEqual(75f, mug.CurrentVolumeMl, 0.01f);
            Assert.AreEqual(census, _substances.Ledger.Census(cola), 1e-4d, "no cola made or lost");

            float room = stomach.StomachRoomMl;
            Fill(mug, "space_cola", 25f);
            Assert.AreEqual(Mathf.Min(room, 100f), stomach.ServerIngestFrom(mug, 1000f), 0.01f, "no more than the stomach has room for");
        }

        // PR2 syringe: an injection moves matter through the ledger into the blood, no more than the blood has room for.
        [Test]
        public void AnInjection_GoesToTheBloodThroughTheLedger()
        {
            SubstanceContainer syringe = Vessel(1200f);
            Fill(syringe, "space_cola", 1100f);
            var body = new GameObject("Body");
            _objects.Add(body);
            // Blood takes reagents only in a living body: one with health, which Awake finds.
            body.AddComponent<HumanHealthController>();
            BodyReagents reagents = body.AddComponent<BodyReagents>();
            typeof(BodyReagents).GetMethod("Awake", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(reagents, null);
            IInjectable blood = reagents;
            ushort cola = Index("space_cola");
            double census = _substances.Ledger.Census(cola);
            float room = blood.BloodRoomMl;

            Assert.AreEqual(15f, blood.ServerInjectFrom(syringe, 15f), 0.01f);
            Assert.AreEqual(1085f, syringe.CurrentVolumeMl, 0.01f);
            Assert.AreEqual(15f, reagents.Blood.Count > 0 ? MixtureOperations.TotalVolumeMl(reagents.Blood) : 0f, 0.01f, "it's in the blood");
            Assert.AreEqual(census, _substances.Ledger.Census(cola), 1e-4d, "no cola made or lost");

            Assert.AreEqual(room - 15f, blood.ServerInjectFrom(syringe, 1100f), 0.01f, "no more than the blood has room for");
            Assert.AreEqual(0f, blood.BloodRoomMl, 0.01f);
        }

        // PR2 review: someone else takes 3 s (never 0 s), and a step by them stops it as the injector's own step does.
        [Test]
        public void InjectingSomeoneElse_TakesThreeSeconds_AndStopsWhenTheyStep()
        {
            SubstanceContainer syringe = Vessel(15f);
            Fill(syringe, "space_cola", 15f);
            syringe.gameObject.AddComponent<Syringe>();
            StubSource source = syringe.gameObject.AddComponent<StubSource>();
            BodyTarget other = Body("Other");
            BodyTarget mine = Body("Mine");

            InjectInteraction inject = Offer(source, other);
            Assert.AreEqual(InjectInteraction.OtherSeconds, inject.ClientDelay, "someone else is never instant");

            var onOther = new InteractionEvent(source, other);
            Assert.IsTrue(inject.Start(onOther, new InteractionReference(1)));
            Assert.IsTrue(inject.CanInteract(onOther), "standing still, it goes on");
            other.transform.position += new Vector3(0.5f, 0f, 0f);
            Assert.IsFalse(inject.CanInteract(onOther), "their step stops it");

            syringe.transform.SetParent(mine.transform, false);
            Assert.AreEqual(0f, Offer(source, mine).ClientDelay, "into yourself at once");
        }

        // A line that names its reader as the one who did it never reaches them (ActionMessageRecipients).
        [Test]
        public void InjectingYourself_IsSaidToYou_AndInjectingSomeoneElse_NamesYou()
        {
            SubstanceContainer syringe = Vessel(1200f);
            Fill(syringe, "space_cola", 1100f);
            syringe.gameObject.AddComponent<Syringe>();
            StubSource source = syringe.gameObject.AddComponent<StubSource>();
            BodyTarget mine = Body("Mine");
            BodyTarget other = Body("Other");
            NetworkObject me = Networked(mine);
            NetworkObject them = Networked(other);
            syringe.transform.SetParent(mine.transform, false);

            InteractionNarration self = Inject(source, mine);
            Assert.AreEqual(InjectInteraction.IntoYourself, self.Key);
            Assert.IsTrue(self.Actor == null, "no actor, or the line is dropped");
            Assert.AreSame(me, self.Target);
            Assert.Greater(self.AmountMl, 0f);

            InteractionNarration given = Inject(source, other);
            Assert.AreEqual(InjectInteraction.IntoOther, given.Key);
            Assert.AreSame(me, given.Actor);
            Assert.AreSame(them, given.Target);

            IInjectable blood = other.GetComponent<BodyReagents>();
            blood.ServerInjectFrom(syringe, blood.BloodRoomMl);
            InteractionNarration refused = Inject(source, other);
            Assert.AreEqual(InjectInteraction.BloodFull, refused.Key);
            Assert.AreSame(me, refused.Target, "the one holding the syringe hears why");
        }

        [Test]
        public void AContainerThatLeavesFull_LeavesTheCensusBalanced()
        {
            SubstanceContainer jug = Vessel(500f);
            Fill(jug, "water", 400f);
            MatterAudit.Enabled = true;
            MatterAudit.Due = true;
            try
            {
                Assert.IsTrue(MatterAudit.Begin("test.despawn", _substances.Ledger));
                _substances.UnregisterContainer(jug);
                Assert.AreEqual(0, MatterAudit.End(), "what it held is declared as it leaves");
            }
            finally
            {
                MatterAudit.Due = false;
            }
        }

        [Test]
        public void ASealedVessel_TakesNothingInAndGivesNothingOut_TillOpened()
        {
            SubstanceContainer can = Vessel(330f, startsOpen: false);
            Assert.IsFalse(can.IsOpen);
            Assert.IsFalse(can.CanTakeIn);
            Assert.IsFalse(can.CanGiveOut);
            can.ServerOpen();
            Assert.IsTrue(can.CanTakeIn && can.CanGiveOut);
        }

        [Test]
        public void ASealedCan_OffersNoThrowOut_TillOpened()
        {
            SubstanceContainer can = Vessel(330f, startsOpen: false);
            Fill(can, "water", 330f);
            var spillable = can.gameObject.AddComponent<SS3D.Systems.Cleaning.Spillable>();
            // Its Awake only finds the container, and reflecting to it finds nothing on a NetworkBehaviour: set the field.
            typeof(SS3D.Systems.Cleaning.Spillable).GetField("_container",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(spillable, can);
            Assert.IsFalse(spillable.CanThrowOut, "a sealed can's liquid is not thrown out");
            can.ServerOpen();
            Assert.IsTrue(spillable.CanThrowOut, "an open can's is, as the bucket's");
        }

        [Test]
        public void ATankGivesOutButTakesNothingIn()
        {
            SubstanceContainer tank = Vessel(5000f, refillable: false);
            Assert.IsTrue(tank.CanGiveOut);
            Assert.IsFalse(tank.CanTakeIn);
        }

        [Test]
        public void ThePourAmount_StartsAtItsDefault_AndSteps()
        {
            SubstanceContainer mug = Vessel(100f, steps: new[] { 10, 25, 50, 100 }, defaultStep: 3);
            Assert.AreEqual(100, mug.TransferAmountMl);
            Assert.AreEqual(10, mug.ServerSetStep(PourSteps.Next(mug.StepIndex, 4)), "the use key wraps");
            Assert.AreEqual(10, mug.ServerSetStep(PourSteps.Step(mug.StepIndex, 4, -1)), "a key stops at the end");
            Assert.AreEqual(100, mug.ServerSetStep(99), "clamped to the list");
        }

        [Test]
        public void PourSteps_ClampWrapAndFallBack()
        {
            Assert.AreEqual(0, PourSteps.Clamp(-3, 4));
            Assert.AreEqual(3, PourSteps.Clamp(9, 4));
            Assert.AreEqual(0, PourSteps.Next(3, 4));
            Assert.AreEqual(3, PourSteps.Step(3, 4, 1));
            Assert.AreEqual(PourSteps.FallbackMl, PourSteps.AmountMl(System.Array.Empty<int>(), 0), "an empty list pours the fallback");
        }

        [Test]
        public void PourAmounts_ReadInWords()
        {
            Assert.AreEqual("25 mL", PourSteps.Label(25f));
            Assert.AreEqual("1 L", PourSteps.Label(1000f));
            Assert.AreEqual("5 L", PourSteps.Label(5000f));
            Assert.AreEqual("Pour 25 mL into", PourSteps.PourIntoName(25));
            Assert.AreEqual("Fill 100 mL from", PourSteps.FillFromName(100));
            StringAssert.Contains("(set)", PourSteps.ListEntryName(50, true));
            StringAssert.DoesNotContain("(set)", PourSteps.ListEntryName(50, false));
        }

        [Test]
        public void TheHandSlotLabel_IsTheStackOrThePourAmount()
        {
            Assert.IsNull(SlotLabelRules.StackCount(1));
            Assert.AreEqual("×3", SlotLabelRules.StackCount(3));
            Assert.AreEqual("25 mL", SlotLabelRules.PourAmount(25));
        }

        [Test]
        public void ExamineSaysHowFull_InBands()
        {
            Assert.AreEqual(SubstanceContainerExaminable.FillBand.Splash, SubstanceContainerExaminable.Band(5f, 100f));
            Assert.AreEqual(SubstanceContainerExaminable.FillBand.Quarter, SubstanceContainerExaminable.Band(20f, 100f));
            Assert.AreEqual(SubstanceContainerExaminable.FillBand.Half, SubstanceContainerExaminable.Band(50f, 100f));
            Assert.AreEqual(SubstanceContainerExaminable.FillBand.ThreeQuarters, SubstanceContainerExaminable.Band(70f, 100f));
            Assert.AreEqual(SubstanceContainerExaminable.FillBand.NearlyFull, SubstanceContainerExaminable.Band(90f, 100f));
            Assert.AreEqual(SubstanceContainerExaminable.FillBand.Full, SubstanceContainerExaminable.Band(99f, 100f));
        }

        [Test]
        public void TheItemRow_PutsBackFirstInsideACategory()
        {
            Assert.AreEqual(2, HeldItemMenuRules.NodeAt(2, atRoot: true));
            Assert.AreEqual(-1, HeldItemMenuRules.NodeAt(0, atRoot: false), "Back");
            Assert.AreEqual(0, HeldItemMenuRules.NodeAt(1, atRoot: false));
            Assert.AreEqual(5, HeldItemMenuRules.CellCount(4, atRoot: false, maxCells: 12));
            Assert.AreEqual(12, HeldItemMenuRules.CellCount(20, atRoot: true, maxCells: 12));
        }

        private void CountHazard(SubstanceContainer container, HazardKind hazard, Vector3 position) => _hazards.Add(hazard);

        private SubstanceContainer Vessel(float capacityMl, bool startsOpen = true, bool refillable = true, int[] steps = null,
            int defaultStep = 0)
        {
            var go = new GameObject("Vessel");
            _objects.Add(go);
            SubstanceContainer container = go.AddComponent<SubstanceContainer>();
            var serialized = new SerializedObject(container);
            serialized.FindProperty("_startsOpen").boolValue = startsOpen;
            serialized.FindProperty("_refillable").boolValue = refillable;
            serialized.FindProperty("_defaultStepIndex").intValue = defaultStep;
            if (steps != null)
            {
                SerializedProperty list = serialized.FindProperty("_transferStepsMl");
                list.arraySize = steps.Length;
                for (int i = 0; i < steps.Length; i++)
                {
                    list.GetArrayElementAtIndex(i).intValue = steps[i];
                }
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
            container.Init(capacityMl, false);
            _substances.RegisterContainer(container);
            return container;
        }

        private void Fill(SubstanceContainer container, string reagentId, float volumeMl, float kelvin = float.NaN)
        {
            Assert.AreEqual(volumeMl, container.Add(MatterAccount.Admin, Index(reagentId), volumeMl, kelvin), 0.1f, $"filled with {reagentId}");
        }

        private BodyTarget Body(string name)
        {
            var body = new GameObject(name);
            _objects.Add(body);
            body.AddComponent<HumanHealthController>();
            BodyReagents reagents = body.AddComponent<BodyReagents>();
            typeof(BodyReagents).GetMethod("Awake", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(reagents, null);
            return body.AddComponent<BodyTarget>();
        }

        private static InjectInteraction Offer(StubSource source, BodyTarget body)
        {
            var entries = new List<InteractionEntry>();
            source.GetComponent<Syringe>().GetSourceInteractions(new IInteractionTarget[] { body }, entries, new InteractionEvent(source, null));
            Assert.AreEqual(1, entries.Count, "Inject is offered on the body");
            return (InjectInteraction)entries[0].Interaction;
        }

        private static NetworkObject Networked(BodyTarget body) =>
            body.TryGetComponent(out NetworkObject own) ? own : body.gameObject.AddComponent<NetworkObject>();

        /// <summary>The injection once its delay has passed, and the line it narrates.</summary>
        private static InteractionNarration Inject(StubSource source, BodyTarget body)
        {
            InteractionNarration said = default;
            void Heard(InteractionNarration narration) => said = narration;
            InteractionNarration.ServerNarrated += Heard;
            try
            {
                typeof(InjectInteraction).GetMethod("StartDelayed", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    .Invoke(Offer(source, body), new object[] { new InteractionEvent(source, body), new InteractionReference(1) });
            }
            finally
            {
                InteractionNarration.ServerNarrated -= Heard;
            }

            return said;
        }

        private sealed class BodyTarget : MonoBehaviour, IInteractionTarget, IGameObjectProvider
        {
            public GameObject GameObject => gameObject;

            public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) => System.Array.Empty<IInteraction>();
        }

        // A syringe acting on its own, with no hands or reach limit.
        private sealed class StubSource : MonoBehaviour, IInteractionSource, IGameObjectProvider
        {
            public GameObject GameObject => gameObject;

            public FishNet.Object.NetworkObject NetworkObject => null;

            public IInteractionSource Source { get; set; }

            public void CreateSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> entries, InteractionEvent context)
            {
            }

            public bool CanInteractWithTarget(IInteractionTarget target) => true;

            public bool CanExecuteInteraction(IInteraction interaction) => true;

            public bool CanContinueInteraction() => true;

            public InteractionReference Interact(InteractionEvent interactionEvent, IInteraction interaction) => null;

            public void ClientInteract(InteractionEvent interactionEvent, IInteraction interaction, InteractionReference reference)
            {
            }

            public void CancelInteraction(InteractionReference reference)
            {
            }

            public void CancelInteraction(InteractionReference reference, DelayedCancelReason reason)
            {
            }

            public InteractionInstance GetInstanceFromReference(InteractionReference reference) => null;

            public bool HasInteraction(InteractionReference reference) => false;
        }

        private ushort Index(string reagentId) => _substances.Registry.IndexOf(reagentId);
    }
}
