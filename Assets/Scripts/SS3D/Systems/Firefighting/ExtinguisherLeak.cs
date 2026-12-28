using System;
using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Canisters;
using SS3D.Systems.Audio;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Firefighting
{
    /// <summary>
    /// A fire extinguisher's holes (design/atmospherics.md §5): its water sprays out of them, cooling the tile it is on as a
    /// spray does, and loose it flies about on them (<see cref="PunctureJets"/>). The server owns the holes; clients see the jets.
    /// A whole one does nothing each tick. <c>ExtinguisherDamageLink</c> on the damage side feeds it.
    /// </summary>
    [RequireComponent(typeof(FireExtinguisher))]
    public sealed class ExtinguisherLeak : NetworkBehaviour, IAtmosTurfDevice, IGasLeakVfxSource, IAmbientLoopState,
        IPunctureJet, IExamineContentProvider
    {
        private const string ExamineLeaking = "examine.extinguisher.leaking";
        private const string ExamineBurst = "examine.extinguisher.burst";
        private const string ExamineHoled = "examine.extinguisher.holed";

        private readonly SyncList<CanisterHole> _holes = new();
        private readonly SyncVar<bool> _burst = new();

        private FireExtinguisher _extinguisher;
        private Item _item;
        private Rigidbody _body;
        private bool _registered;

        /// <summary>Water on its way out, short of a whole unit, and what has gone since it last cooled the air.</summary>
        private float _leaked;
        private int _sinceCooled;

        public event Action OnLeakChanged;

        public bool IsBurst => _burst.Value;

        public IReadOnlyList<CanisterHole> Holes => _holes;

        public float GaugeKpa => _burst.Value ? 0f : ExtinguisherLeakRules.GaugeKpa(_extinguisher.Water);

        public Rigidbody JetBody => _body;

        public float JetKilograms => _item.Weight;

        /// <summary>Water, which jets as a pale mist.</summary>
        public byte Gas => GasCanister.NoGas;

        public float ValveFlow => 0f;

        // From the synced water and holes: nothing more to send.
        public float LeakFlow => _burst.Value || _holes.Count == 0 || _extinguisher.Water <= 0
            ? 0f
            : Mathf.Lerp(0.1f, 1f, _extinguisher.Water / (float)ExtinguisherSpray.MaxWater);

        public Transform ValveNozzle => transform;

        public float JetScale => 0.45f;

        public Vector3 BurstOffset => Vector3.zero;

        public bool IsLoopRunning => LeakFlow > 0f;

        private void Awake()
        {
            _extinguisher = GetComponent<FireExtinguisher>();
            _item = GetComponent<Item>();
            _body = GetComponent<Rigidbody>();
            _burst.OnChange += (_, _, _) => OnLeakChanged?.Invoke();
            _holes.OnChange += (_, _, _, _, _) => OnLeakChanged?.Invoke();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            OnLeakChanged?.Invoke();
        }

        public override void OnStopServer()
        {
            if (_registered && SubSystems.TryGet(out AtmosSubSystem atmos))
            {
                atmos.UnregisterTurfDevice(this);
                atmos.PunctureJets.Remove(this);
            }

            _registered = false;
            base.OnStopServer();
        }

        /// <summary>Server: a round or blade got through the bottle here.</summary>
        public void ServerPuncture(Vector3 worldPoint, Vector3 worldNormal)
        {
            if (_burst.Value || _holes.Count >= ExtinguisherLeakRules.MaxHoles || !CanWrite())
                return;

            _holes.Add(new CanisterHole
            {
                LocalPoint = transform.InverseTransformPoint(worldPoint),
                LocalNormal = transform.InverseTransformDirection(worldNormal).normalized,
            });

            if (!_registered && IsServerInitialized && SubSystems.TryGet(out AtmosSubSystem atmos))
            {
                atmos.RegisterTurfDevice(this);
                atmos.PunctureJets.Add(this);
                _registered = true;
            }
        }

        /// <summary>Server: the bottle gave way; the rest of its water goes at once and it can't be filled again.</summary>
        public void ServerBurst()
        {
            if (_burst.Value || !CanWrite())
                return;

            _burst.Value = true;
            _extinguisher.ServerLoseWater(ExtinguisherSpray.MaxWater);
            if (NetworkObject != null && NetworkObject.IsSpawned && SubSystems.TryGet(out AudioSubSystem audio))
                audio.PlayAudioSource(AudioType.Sfx, CanisterAudioTrackIds.Burst, WorldPosition(), null, false, 0.7f, 1.1f, 1.5f, 20f);
        }

        /// <summary>Atmos tick, once it is holed: lets its water out.</summary>
        public void ServerTick(AtmosLedgerSite cells, float deltaTime)
        {
            if (_burst.Value)
                return;

            _leaked += ExtinguisherLeakRules.Rate(_extinguisher.Water, _holes.Count) * deltaTime;
            int units = Mathf.Min(Mathf.FloorToInt(_leaked), _extinguisher.Water);
            if (units <= 0)
                return;

            _leaked -= units;
            _extinguisher.ServerLoseWater(units);
            _sinceCooled += units;
            if (_sinceCooled < ExtinguisherSpray.WaterPerSpray || cells?.Simulation == null)
                return;

            _sinceCooled = 0;
            Vector3 at = WorldPosition();
            ExtinguisherSpray.Cool(cells, VesselAir.TileFor(cells.Simulation, TileMaps.TileUnder(at), at));
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (_burst.Value)
                sections.Add(new ExamineSection(ExamineText.Get(ExamineBurst, "The bottle is <k=danger>ruptured</k>.")));
            else if (IsLoopRunning)
                sections.Add(new ExamineSection(ExamineText.Get(ExamineLeaking, "Water is <k=danger>hissing</k> out of a hole in it.")));
            else if (_holes.Count > 0)
                sections.Add(new ExamineSection(ExamineText.Get(ExamineHoled, "There's a <k=warn>hole</k> in it.")));
        }

        private Vector3 WorldPosition() => _item.Container != null ? _item.Container.transform.position : transform.position;

        // Never write synced state on a pure client, but allow EditMode and unspawned.
        private bool CanWrite() => NetworkObject == null || !NetworkObject.IsSpawned || IsServerInitialized;
    }
}
