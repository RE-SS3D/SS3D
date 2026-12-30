using System;
using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core.Behaviours;
using SS3D.Data.Persistence;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Interactions;
using SS3D.Systems.Electricity;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Furniture.TrashRoom
{
    /// <summary>Which side of a <see cref="StackingMachine"/> its stacks come out of. Saved, so the numbers stay.</summary>
    public enum StackerSide : byte
    {
        Front = 0,
        Left = 1,
        Right = 2,
    }

    /// <summary>
    /// The stacking machine (/tg/ <c>mineral/stacking_machine</c>, design disposal.md "The trash room"): takes the sheets a belt
    /// brings, keeps count by kind and lets out a full stack as soon as it has one, in front or to the side a mapper picked
    /// (/tg/ <c>output_dir</c>). A <see cref="StackingConsole"/> lets out what is left over.
    /// </summary>
    [RequireComponent(typeof(MachineLink))]
    public sealed class StackingMachine : InteractionTargetNetworkBehaviour, IBeltFeeder, IEditableSetup, IStructuralBreak
    {
        /// <summary>/tg/ <c>stack_amt</c>.</summary>
        public const int FullStack = 50;

        private const float LookSeconds = 0.1f;
        private const float PressDrop = 0.24f;
        private const float PressSeconds = 0.5f;

        [SerializeField] private MachinePowerConsumer _power;

        /// <summary>The trigger box where a belt brings things in.</summary>
        [SerializeField] private BoxCollider _mouth;
        [SerializeField] private Transform _press;

        /// <summary>The lit stripe on its front, there while it is switched on and has power.</summary>
        [SerializeField] private GameObject _light;
        [SerializeField] private Transform _out;

        /// <summary>Server: every kind it has taken in, in that order, so a kind keeps its place (/tg/ <c>stack_list</c>).</summary>
        private readonly List<HeldSheets> _held = new();
        private readonly MachineSpot _spot = new();
        private float _nextLook;
        private float _nextPress;
        private float _pressedAt = float.NegativeInfinity;
        private bool _pressing;
        private readonly SyncVar<bool> _off = new();
        private IInteraction[] _interactions;
        private StackerSide _side;

        string IPersistentSetup.SetupKey => "stacker";

        string IEditableSetup.SetupTitle => "Stacking machine";

        public Vector3 FeedsAt => transform.position + (OutTurn * transform.forward);

        private Quaternion OutTurn => Quaternion.AngleAxis(
            _side == StackerSide.Left ? -90f : _side == StackerSide.Right ? 90f : 0f, Vector3.up);

        public override void OnStartServer()
        {
            base.OnStartServer();
            ConveyorBelt.ServerFeederChanged(this);
        }

        public override void OnStopServer()
        {
            ConveyorBelt.ServerFeederChanged(this);
            base.OnStopServer();
        }

        /// <summary>Its sheets are left where it stood.</summary>
        void IStructuralBreak.ServerBrokenByDamage()
        {
            foreach (HeldSheets sheets in _held)
            {
                MachineSheets.Drop(sheets.Asset, sheets.Count, transform.position, transform.eulerAngles.y);
                sheets.Count = 0;
            }
        }

        public bool IsOff => _off.Value;

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            _interactions ??= new IInteraction[]
            {
                new MachineUseVerb("switch", 30, InteractionIconLookup.Power, () => IsOff ? "Switch on" : "Switch off", _ => ServerSwitch(!IsOff)),
            };

        /// <summary>Server: switched off, it leaves the sheets on the belt; what it holds can still be let out.</summary>
        public void ServerSwitch(bool off)
        {
            if (this.RefuseOnClient()) return;
            _off.Value = off;
        }

        public bool IsPowered => _power.PowerStatus == PowerStatus.Powered;

        /// <summary>Server: what it has taken in, by kind; a kind that is all let out stays, at none.</summary>
        internal IReadOnlyList<HeldSheets> Held => _held;

        /// <summary>Server: lets out what it holds of a kind, its place in <see cref="Held"/>, a stack at most.</summary>
        public void ServerRelease(int kind)
        {
            if (this.RefuseOnClient() || !IsPowered || kind < 0 || kind >= _held.Count || _held[kind].Count <= 0) return;
            int count = Mathf.Min(FullStack, _held[kind].Count);
            _held[kind].Count -= count;
            MachineSheets.Drop(_held[kind].Asset, count, transform.position + (OutTurn * (_out.position - transform.position)),
                transform.eulerAngles.y);
            ServerPress();
        }

        /// <summary>Server: the piston comes down on what it takes in or lets out; one already moving finishes first.</summary>
        private void ServerPress()
        {
            if (Time.time >= _nextPress)
            {
                _nextPress = Time.time + PressSeconds;
                RpcPress();
            }
        }

        private void FixedUpdate()
        {
            if (!IsServerInitialized || Time.time < _nextLook)
            {
                return;
            }

            _nextLook = Time.time + LookSeconds;
            if (_off.Value || !IsPowered)
            {
                return;
            }

            _spot.Look(_mouth);
            foreach (Item item in _spot.Items)
            {
                if (item.Asset == null || !item.TryGetComponent(out SheetMaterial _))
                {
                    continue;
                }

                int kind = KindOf(item);
                _held[kind].Count += Mathf.Max(1, item.StackCount);
                ItemLifecycle.ServerDelete(item);
                ServerPress();
                while (_held[kind].Count >= FullStack)
                {
                    ServerRelease(kind);
                }
            }
        }

        private int KindOf(Item sheet)
        {
            int kind = _held.FindIndex(known => known.Asset == sheet.Asset.name);
            if (kind < 0)
            {
                kind = _held.Count;
                _held.Add(new HeldSheets { Asset = sheet.Asset.name, Name = sheet.Name });
            }

            return kind;
        }

        string IPersistentSetup.CaptureSetup() => _side == StackerSide.Front ? null : JsonUtility.ToJson(new StackerSetup { side = (byte)_side });

        void IPersistentSetup.RestoreSetup(string json) =>
            Set(string.IsNullOrEmpty(json) ? StackerSide.Front : (StackerSide)JsonUtility.FromJson<StackerSetup>(json).side);

        object IEditableSetup.DescribeSetup() => new StackerSetup { side = (byte)_side };

        bool IEditableSetup.ShowsSetupField(string field) => true;

        void IEditableSetup.ApplyEditedSetup(object setup) => Set((StackerSide)((StackerSetup)setup).side);

        private void Set(StackerSide side)
        {
            bool isRunning = IsSpawned && IsServerInitialized;
            if (isRunning)
            {
                ConveyorBelt.ServerFeederChanged(this);
            }

            _side = side;
            if (isRunning)
            {
                ConveyorBelt.ServerFeederChanged(this);
            }
        }

        [ObserversRpc(RunLocally = true)]
        private void RpcPress()
        {
            _pressedAt = Time.time;
            _pressing = true;
        }

        private void Update()
        {
            bool lit = !IsOff && IsPowered;
            if (_light != null && _light.activeSelf != lit)
            {
                _light.SetActive(lit);
            }

            if (!_pressing || _press == null)
            {
                return;
            }

            float through = (Time.time - _pressedAt) / PressSeconds;
            _pressing = through < 1f;
            _press.localPosition = new Vector3(0f, -PressDrop * Mathf.Sin(Mathf.Clamp01(through) * Mathf.PI), 0f);
        }

        /// <summary>One kind of sheet it has taken in.</summary>
        internal sealed class HeldSheets
        {
            public string Asset;

            /// <summary>What the console calls it.</summary>
            public string Name;
            public int Count;
        }

        [Serializable]
        private sealed class StackerSetup
        {
            [SetupField("Lets stacks out", Choices = typeof(StackerSide))]
            public byte side;
        }
    }
}
