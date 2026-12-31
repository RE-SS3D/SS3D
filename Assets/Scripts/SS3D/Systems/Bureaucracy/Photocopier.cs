using System;
using System.Collections;
using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Comms;
using SS3D.Systems.Economy;
using SS3D.Systems.Electricity;
using SS3D.Systems.Entities;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Furniture.TrashRoom;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Liquids;
using SS3D.Systems.Paper;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Bureaucracy
{
    /// <summary>
    /// The photocopier (paper.md §9, /tg/ <c>obj/machinery/photocopier</c>): copies the written sheet in its tray, and prints
    /// <see cref="BlankForms"/>, a sheet of its paper and an eighth of a toner charge each. The first sheet of a job is free and
    /// each more costs credits from the presser's account; a job nobody can pay for is scrapped. Paper, toner and the original go
    /// in by hand; the rest is its window's.
    /// </summary>
    public sealed class Photocopier : InteractionTargetNetworkBehaviour, IStorageAccessGate, IEmaggable, IFrameBuiltMachine, IMachineStock,
        IStructuralBreak, IExamineContentProvider
    {
        /// <summary>/tg/ <c>MAX_COPIES_AT_ONCE</c>.</summary>
        public const int MaxCopies = 10;

        /// <summary>/tg/ <c>PHOTOCOPIER_FEE</c>, for each sheet after a job's first.</summary>
        public const int FeePerCopy = 5;

        /// <summary>Sheets for each grade of its matter bin, and what a mapped one starts with.</summary>
        public const int SheetsPerBinGrade = 30;

        private const float TonerPerSheet = 0.125f;
        private const float SecondsPerSheet = 5f;
        private const float OilSpilledMl = 100f;
        /// <summary>Metres ahead of its middle, past its front.</summary>
        private const float FrontOutput = 0.55f;
        private const int ItemPriority = 63;

        private const string FeedHeader = "Photocopier";

        /// <summary>/tg/ <c>printer.ogg</c>.</summary>
        private const string PrintSound = "8789ef674da54ba9a4b29d4f1adefb9a";

        [SerializeField]
        [Tooltip("The hidden 1x1 slot for the sheet being copied.")]
        private AttachedContainer _tray;

        [SerializeField]
        [Tooltip("The hidden 1x1 slot for the toner cartridge.")]
        private AttachedContainer _tonerSlot;

        [SerializeField]
        [Tooltip("Where printed sheets come out.")]
        private Transform _output;

        private readonly SyncVar<int> _sheets = new();
        private readonly SyncVar<bool> _emagged = new();
        private readonly SyncVar<bool> _hasOriginal = new();

        private readonly List<Item> _made = new();
        private MachinePowerConsumer _power;
        private IMachineParts _parts;
        private IInteraction[] _verbs;
        private bool _packed;

        /// <summary>Server: the number the window shows changed (paper, toner, the tray, the job).</summary>
        public event Action Changed;

        /// <summary>The slots are worked from the machine and its window only.</summary>
        public bool AllowsStorageAccess => false;

        public bool Emagged => _emagged.Value;

        public int Sheets => _sheets.Value;

        public int MaxSheets => SheetsPerBinGrade * Grade(StockPartFamily.MatterBin);

        /// <summary>Server: copies one press makes.</summary>
        public int Copies { get; private set; } = 1;

        /// <summary>Server: sheets the job under way still has to make, of <see cref="JobSize"/>; none when idle.</summary>
        public int JobLeft { get; private set; }

        public int JobSize { get; private set; }

        public bool IsBusy => JobSize > 0;

        public TonerCartridge Toner => SingleSlotOps.ItemIn<TonerCartridge>(_tonerSlot);

        /// <summary>The sheet in its tray, or null.</summary>
        public Paper.Paper Original => SingleSlotOps.ItemIn<Paper.Paper>(_tray);

        private MachinePowerConsumer Power => _power != null ? _power : _power = GetComponent<MachinePowerConsumer>();

        private bool IsWorking => PowerGate.IsPowered(Power, NullConsumerPolicy.Allow);

        private float SheetSeconds => Mathf.Max(0.5f, SecondsPerSheet - Grade(StockPartFamily.ScanningModule));

        private float SheetToner => TonerPerSheet / (1 + Grade(StockPartFamily.MicroLaser));

        public override void OnStartServer()
        {
            base.OnStartServer();
            _parts = GetComponentInChildren<IMachineParts>(true);
            _tray.OnContentsChanged += HandleSlotChanged;
            _tonerSlot.OnContentsChanged += HandleSlotChanged;
            if (Power != null)
            {
                Power.IsIdle = true;
            }

            StartCoroutine(StockNextFrame());
        }

        public override void OnStopServer()
        {
            _tray.OnContentsChanged -= HandleSlotChanged;
            _tonerSlot.OnContentsChanged -= HandleSlotChanged;
            base.OnStopServer();
        }

        /// <summary>Server: one finished from a frame starts with no paper and no toner.</summary>
        public void ServerBuiltFromFrame(List<Item> frameParts) => _packed = true;

        public void ServerReleaseStock(List<Item> released)
        {
            if (this.RefuseOnClient()) return;
            for (; _sheets.Value > 0; _sheets.Value--)
            {
                Item sheet = SpawnSheet();
                if (sheet == null)
                {
                    break;
                }

                released.Add(sheet);
            }
        }

        /// <summary>Server: damage destroyed it. Its paper, the sheet in its tray and the emptied cartridge are left in the spill.</summary>
        void IStructuralBreak.ServerBrokenByDamage()
        {
            SpillToner();
            ServerReleaseStock(new List<Item>());
            TakeOut(Original, null);
            TakeOut(Toner, null);
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            _verbs ??= new IInteraction[]
            {
                new MachineVerb("toner", ItemPriority, InteractionIconLookup.Get(InteractionIcons.ContainerStore), () => "Put in the toner",
                    e => ServerPutToner(HeldItems.GetHeldItem(e), BodyOf(e)), e => Holds<TonerCartridge>(e)),
                new MachineVerb("paper", ItemPriority, InteractionIconLookup.Get(InteractionIcons.ContainerStore), () => "Put in the paper",
                    e => ServerPutPaper(HeldItems.GetHeldItem(e), BodyOf(e)), e => Holds<Paper.Paper>(e)),
                new MachineVerb("bin", ItemPriority, InteractionIconLookup.Get(InteractionIcons.Fill), () => "Fill with paper",
                    e => ServerFill(HeldItems.GetHeldItem(e), BodyOf(e)), HoldsBin),
            };

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (_hasOriginal.Value)
            {
                sections?.Add(new ExamineSection(ExamineText.Get(ExamineCargoKeys.CopierTray, ExamineCargoKeys.CopierTrayFallback), ExamineBand.Close));
            }

            sections?.Add(new ExamineSection(ExamineText.Get(ExamineCargoKeys.CopierPaper, ExamineCargoKeys.CopierPaperFallback), ExamineBand.Close));
        }

        public void ServerSetCopies(int copies)
        {
            if (this.RefuseOnClient()) return;
            Copies = Mathf.Clamp(copies, 1, MaxCopies);
            Changed?.Invoke();
        }

        /// <summary>Server: a blank sheet joins its paper; a written one lies in the tray to be copied.</summary>
        public bool ServerPutPaper(Item item, HumanInventory user)
        {
            if (this.RefuseOnClient()) return false;
            if (item == null || !item.TryGetComponent(out Paper.Paper paper))
            {
                return false;
            }

            if (!paper.IsFlat)
            {
                Tell(user, "Flatten the paper first!");
                return false;
            }

            if (IsBlank(paper))
            {
                if (Sheets >= MaxSheets)
                {
                    Tell(user, "It can't hold any more paper!");
                    return false;
                }

                ItemLifecycle.ServerDelete(item);
                _sheets.Value++;
                Tell(user, "Paper inserted.");
                Changed?.Invoke();
                return true;
            }

            if (Original != null)
            {
                Tell(user, "The scanner tray is occupied!");
                return false;
            }

            if (!SingleSlotOps.Insert(_tray, item))
            {
                return false;
            }

            Tell(user, "Copy object inserted.");
            return true;
        }

        /// <summary>Server: every blank sheet of a paper bin that fits.</summary>
        public int ServerFill(Item bin, HumanInventory user)
        {
            if (this.RefuseOnClient()) return 0;
            if (bin == null || !bin.TryGetComponent(out PaperStack stack))
            {
                return 0;
            }

            if (Sheets >= MaxSheets)
            {
                Tell(user, "It can't hold any more paper!");
                return 0;
            }

            List<Item> blanks = new();
            foreach (Item sheet in stack.Container.Items)
            {
                if (Sheets + blanks.Count < MaxSheets && sheet != null && sheet.TryGetComponent(out Paper.Paper paper) && IsBlank(paper))
                {
                    blanks.Add(sheet);
                }
            }

            foreach (Item sheet in blanks)
            {
                stack.Container.RemoveItem(sheet);
                ItemLifecycle.ServerDelete(sheet);
            }

            _sheets.Value += blanks.Count;
            Tell(user, blanks.Count == 0 ? "The paper bin has no blank paper!" : $"{blanks.Count} paper inserted.");
            Changed?.Invoke();
            return blanks.Count;
        }

        public bool ServerPutToner(Item cartridge, HumanInventory user)
        {
            if (this.RefuseOnClient()) return false;
            if (Toner != null)
            {
                Tell(user, "There's another cartridge inside!");
                return false;
            }

            if (!SingleSlotOps.Insert(_tonerSlot, cartridge))
            {
                return false;
            }

            Tell(user, "Cartridge inserted.");
            return true;
        }

        /// <summary>Server: the cartridge out into <paramref name="hand"/>, or beside the machine. Not during a job.</summary>
        public bool ServerEjectToner(Hand hand, HumanInventory user)
        {
            if (this.RefuseOnClient()) return false;
            if (IsBusy)
            {
                Tell(user, "The printer is busy!");
                return false;
            }

            return TakeOut(Toner, hand);
        }

        /// <summary>Server: the original out, which ends a job copying it.</summary>
        public bool ServerEjectOriginal(Hand hand)
        {
            if (this.RefuseOnClient()) return false;
            return TakeOut(Original, hand);
        }

        /// <summary>Server: copies the sheet in the tray, both sides.</summary>
        public bool ServerCopy(HumanInventory user)
        {
            if (this.RefuseOnClient()) return false;
            Paper.Paper original = Original;
            if (original == null)
            {
                return false;
            }

            return StartJob(user, sheet => Original == original && CopyOnto(original, sheet));
        }

        /// <summary>Server: prints a blank form.</summary>
        public bool ServerPrint(int formIndex, HumanInventory user)
        {
            if (this.RefuseOnClient()) return false;
            if (!BlankForms.TryGet(formIndex, out BlankForm form))
            {
                return false;
            }

            return StartJob(user, sheet =>
            {
                List<List<CanvasOp>> pages = BlankForms.Print(form, PaperSettings.Get().PrintFont);
                for (int side = 0; side < pages.Count; side++)
                {
                    sheet.ServerPrint(side, pages[side]);
                }

                sheet.ServerSetTitle($"Paper - '{form.Name}'");
                return true;
            });
        }

        public bool ServerEmag()
        {
            if (this.RefuseOnClient()) return false;
            if (Emagged)
            {
                return false;
            }

            _emagged.Value = true;
            Sparks.ServerEmit(transform.position + (Vector3.up * 0.8f), this);
            return true;
        }

        private bool StartJob(HumanInventory user, Func<NetworkedCanvas, bool> print)
        {
            if (!IsWorking)
            {
                return false;
            }

            if (IsBusy)
            {
                Tell(user, "The printer is busy!");
                return false;
            }

            TonerCartridge toner = Toner;
            if (toner == null)
            {
                Tell(user, "No toner cartridge found. Aborting.");
                return false;
            }

            // Rounded, or eight sheets' worth of eighths falls short of a charge.
            int inked = Mathf.FloorToInt((toner.Charges / SheetToner) + 0.001f);
            int count = Mathf.Min(Copies, inked, Sheets);
            if (count < Copies)
            {
                string missing = inked < Copies ? "toner" : "paper";
                Tell(user, count > 0 ? $"Not enough {missing} to perform the full operation." : $"Not enough {missing} to perform the operation.");
                if (count <= 0)
                {
                    return false;
                }
            }

            StartCoroutine(RunJob(count, user, print));
            return true;
        }

        private IEnumerator RunJob(int count, HumanInventory user, Func<NetworkedCanvas, bool> print)
        {
            JobSize = count;
            JobLeft = count;
            _made.Clear();
            SetIdle(false);
            Changed?.Invoke();
            while (JobLeft > 0)
            {
                DisposalEffects.Play(PrintSound, transform.position);
                yield return new WaitForSeconds(SheetSeconds);
                if (!IsWorking || !MakeOne(print))
                {
                    break;
                }

                JobLeft--;
                Changed?.Invoke();
            }

            Settle(user);
            JobSize = 0;
            JobLeft = 0;
            SetIdle(true);
            Changed?.Invoke();
        }

        private bool MakeOne(Func<NetworkedCanvas, bool> print)
        {
            TonerCartridge toner = Toner;
            if (toner == null || Sheets <= 0)
            {
                return false;
            }

            Item sheet = SpawnSheet();
            if (sheet == null)
            {
                return false;
            }

            if (!sheet.TryGetComponent(out NetworkedCanvas canvas) || !print(canvas))
            {
                ItemLifecycle.ServerDelete(sheet);
                return false;
            }

            _sheets.Value--;
            toner.ServerUse(SheetToner);
            _made.Add(sheet);
            return true;
        }

        /// <summary>The job is over: whoever ran it pays for all but one, or loses the lot.</summary>
        private void Settle(HumanInventory user)
        {
            if (_made.Count == 0)
            {
                Tell(user, "Failed to copy object!");
                return;
            }

            int price = (_made.Count - 1) * FeePerCopy;
            if (price > 0 && !Emagged && !Charge(user, price))
            {
                Tell(user, "Failed to charge bank account. Scrapping copies.");
                foreach (Item sheet in _made)
                {
                    if (sheet != null)
                    {
                        ItemLifecycle.ServerDelete(sheet);
                    }
                }
            }

            _made.Clear();
        }

        private static bool Charge(HumanInventory user, int price) =>
            AccessCredentialResolver.TryResolveBoundRecord(user, out CrewRecordId record, out _)
            && SubSystems.TryGet(out EconomySubSystem economy)
            && economy.ServerTryCharge(record, price, Department.Civilian, "Photocopies");

        private bool CopyOnto(Paper.Paper original, NetworkedCanvas sheet)
        {
            bool low = Toner.IsLow;
            NetworkedCanvas from = original.Canvas;
            for (int side = 0; side < from.SideCount; side++)
            {
                sheet.ServerPrint(side, BlankForms.Photocopy(from.GetOps(side), low));
            }

            sheet.ServerSetTitle(from.Title);
            return true;
        }

        /// <summary>Where things come out: the chute on its side, or its front where something solid stands at the chute.</summary>
        private Vector3 OutputPoint()
        {
            Vector3 chute = _output.position;
            Vector3 middle = new(chute.x, transform.position.y + 0.55f, chute.z);
            foreach (Collider found in Physics.OverlapBox(middle, new Vector3(0.12f, 0.4f, 0.12f), transform.rotation,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (!found.transform.IsChildOf(transform) && found.GetComponentInParent<Item>() == null
                    && found.GetComponentInParent<Entity>() == null)
                {
                    return transform.TransformPoint(new Vector3(0f, _output.localPosition.y, FrontOutput));
                }
            }

            return chute;
        }

        private Item SpawnSheet()
        {
            if (!SubSystems.TryGet(out ItemSubSystem items))
            {
                return null;
            }

            // Not quite square on each other, so a job's sheets show as several.
            Vector2 slip = UnityEngine.Random.insideUnitCircle * 0.02f;
            Vector3 at = OutputPoint() + new Vector3(slip.x, 0.002f * (_made.Count + 1), slip.y);
            return items.SpawnItemAtRest(Items.Paper, at, _output.eulerAngles.y + UnityEngine.Random.Range(-6f, 6f), isLogged: false);
        }

        private bool TakeOut(Component held, Hand hand)
        {
            if (held == null || !held.TryGetComponent(out Item item))
            {
                return false;
            }

            if (hand != null && SingleSlotOps.TakeInto(held, hand))
            {
                return true;
            }

            ItemLifecycle.ServerReleaseToWorld(item, OutputPoint() + (Vector3.up * 0.03f), Quaternion.identity, onSurface: true);
            return true;
        }

        /// <summary>A mapped one starts stocked; whatever was in it when the map was saved comes back with it.</summary>
        private IEnumerator StockNextFrame()
        {
            yield return null;
            if (_packed)
            {
                yield break;
            }

            _sheets.Value = SheetsPerBinGrade;
            if (Toner == null && SubSystems.TryGet(out ItemSubSystem items))
            {
                items.SpawnItemInContainer(Items.TonerCartridge, _tonerSlot);
            }

            Changed?.Invoke();
        }

        /// <summary>/tg/ <c>atom_break</c>: its ink runs out on the floor.</summary>
        private void SpillToner()
        {
            TonerCartridge toner = Toner;
            if (toner == null || toner.Charges <= 0f)
            {
                return;
            }

            toner.ServerUse(toner.Charges);
            ushort oil = CoreReagents.Oil;
            if (oil != ReagentRegistry.None && SubSystems.TryGet(out FloorLiquidSubSystem liquids))
            {
                liquids.Moves.Pour(transform.position, MatterSite.External(MatterAccount.Supply), oil, OilSpilledMl * 0.001f);
            }
        }

        private void HandleSlotChanged(AttachedContainer container, Item oldItem, Item newItem, ContainerChangeType type)
        {
            _hasOriginal.Value = SingleSlotOps.ItemIn<Paper.Paper>(_tray, type == ContainerChangeType.Remove ? oldItem : null) != null;
            Changed?.Invoke();
        }

        private void SetIdle(bool idle)
        {
            if (Power != null)
            {
                Power.IsIdle = idle;
            }
        }

        private int Grade(StockPartFamily family) => Mathf.Max(1, _parts != null ? _parts.TierSum(family) : 1);

        private static bool IsBlank(Paper.Paper paper)
        {
            for (int side = 0; side < paper.Canvas.SideCount; side++)
            {
                if (!paper.Canvas.IsBlank(side))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool Holds<T>(InteractionEvent interactionEvent)
            where T : Component
        {
            Item held = HeldItems.GetHeldItem(interactionEvent);
            return held != null && held.TryGetComponent(out T _);
        }

        private static bool HoldsBin(InteractionEvent interactionEvent)
        {
            Item held = HeldItems.GetHeldItem(interactionEvent);
            return held != null && held.TryGetComponent(out PaperStack stack) && !stack.IsBundle;
        }

        private static HumanInventory BodyOf(InteractionEvent interactionEvent) => interactionEvent.Source.GetActorComponent<HumanInventory>();

        private static void Tell(HumanInventory user, string text)
        {
            NetworkConnection connection = user != null ? user.Owner : null;
            SubSystems.GetOrNull<CommsSubSystem>()?.SendPrivateFeed(connection, FeedHeader, text);
        }
    }
}
