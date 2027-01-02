using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Cargo.Market
{
    /// <summary>
    /// Sheets sold on the materials market (cargo.md §7b, /tg/ <c>stock_block</c>): the cargo shuttle takes it to CentCom like the
    /// sheets it was made of. For three minutes it is worth what they were when it was made, and from then on what the market says.
    /// </summary>
    [RequireComponent(typeof(Item))]
    public sealed class StockBlock : NetworkActor, IExamineContentProvider
    {
        /// <summary>/tg/ <c>value_warning</c> and <c>become_liquid</c>.</summary>
        public const float WarningSeconds = 90f;
        public const float LiquidSeconds = 180f;

        [SerializeField]
        private MeshRenderer _shown;

        [SerializeField]
        [Tooltip("Locked, turning liquid, liquid.")]
        private Material[] _looks;

        private readonly SyncVar<string> _material = new(string.Empty);
        private readonly SyncVar<int> _sheets = new();
        private readonly SyncVar<int> _price = new();
        private readonly SyncVar<byte> _phase = new();

        private float _age;

        private enum Phase : byte
        {
            Locked = 0,
            Turning = 1,
            Liquid = 2,
        }

        /// <summary>Server: the price table's line for what it was made of; null for a block nobody made.</summary>
        public ExportRow Material { get; private set; }

        public int Sheets => _sheets.Value;

        private Phase State => (Phase)_phase.Value;

        /// <summary>Server: makes it of so many sheets of <paramref name="good"/>, at what they cost now.</summary>
        public void ServerFill(MarketGood good, int sheets)
        {
            if (this.RefuseOnClient()) return;
            Material = good.Row;
            _material.Value = good.Row.MaterialName;
            _sheets.Value = sheets;
            _price.Value = good.Price;
        }

        /// <summary>Server: what a sheet of it goes for.</summary>
        public float PriceOn(ExportMarket market) => State == Phase.Liquid ? market.PriceOf(Material, Material.Price) : _price.Value;

        void IExamineContentProvider.AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (Sheets == 0)
            {
                return;
            }

            sections.Add(new ExamineSection(State == Phase.Liquid
                ? ExamineText.Get(ExamineCargoKeys.StockLiquid, ExamineCargoKeys.StockLiquidFallback)
                : ExamineText.Get(ExamineCargoKeys.StockLocked, ExamineCargoKeys.StockLockedFallback)));
            sections.Add(new ExamineSection(ExamineText.Get(ExamineCargoKeys.StockWorth, ExamineCargoKeys.StockWorthFallback,
                Sheets * _price.Value, Sheets, _material.Value)));
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            _phase.OnChange += (_, _, _) => ApplyLook();
        }

        private void Update()
        {
            if (!IsServerInitialized || Material == null)
            {
                return;
            }

            _age += Time.deltaTime;
            if (State == Phase.Locked && _age >= WarningSeconds)
            {
                ServerTurn(Phase.Turning, ActionMessageKeys.StockTurning);
            }
            else if (State == Phase.Turning && _age >= LiquidSeconds)
            {
                ServerTurn(Phase.Liquid, ActionMessageKeys.StockLiquid);
            }

            if (State == Phase.Liquid)
            {
                _price.Value = (int)PriceOn(ExportMarket.Shared);
            }
        }

        private void ServerTurn(Phase phase, string line)
        {
            if (this.RefuseOnClient()) return;
            _phase.Value = (byte)phase;
            ApplyLook();
            if (SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Narrate(line, null, NetworkObject, null, ActionVisibility.Public);
            }
        }

        private void ApplyLook()
        {
            if (_shown != null && _phase.Value < _looks.Length)
            {
                _shown.sharedMaterial = _looks[_phase.Value];
            }
        }
    }
}
