using System;
using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Cargo.Bounties;
using SS3D.Systems.Comms;
using SS3D.Systems.Economy;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Rounds;
using UnityEngine;

namespace SS3D.Systems.Cargo
{
    /// <summary>
    /// The universal scanner (cargo.md §7, /tg/ <c>obj/item/universal_scanner</c>), Cargo's hand tool. Used in the hand, it
    /// switches between two jobs. As an export scanner it says what a thing and everything in it would sell for. As a sales
    /// tagger it sticks a barcode on a wrapped parcel, which pays whoever's ID it has registered part of the price when Cargo
    /// sells the parcel. A barcode takes a slip of its paper, and a sheet loads more.
    /// Held aimed (<see cref="IAimedTool"/>) as the light replacer is, it works on what is clicked, which shows green where it
    /// can and red where not, and the throw key switches its job. Not aimed, a click does what it would without it, and the
    /// scan is in the menu.
    /// </summary>
    public sealed class UniversalScanner : InteractionTargetNetworkBehaviour, IInteractionSourceExtension, IExamineContentProvider,
        IAimedTool, IAimMarker
    {
        /// <summary>/tg/ <c>paper_count</c>, <c>max_paper_count</c> and what one sheet adds.</summary>
        public const int StartingPaper = 10;
        public const int MaxPaper = 20;
        public const int PaperPerSheet = 10;

        /// <summary>/tg/ <c>cut_max</c>, half the price; the menu goes down from it a tenth at a time.</summary>
        public const int MaxCutPercent = 50;
        private const int CutStep = 10;

        /// <summary>Aimed, a click scans, over opening, storing, machine screens and a crate's paperwork; not aimed it comes after them all.</summary>
        private const int AimedPriority = 94;
        private const int CarriedPriority = 1;

        private const string FeedHeader = "Universal Scanner";

        /// <summary>/tg/ <c>terminal_select.ogg</c>: it found a price.</summary>
        private const string SelectSound = "049f520adeba10241a3aedf55a2404f8";

        /// <summary>/tg/ <c>ping.ogg</c> and <c>click.ogg</c>.</summary>
        private const string PingSound = "9a9c018cb648483fbd461526d38d5d41";
        private const string ClickSound = "d33a6569f4704e6c8a05c4f7162a315f";

        [SerializeField]
        [Tooltip("The prices it reads: the same table the cargo shuttle sells by.")]
        private ExportCatalog _prices;

        private readonly SyncVar<bool> _tagging = new();
        private readonly SyncVar<int> _paper = new(StartingPaper);
        private readonly SyncVar<int> _cutPercent = new(MaxCutPercent);
        private readonly SyncVar<uint> _payee = new();
        private readonly SyncVar<string> _payeeName = new(string.Empty);

        private Verb[] _verbs;
        private Item _item;

        // The owner's aim, ahead of the stance the server goes by.
        private bool _aimed;

        /// <summary>It sticks barcodes; otherwise it reads prices.</summary>
        public bool IsTagging => _tagging.Value;

        public int PaperCount => _paper.Value;

        public int CutPercent => _cutPercent.Value;

        /// <summary>The crew record its barcodes pay; zero before an ID is registered.</summary>
        public uint Payee => _payee.Value;

        private Item Item => _item != null ? _item : _item = GetComponent<Item>();

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            _verbs ??= new Verb[]
            {
                new UseVerb("mode", 20, InteractionIcons.Configure, () => IsTagging ? "Switch to export scanner" : "Switch to sales tagger",
                    InHand, _ => ServerSetTagging(!IsTagging)),
                new MenuVerb("register", 19, InteractionIcons.Type, () => "Register your ID card",
                    e => InHand(e) && IsTagging, e => ServerRegister(BodyOf(e))),
                new MenuVerb("clear", 18, InteractionIcons.Discard, () => "Clear the registered account",
                    e => InHand(e) && IsTagging && Payee != 0, e => ServerClear(BodyOf(e))),
                new MenuVerb("cut", 17, InteractionIcons.Transfer, () => $"Change the payout ({CutPercent}%)",
                    e => InHand(e) && IsTagging, e => ServerNextCut(BodyOf(e))),
                new Verb("paper", 63, InteractionIcons.ContainerStore, () => "Load paper",
                    e => PaperIn(e) != null && (InHand(e) || InteractionExtensions.RangeCheck(e)), e => ServerLoad(PaperIn(e), BodyOf(e))),
            };

        public void GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
            bool aimed = _aimed || AimHold.IsRaised(context);
            GameObject offered = null;
            foreach (IInteractionTarget target in targets)
            {
                GameObject thing = ScannableOf(target as Component);
                if (thing == null || thing == gameObject || thing == offered)
                {
                    continue;
                }

                Verb verb = VerbFor(thing, aimed ? AimedPriority : CarriedPriority);
                if (verb.CanInteract(context.WithTarget(target)))
                {
                    offered = thing; // once for each object, however many of its parts can be used
                    interactions.Add(new InteractionEntry(target, verb));
                }
            }

            if (aimed && offered == null)
            {
                // A click that misses doesn't put the scanner down.
                interactions.Add(InteractionEntry.SourceOnly(new Verb("miss", AimedPriority, InteractionIcons.Search,
                    () => IsTagging ? "Nothing to tag" : "Nothing to scan", InHand, _ => { })));
            }
        }

