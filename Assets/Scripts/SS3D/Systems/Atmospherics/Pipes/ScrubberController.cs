using SS3D.Core.Behaviours;
using SS3D.Data.Persistence;
using FishNet.Object.Synchronizing;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Audio;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// Pulls gas from the room into its line (/tg/ <c>vent_scrubber.dm</c>): the gases its filters pick, or everything while
    /// it siphons. In wide mode it draws on the tiles around it too, each at its full rate.
    /// </summary>
    public sealed class ScrubberController : AtmosPortControllerBase, IAmbientLoopState
    {
        private static readonly int ScrubActiveId = Animator.StringToHash("scrubActive");

        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int EmissionMapId = Shader.PropertyToID("_EmissionMap");

        /// <summary>The light's slot on the scrubber mesh, which the fan's clip blinks a dim blue while gas flows.</summary>
        private const int LightSlot = 1;

        /// <summary>Seconds lit and seconds dark in wide mode: quicker than the clip's half second.</summary>
        private const float WideBlinkSeconds = 0.2f;

        // Teal, as /tg/'s scrub_wide sprite.
        private static readonly Color WideEmission = new(0.2f, 2f, 2.4f, 1f);

        private readonly SyncVar<int> _flowRate = new(AtmosPortConstants.ScrubberNormalFlowRate);

        // Synced for its light; the panel reads its snapshot.
        private readonly SyncVar<bool> _wide = new();

        // A chamber intake takes every gas (a chamber's whole contents), where a room scrubber must leave air alone.
        [SerializeField]
        private bool _isAirIntake;

        private bool _filterO2;
        private bool _filterN2;
        private bool _filterCo2 = true;
        private bool _filterToxins;
        private bool _siphons;

        private MaterialPropertyBlock _lightBlock;
        private bool _lightLit;

        // Its own tile and the eight around it.
        private readonly TileCoord[] _reach = new TileCoord[ScrubberReach.MaxTiles];

        /// <summary>Takes every gas, whatever its filters say.</summary>
        public bool Siphons => _siphons;

        /// <summary>Draws on the tiles around it as well as its own.</summary>
        public bool IsWide => _wide.Value;

        public int FlowRate => _flowRate.Value;

        /// <summary>A chamber intake: takes every gas, so it belongs on a gas chamber, never in a room.</summary>
        public bool IsAirIntake => _isAirIntake;

        [System.Serializable]
        private sealed class ScrubberSetup : PortSetup
        {
            [SetupField("Flow rate", Min = 1, Max = AtmosPortConstants.ScrubberMaxFlowRate, Unit = "/ 10")]
            public int flowRate = AtmosPortConstants.ScrubberNormalFlowRate;

            [SetupField("Takes O₂")]
            public bool filterO2;

            [SetupField("Takes N₂")]
            public bool filterN2;

            [SetupField("Takes CO₂")]
            public bool filterCo2;

            [SetupField("Takes toxins")]
            public bool filterToxins;

            [SetupField("Siphons everything")]
            public bool siphons;

            [SetupField("Wide (3×3 tiles)")]
            public bool wide;
        }

        // A chamber intake already takes every gas.
        public override bool ShowsSetupField(string field) => !_isAirIntake || field != nameof(ScrubberSetup.siphons);

        /// <summary>The everyday settings <see cref="ServerApplyNormalSettings"/> gives this scrubber.</summary>
        protected override PortSetup DefaultSetup() => new ScrubberSetup
        {
            filterO2 = _isAirIntake,
            filterN2 = _isAirIntake,
            filterCo2 = true,
            filterToxins = _isAirIntake,
        };

        protected override PortSetup CurrentSetup() => new ScrubberSetup
        {
            enabled = IsEnabled,
            flowRate = _flowRate.Value,
            filterO2 = _filterO2,
            filterN2 = _filterN2,
            filterCo2 = _filterCo2,
            filterToxins = _filterToxins,
            siphons = _siphons,
            wide = _wide.Value,
        };

        protected override void ApplySetup(PortSetup setup)
        {
            base.ApplySetup(setup);
            if (setup is not ScrubberSetup scrubber)
                return;

            ServerSetFlowRate(scrubber.flowRate);
            ServerSetFilters(scrubber.filterO2, scrubber.filterN2, scrubber.filterCo2, scrubber.filterToxins);
            ServerSetSiphons(scrubber.siphons);
            ServerSetWide(scrubber.wide);
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            _wide.OnChange += HandleWideChanged;
        }

        protected override void OnDestroyed()
        {
            _wide.OnChange -= HandleWideChanged;
            base.OnDestroyed();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            RefreshWideLight();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            ServerApplyNormalSettings();
        }

        /// <summary>
        /// Back to this scrubber's everyday speed and filters.
        /// </summary>
        public void ServerApplyNormalSettings()
        {
            if (this.RefuseOnClient()) return;
            ServerApplyOrder(AirAlarmModeRules.ScrubbersIn(AirAlarmPresetMode.Filtering));
        }

        /// <summary>Everything an air alarm's mode sets but the switch. A chamber intake's filters always take every gas.</summary>
        public void ServerApplyOrder(ScrubberOrder order)
        {
            if (this.RefuseOnClient()) return;
            _flowRate.Value = order.FlowRate;
            ServerSetSiphons(order.Siphons);
            ServerSetWide(order.Wide);
            if (!order.Siphons)
                ServerSetFilters(o2: _isAirIntake, n2: _isAirIntake, co2: true, toxins: _isAirIntake || order.TakesToxins);
        }

        public static float GetRatedFlowMolesPerSecond(int flowRate)
        {
            float scale = Mathf.Clamp(flowRate, 1, AtmosPortConstants.ScrubberMaxFlowRate) / (float)AtmosPortConstants.ScrubberMaxFlowRate;
            return AtmosPortConstants.ScrubberRatedFlowMolesPerSecond * scale;
        }

        /// <summary>
        /// Moles a scrubber may take from one tile this tick. It pumps, so its line can stand up to
        /// <see cref="AtmosPortConstants.PortMaxDifferentialKpa"/> over the room, with the flow tapering to nothing there.
        /// </summary>
        public static float ComputeScrubMoles(float roomKpa, float lineKpa, float ratedMolesPerSecond, float deltaTime) =>
            ratedMolesPerSecond * deltaTime * Mathf.Clamp01((roomKpa - lineKpa + AtmosPortConstants.PortMaxDifferentialKpa) / AtmosPortConstants.PortMaxDifferentialKpa);

        public void GetFilterStates(
            out bool filterO2,
            out bool filterN2,
            out bool filterCo2,
            out bool filterToxins)
        {
            filterO2 = _filterO2;
            filterN2 = _filterN2;
            filterCo2 = _filterCo2;
            filterToxins = _filterToxins;
        }

        public void ServerSetFlowRate(int flowRate)
        {
            if (this.RefuseOnClient()) return;
            _flowRate.Value = Mathf.Clamp(flowRate, 1, AtmosPortConstants.ScrubberMaxFlowRate);
        }

        public void ServerSetSiphons(bool siphons)
        {
            if (this.RefuseOnClient()) return;
            _siphons = siphons;
        }

        public void ServerSetWide(bool wide)
        {
            if (this.RefuseOnClient()) return;
            _wide.Value = wide;
        }

        public void ServerToggleFilter(int filterIndex)
        {
            if (this.RefuseOnClient()) return;
            bool current = GetFilterEnabled(filterIndex);
            ServerSetFilter(filterIndex, !current);
        }

        public void ServerSetFilter(int filterIndex, bool enabled)
        {
            if (this.RefuseOnClient()) return;
            switch (filterIndex)
            {
                case 0:
                    _filterO2 = enabled;
                    break;
                case 1:
                    _filterN2 = enabled;
                    break;
                case 2:
                    _filterCo2 = enabled;
                    break;
                case 3:
                    _filterToxins = enabled;
                    break;
            }
        }

        public void ServerSetFilters(bool o2, bool n2, bool co2, bool toxins)
        {
            if (this.RefuseOnClient()) return;
            _filterO2 = o2;
            _filterN2 = n2;
            _filterCo2 = co2;
            _filterToxins = toxins;
        }

        public override TileLayer[] PipeLayers => AtmosDevicePipeResolver.ScrubberLayers;

        protected override bool RunPortTick(
            AtmosPipeSimulation pipeSimulation,
            AtmosSimulation turfSimulation,
            float deltaTime)
        {
            if (!TryGetConnectedNetwork(out GasPipeNetworkId networkId)
                || !pipeSimulation.Registry.TryGetNetwork(networkId, out GasPipeNetworkRecord network))
            {
                return false;
            }

            int tiles = 1;
            _reach[0] = OriginTile;
            if (_wide.Value)
                tiles = ScrubberReach.Collect(turfSimulation, OriginTile, _reach);

            bool movedAny = false;
            for (int i = 0; i < tiles; i++)
                movedAny |= ScrubTile(pipeSimulation, turfSimulation, networkId, network, _reach[i], deltaTime);

            return movedAny;
        }

        private bool ScrubTile(
            AtmosPipeSimulation pipeSimulation,
            AtmosSimulation turfSimulation,
            GasPipeNetworkId networkId,
            GasPipeNetworkRecord network,
            TileCoord turfCell,
            float deltaTime)
        {
            float budgetMoles = ComputeScrubMoles(
                turfSimulation.GetCellPressure(turfCell),
                network.GetPressure(AtmosConstants.DefaultGasCount),
                _isAirIntake ? AtmosPortConstants.AirIntakeRatedFlowMolesPerSecond : GetRatedFlowMolesPerSecond(_flowRate.Value),
                deltaTime);
            if (budgetMoles <= 0f)
                return false;

            bool movedAny = !_siphons && _filterCo2 && ScrubSmoke(pipeSimulation, turfSimulation, networkId, turfCell);
            ulong gases = SelectedGases(pipeSimulation.ToxicGases);
            int gasCount = pipeSimulation.GasTypeCount;
            float selected = 0f;
            for (int gasId = 0; gasId < gasCount; gasId++)
            {
                if ((gases & (1UL << gasId)) != 0UL
                    && turfSimulation.TryGetGasMoles(turfCell, new GasId((ushort)gasId), out float moles))
                {
                    selected += moles;
                }
            }

            if (selected <= 0f)
                return movedAny;

            // Each gas moves in proportion to its share of the tile, so an intake carries the mix it
            // sits in and a trace of CO₂ isn't starved by the air around it.
            float fraction = Mathf.Min(budgetMoles / selected, 1f);

            // A mask, not yield/IEnumerable: an iterator allocates per scrubber per tick.
            for (int gasId = 0; gasId < gasCount; gasId++)
            {
                if ((gases & (1UL << gasId)) != 0UL)
                    movedAny |= TryScrubGas(pipeSimulation, turfSimulation, networkId, turfCell, new GasId((ushort)gasId), fraction);
            }

            return movedAny;
        }

        // Tobacco smoke goes with the CO₂, but it clings: a scrubber that took it whole, as it does a trace of any other gas, would
        // clear a bar in seconds and no room could ever fill with it. A siphon takes it with everything else.
        private bool ScrubSmoke(AtmosPipeSimulation pipeSimulation, AtmosSimulation turfSimulation, GasPipeNetworkId networkId, TileCoord turfCell)
        {
            if (!turfSimulation.TryGetGasMoles(turfCell, AtmosConstants.TobaccoSmoke, out float smoke))
                return false;

            float share = smoke <= AtmosPortConstants.ScrubberSmokeTraceMoles
                ? 1f
                : AtmosPortConstants.ScrubberSmokeShare * _flowRate.Value / AtmosPortConstants.ScrubberNormalFlowRate;
            return TryScrubGas(pipeSimulation, turfSimulation, networkId, turfCell, AtmosConstants.TobaccoSmoke, share);
        }

        private ulong SelectedGases(ulong toxicGases)
        {
            if (_siphons)
                return ulong.MaxValue;

            ulong gases = _filterToxins ? toxicGases : 0UL;
            if (_filterO2)
                gases |= 1UL << AtmosConstants.Oxygen.Value;

            if (_filterN2)
                gases |= 1UL << AtmosConstants.Nitrogen.Value;

            if (_filterCo2)
                gases |= 1UL << AtmosConstants.CarbonDioxide.Value;

            return gases;
        }

        private static bool TryScrubGas(
            AtmosPipeSimulation pipeSimulation,
            AtmosSimulation turfSimulation,
            GasPipeNetworkId networkId,
            TileCoord turfCell,
            GasId gasId,
            float fraction)
        {
            return turfSimulation.TryGetGasMoles(turfCell, gasId, out float available)
                && available > 0f
                && pipeSimulation.TryTransferMoles(
                    networkId,
                    gasId,
                    available * fraction,
                    turfCell,
                    PipeTransferDirection.ToNetwork,
                    out float moved)
                && moved > 0f;
        }

        protected override void ApplyDeviceSpecificAnimatorState(bool flowing)
        {
            if (_animator == null)
                return;

            _animator.SetBool(ScrubActiveId, flowing);
        }

        private void HandleWideChanged(bool previous, bool next, bool asServer)
        {
            if (!asServer)
                RefreshWideLight();
        }

        /// <summary>Client: blinks the light teal while wide, and hands it back to the fan's clip otherwise.</summary>
        private void RefreshWideLight()
        {
            CancelInvoke(nameof(ToggleWideLight));
            _lightLit = false;
            if (_wide.Value)
                InvokeRepeating(nameof(ToggleWideLight), 0f, WideBlinkSeconds);
            else if (TryGetComponent(out MeshRenderer body))
                body.SetPropertyBlock(null, LightSlot);
        }

        private void ToggleWideLight()
        {
            _lightLit = !_lightLit && IsEnabled && IsPowered();
            PaintWideLight(_lightLit);
        }

        /// <summary>
        /// Over whichever material the fan's clip has in the slot: both get a plain white emission map, so the clip's own
        /// blink doesn't show through. Only wide scrubbers carry a block, which takes them out of the GPU Resident Drawer.
        /// </summary>
        private void PaintWideLight(bool lit)
        {
            if (!TryGetComponent(out MeshRenderer body) || body.sharedMaterials.Length <= LightSlot)
                return;

            _lightBlock ??= new MaterialPropertyBlock();
            _lightBlock.SetTexture(EmissionMapId, Texture2D.whiteTexture);
            _lightBlock.SetColor(EmissionColorId, lit ? WideEmission : Color.black);
            body.SetPropertyBlock(_lightBlock, LightSlot);
        }

        private bool GetFilterEnabled(int filterIndex)
        {
            return filterIndex switch
            {
                0 => _filterO2,
                1 => _filterN2,
                2 => _filterCo2,
                3 => _filterToxins,
                _ => false,
            };
        }

    }
}
