using System.Collections.Generic;
using SS3D.Core;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Chemistry
{
    /// <summary>
    /// The ChemMaster (/tg/ <c>chem_master.dm</c>; chemistry §10): packs its vessel's contents into pills, one bottle of up to
    /// ten a run, or into reagent bottles. Each reagent has a switch; what is off stays in the vessel, which is how a mix is
    /// separated. A run makes one every <see cref="ChemMasterRules.SecondsEach"/> and ends early, keeping what is made, when it
    /// is stopped, loses power or its vessel, or its pill bottle is taken.
    /// </summary>
    public sealed class ChemMaster : VesselMachine
    {
        // Bottles come out in rows of four on its tray, this far apart in metres.
        private const float BottleGap = 0.075f;
        private const int BottlesInARow = 4;

        [SerializeField]
        [Tooltip("Where what it makes comes out.")]
        private Transform _output;

        [SerializeField]
        private ObjectAssetReference _pill;

        [SerializeField]
        private ObjectAssetReference _pillBottle;

        [SerializeField]
        private ObjectAssetReference _bottle;

        // Server: the reagents switched off; one that hasn't been seen yet is on.
        private readonly HashSet<ushort> _off = new();
        private int _pillSize = 1;
        private int _bottleSize = 1;
        private float _elapsed;
        private AttachedContainer _pills;

        /// <summary>Server: it makes bottles rather than pills.</summary>
        public bool Bottles { get; private set; }

        /// <summary>Server: the picked size, an index into <see cref="ChemMasterRules.Sizes"/>.</summary>
        public int SizeIndex => Bottles ? _bottleSize : _pillSize;

        public int EachMl => ChemMasterRules.Sizes(Bottles)[SizeIndex];

        /// <summary>Server: how many this run makes; 0 when it isn't running.</summary>
        public int Planned { get; private set; }

        public int Made { get; private set; }

        public bool IsMaking => Planned > 0;

        /// <summary>Server: how many a run would make now.</summary>
        public int Count => Vessel != null ? ChemMasterRules.Count(ChemMasterRules.PickedMl(Vessel.Entries, _off), EachMl) : 0;

        /// <summary>Server: the reagent its label would name.</summary>
        public ushort MainReagent => Vessel != null ? ChemMasterRules.MainReagent(Vessel.Entries, _off) : ReagentRegistry.None;

        public bool IsPicked(ushort reagent) => !_off.Contains(reagent);

        public bool ServerTogglePick(ushort reagent)
        {
            if (!CanWriteState || IsMaking || Vessel == null || Vessel.GetVolume(reagent) <= 0f)
            {
                return false;
            }

            if (!_off.Remove(reagent))
            {
                _off.Add(reagent);
            }

            return true;
        }

        public bool ServerSetBottles(bool bottles)
        {
            if (!CanWriteState || IsMaking)
            {
                return false;
            }

            Bottles = bottles;
            return true;
        }

        public bool ServerSetSize(int index)
        {
            if (!CanWriteState || IsMaking || index < 0 || index >= ChemMasterRules.Sizes(Bottles).Count)
            {
                return false;
            }

            if (Bottles)
            {
                _bottleSize = index;
            }
            else
            {
                _pillSize = index;
            }

            return true;
        }

        public bool ServerStart()
        {
            int count = Count;
            if (!CanWriteState || !IsPowered || IsMaking || count <= 0)
            {
                return false;
            }

            Planned = count;
            Made = 0;
            _elapsed = 0f;
            _pills = null;
            Power.isIdle = false;
            return true;
        }

        public void ServerStop()
        {
            if (CanWriteState)
            {
                Planned = 0;
                _pills = null;
                Power.isIdle = true;
            }
        }

        public override void OnStopServer()
        {
            ServerStop();
            base.OnStopServer();
        }

        protected override void ServerPowerTick(float seconds)
        {
            if (!IsMaking)
            {
                return;
            }

            if (!IsPowered || Vessel == null)
            {
                ServerStop();
                return;
            }

            _elapsed += seconds;
            while (IsMaking && _elapsed >= ChemMasterRules.SecondsEach)
            {
                _elapsed -= ChemMasterRules.SecondsEach;
                if (!MakeOne() || ++Made >= Planned)
                {
                    ServerStop();
                }
            }
        }

        protected override void OnVesselChanged(SubstanceContainer old, SubstanceContainer now)
        {
            _off.Clear();
            if (IsMaking)
            {
                ServerStop();
            }
        }

        private bool MakeOne()
        {
            if (!SubSystems.TryGet(out ItemSubSystem items) || ChemMasterRules.PickedMl(Vessel.Entries, _off) + SubstanceConstants.VolumeEpsilonMl < EachMl
                || (!Bottles && Made > 0 && !IsPillBottleHere()))
            {
                return false;
            }

            ushort reagent = MainReagent;
            if (!Bottles && _pills == null)
            {
                _pills = items.SpawnItemAtRest(_pillBottle.Id, _output.position).GetComponentInChildren<AttachedContainer>();
            }

            Vector3 at = _output.position;
            if (Bottles)
            {
                at += ((_output.right * (Made % BottlesInARow)) + (_output.forward * (Made / BottlesInARow))) * BottleGap;
            }

            Item made = items.SpawnItemAtRest((Bottles ? _bottle : _pill).Id, at, 0f, isLogged: false);
            if (!made.TryGetComponent(out SubstanceContainer into) || !ChemMasterRules.ServerFill(Vessel, _off, EachMl, into))
            {
                ItemLifecycle.ServerDelete(made);
                return false;
            }

            Label(made, reagent);
            if (!Bottles)
            {
                _pills.AddItem(made);
                Label(_pills.GetComponentInParent<Item>(), reagent);
            }

            return true;
        }

        private void Label(Component made, ushort reagent)
        {
            if (made != null && made.TryGetComponent(out ChemLabel label))
            {
                label.ServerSet(reagent, EachMl);
            }
        }

        // Taken off its shelf, the pills no longer go in it.
        private bool IsPillBottleHere()
        {
            Item bottle = _pills != null ? _pills.GetComponentInParent<Item>() : null;
            return bottle != null && bottle.Container == null;
        }
    }
}