        void IAimedTool.SetAimed(bool aimed) => _aimed = aimed;

        void IAimedTool.ServerTurn(bool flip) => ServerSetTagging(!IsTagging);

        bool IAimMarker.TryMark(GameObject hovered, out bool ready)
        {
            ready = false;
            GameObject thing = _aimed && hovered != null ? ScannableOf(hovered.transform) : null;
            if (thing == null || thing == gameObject)
            {
                return false;
            }

            // Aimed, so it is in this owner's own selected hand.
            InteractionController holder = InteractionController.Local;
            Hand hand = holder != null && holder.TryGetComponent(out Hands hands) ? hands.SelectedHand : null;
            IInteractionTarget target = thing.GetComponentInChildren<IInteractionTarget>();
            ready = hand != null && target != null
                && InteractionExtensions.RangeCheck(new InteractionEvent(hand.GetActiveTool(), target))
                && (!IsTagging || TagRefusal(thing) == null);
            return true;
        }

        void IExamineContentProvider.AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            sections?.Add(new ExamineSection(IsTagging
                ? ExamineText.Get(ExamineCargoKeys.ScannerTags, ExamineCargoKeys.ScannerTagsFallback)
                : ExamineText.Get(ExamineCargoKeys.ScannerScans, ExamineCargoKeys.ScannerScansFallback), ExamineBand.Close));
            sections?.Add(new ExamineSection(
                ExamineText.Get(ExamineCargoKeys.ScannerPaper, ExamineCargoKeys.ScannerPaperFallback, PaperCount, MaxPaper), ExamineBand.Close));
            if (IsTagging)
            {
                sections?.Add(new ExamineSection(Payee != 0
                    ? ExamineText.Get(ExamineCargoKeys.ScannerPays, ExamineCargoKeys.ScannerPaysFallback, CutPercent, _payeeName.Value)
                    : ExamineText.Get(ExamineCargoKeys.ScannerNobody, ExamineCargoKeys.ScannerNobodyFallback), ExamineBand.Close));
            }
        }

        public void ServerSetTagging(bool tagging)
        {
            if (this.RefuseOnClient()) return;
            _tagging.Value = tagging;
            DisposalEffects.Play(ClickSound, transform.position);
            Tell(GetComponentInParent<HumanInventory>(), tagging ? "Sales tagger mode enabled." : "Export scanner mode enabled.");
        }

        /// <summary>Server: what <paramref name="thing"/> and all in it would sell for now, told to whoever scans it.</summary>
        public ExportReport ServerScan(GameObject thing, HumanInventory user)
        {
            if (this.RefuseOnClient()) return null;
            RoundSubSystem rounds = SubSystems.GetOrNull<RoundSubSystem>();
            ExportMarket.Shared.Sync(rounds != null ? rounds.RoundId : 0, rounds != null ? rounds.CurrentTimerSeconds : 0, _prices.Rows);
            ExportReport report = new();
            ExportAppraiser.Appraise(thing, _prices, ExportMarket.Shared.Copy(), report);

            string name = NameOf(thing);
            string value = report.HadContents
                ? report.Total > 0 ? $"Scanned {name} and its contents, total value: {report.Total} credits." : $"Scanned {name} and its contents, no export values."
                : report.Total > 0 ? $"Scanned {name}, value: {report.Total} credits." : $"Scanned {name}, no export value.";
            Tell(user, value);
            if (report.Total > 0)
            {
                DisposalEffects.Play(SelectSound, transform.position);
            }

            if (thing.TryGetComponent(out ISaleTagged tagged) && tagged.SalePayee != 0)
            {
                Tell(user, $"Export barcode detected! This parcel, upon export, will pay out to {tagged.SalePayeeName}, "
                    + $"with a {Mathf.RoundToInt(tagged.SaleCut * 100f)}% split to them (part of the value above).");
            }

            if (thing.TryGetComponent(out BountyCube cube) && cube.ServerScan(user) is { } tip)
            {
                Tell(user, tip);
            }

            return report;
        }

        /// <summary>Server: sticks a barcode on <paramref name="thing"/>, if it is a package, that pays the registered account.</summary>
        public bool ServerTag(GameObject thing, HumanInventory user)
        {
            if (this.RefuseOnClient()) return false;
            string refusal = TagRefusal(thing);
            if (refusal != null)
            {
                Tell(user, refusal);
                return false;
            }

            _paper.Value--;
            thing.GetComponent<ISaleTagged>().ServerTagForSale(Payee, _payeeName.Value, CutPercent / 100f);
            DisposalEffects.Play(ClickSound, transform.position);
            Tell(user, $"You attach a barcode. {_payeeName.Value} gets {CutPercent}% when Cargo sells it.");
            return true;
        }

        /// <summary>Server: its barcodes pay the account of the ID card <paramref name="user"/> carries.</summary>
        public bool ServerRegister(HumanInventory user)
        {
            if (this.RefuseOnClient()) return false;
            if (!AccessCredentialResolver.TryResolveBoundRecord(user, out CrewRecordId record, out _)
                || !SubSystems.TryGet(out EconomySubSystem economy) || !economy.Bank.TryGetAccount(record, out BankAccount account))
            {
                Tell(user, "This ID card has no account registered!");
                return false;
            }

            _payee.Value = record.Value;
            _payeeName.Value = account.HolderName;
            DisposalEffects.Play(PingSound, transform.position);
            Tell(user, "Registered your ID card. Tag a wrapped item to put a barcode on it.");
            return true;
        }

        private void ServerClear(HumanInventory user)
        {
            _payee.Value = 0;
            _payeeName.Value = string.Empty;
            Tell(user, "You clear the registered account.");
        }

        private void ServerNextCut(HumanInventory user)
        {
            _cutPercent.Value = CutPercent > CutStep ? CutPercent - CutStep : MaxCutPercent;
            Tell(user, $"{CutPercent}% profit will be received if a package with a barcode is sold.");
        }

        private void ServerLoad(Item sheet, HumanInventory user)
        {
            if (PaperCount >= MaxPaper)
            {
                Tell(user, "Its paper supply is full.");
                return;
            }

            _paper.Value = Mathf.Min(MaxPaper, PaperCount + PaperPerSheet);
            ItemLifecycle.ServerDelete(sheet);
            Tell(user, PaperCount >= MaxPaper ? "Its paper supply is now full." : $"You refill its paper supply, you have {PaperCount} left.");
        }

        /// <summary>Why it can't put a barcode on <paramref name="thing"/>, or null when it can.</summary>
        private string TagRefusal(GameObject thing) =>
            !thing.TryGetComponent(out ISaleTagged parcel) || !parcel.CanTagForSale ? "Wrap it first: a barcode only goes on a package."
            : parcel.SalePayee != 0 ? "This package already has a barcode attached!"
            : Payee == 0 ? "Register an ID card first!"
            : PaperCount <= 0 ? "It's out of paper!"
            : null;

        /// <summary>What it can point at: an item, or something that can be stood on the cargo shuttle.</summary>
        private static GameObject ScannableOf(Component part)
        {
            if (part == null)
            {
                return null;
            }

            Item item = part.GetComponentInParent<Item>();
            if (item != null)
            {
                return item.gameObject;
            }

            Draggable piece = part.GetComponentInParent<Draggable>();
            return piece != null ? piece.gameObject : null;
        }

        private Verb VerbFor(GameObject thing, int priority) => IsTagging
            ? new Verb("tag", priority, InteractionIcons.Type, () => "Attach barcode",
                e => thing != null && Reaches(e, thing), e => ServerTag(thing, BodyOf(e)))
            : new Verb("scan", priority, InteractionIcons.Search, () => "Scan for export value",
                e => thing != null && Reaches(e, thing), e => ServerScan(thing, BodyOf(e)));

        private static bool Reaches(InteractionEvent interactionEvent, GameObject thing) =>
            (thing.TryGetComponent(out Item item) && HeldItems.IsItemInActorHands(interactionEvent.Source, item))
            || InteractionExtensions.RangeCheck(interactionEvent);

        private bool InHand(InteractionEvent interactionEvent) => HeldItems.IsItemInActorHands(interactionEvent?.Source, Item);

        private static Item PaperIn(InteractionEvent interactionEvent)
        {
            Item held = HeldItems.GetHeldItem(interactionEvent);
            return held != null && held.TryGetComponent(out SS3D.Systems.Paper.Paper paper) && paper.IsFlat ? held : null;
        }

        private static HumanInventory BodyOf(InteractionEvent interactionEvent) => interactionEvent.Source.GetActorComponent<HumanInventory>();

        private static string NameOf(GameObject thing)
        {
            if (thing.TryGetComponent(out Item item))
            {
                return "the " + item.Name.ToLowerInvariant();
            }

            IExaminable examinable = thing.GetComponentInChildren<IExaminable>();
            string name = examinable != null ? new ExamineContentResolver().Resolve(examinable).Name : null;
            return string.IsNullOrEmpty(name) ? "it" : "the " + name.ToLowerInvariant();
        }

        private static void Tell(HumanInventory user, string text)
        {
            NetworkConnection connection = user != null ? user.Owner : null;
            SubSystems.GetOrNull<CommsSubSystem>()?.SendPrivateFeed(connection, FeedHeader, text);
        }

        /// <summary>One thing the scanner does. Its <c>variant</c> tells it from the others on the wire.</summary>
        private class Verb : IInteraction
        {
            private readonly string _variant;
            private readonly string _icon;
            private readonly Func<string> _name;
            private readonly Func<InteractionEvent, bool> _offered;
            private readonly Action<InteractionEvent> _serverDo;

            public Verb(string variant, int priority, string icon, Func<string> name, Func<InteractionEvent, bool> offered,
                Action<InteractionEvent> serverDo)
            {
                _variant = variant;
                Priority = priority;
                _icon = icon;
                _name = name;
                _offered = offered;
                _serverDo = serverDo;
            }

            public InteractionId Id => InteractionId.Of(GetType(), _variant);

            public int Priority { get; }

            public string GetName(InteractionEvent interactionEvent) => _name();

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Get(_icon);

            public bool CanInteract(InteractionEvent interactionEvent) => _offered(interactionEvent);

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (CanInteract(interactionEvent))
                {
                    _serverDo(interactionEvent);
                }

                return false;
            }
        }

        private sealed class UseVerb : Verb, IUseInteraction
        {
            public UseVerb(string variant, int priority, string icon, Func<string> name, Func<InteractionEvent, bool> offered,
                Action<InteractionEvent> serverDo)
                : base(variant, priority, icon, name, offered, serverDo)
            {
            }
        }

        private sealed class MenuVerb : Verb, IMenuOnlyInteraction
        {
            public MenuVerb(string variant, int priority, string icon, Func<string> name, Func<InteractionEvent, bool> offered,
                Action<InteractionEvent> serverDo)
                : base(variant, priority, icon, name, offered, serverDo)
            {
            }
        }
    }
}
