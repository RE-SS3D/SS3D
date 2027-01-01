using System.Collections.Generic;
using System.Globalization;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.Generated;
using SS3D.Data.Persistence;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Audio;
using SS3D.Systems.Computers;
using SS3D.Systems.Electricity;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Cargo.Market
{
    /// <summary>
    /// Makes a station computer a terminal of the galactic materials market (cargo.md §7b, /tg/ <c>materials_market</c>): the
    /// Materials market app is on it and up when it is turned on, and a stack of sheets used on it becomes a
    /// <see cref="StockBlock"/>. A mapper sets it.
    /// </summary>
    [RequireComponent(typeof(ComputerDevice))]
    public sealed class MarketTerminal : InteractionTargetNetworkBehaviour, IEditableSetup, IExamineContentProvider
    {
        private readonly SyncVar<bool> _isTerminal = new();

        private BasicPowerConsumer _powerConsumer;

        public bool IsTerminal => _isTerminal.Value;

        string IPersistentSetup.SetupKey => "computer.market";

        string IEditableSetup.SetupTitle => "Materials market";

        string IPersistentSetup.CaptureSetup() => IsTerminal ? JsonUtility.ToJson(Describe()) : null;

        void IPersistentSetup.RestoreSetup(string json)
        {
            if (this.RefuseOnClient()) return;
            ServerSet(!string.IsNullOrEmpty(json) && JsonUtility.FromJson<TerminalSetup>(json).terminal);
        }

        object IEditableSetup.DescribeSetup() => Describe();

        bool IEditableSetup.ShowsSetupField(string field) => true;

        void IEditableSetup.ApplyEditedSetup(object setup)
        {
            if (this.RefuseOnClient()) return;
            ServerSet(((TerminalSetup)setup).terminal);
        }

        /// <summary>Server: makes it a market terminal, or an ordinary computer again.</summary>
        public void ServerSet(bool terminal)
        {
            if (this.RefuseOnClient()) return;
            _isTerminal.Value = terminal;
            GetComponent<ComputerDevice>().ServerDedicate(MaterialsMarketApp.AppId, terminal);
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            new IInteraction[] { new SellSheetsInteraction(this) };

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (IsTerminal)
            {
                sections.Add(new ExamineSection(ExamineText.Get(ExamineCargoKeys.MarketTerminal, ExamineCargoKeys.MarketTerminalFallback)));
            }
        }

        /// <summary>Server: turns the whole stack into a stock block at the price of now. Null, telling <paramref name="actor"/> why, when it can't.</summary>
        public StockBlock ServerMakeBlock(Item sheets, NetworkObject actor)
        {
            if (this.RefuseOnClient()) return null;
            MarketGood good = ExportMarket.Shared.Materials.FindSheet(sheets.Asset != null ? sheets.Asset.Id : null);
            string problem = !PowerGate.IsPowered(_powerConsumer, NullConsumerPolicy.Allow) ? ActionMessageKeys.MarketNoPower
                : IsAlloy(sheets) ? ActionMessageKeys.MarketAlloy
                : good == null || good.Price <= 0 ? ActionMessageKeys.MarketWorthless
                : null;
            SubSystems.TryGet(out ActionMessageSubSystem messages);
            if (problem != null)
            {
                messages?.Warn(problem, actor);
                return null;
            }

            Item made = SubSystems.TryGet(out ItemSubSystem items)
                ? items.SpawnItemAtRest(Items.StockBlock, transform.position + (transform.forward * 0.75f), transform.eulerAngles.y)
                : null;
            if (made == null || !made.TryGetComponent(out StockBlock block))
            {
                return null;
            }

            block.ServerFill(good, sheets.StackCount);
            messages?.Tell(ActionMessageKeys.MarketBlock, actor, (good.Price * sheets.StackCount).ToString("#,0", CultureInfo.InvariantCulture));
            ItemLifecycle.ServerDelete(sheets);
            ConsoleAudio.ServerPlay(ConsoleAudio.SynthYes, transform.position);
            return block;
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            _powerConsumer = GetComponent<BasicPowerConsumer>();
        }

        private static bool IsAlloy(Item sheets) =>
            sheets.Asset != null && sheets.Asset.Id is Items.SteelReinforcedSheet or Items.GlassReinforcedSheet;

        private TerminalSetup Describe() => new() { terminal = IsTerminal };

        [System.Serializable]
        private sealed class TerminalSetup
        {
            [SetupField("Market terminal")]
            public bool terminal;
        }

        /// <summary>Clicking the terminal with sheets in hand sells them all.</summary>
        private sealed class SellSheetsInteraction : IInteraction, IHeldItemInteraction
        {
            private readonly MarketTerminal _terminal;

            public SellSheetsInteraction(MarketTerminal terminal) => _terminal = terminal;

            /// <summary>Above working the computer (60).</summary>
            public int Priority => 61;

            public string GetName(InteractionEvent interactionEvent) => "Make a stock block";

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Get(InteractionIcons.Give);

            public bool CanInteract(InteractionEvent interactionEvent) =>
                _terminal != null && _terminal.IsTerminal
                && interactionEvent.Source is Item held && held.TryGetComponent(out SheetMaterial _)
                && interactionEvent.Source.GetRootSource() is Hand
                && InteractionExtensions.RangeCheck(interactionEvent);

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (CanInteract(interactionEvent) && _terminal.IsServerInitialized)
                {
                    _terminal.ServerMakeBlock(interactionEvent.Source as Item, InteractionActor.Of(interactionEvent));
                }

                return false;
            }
        }
    }
}
