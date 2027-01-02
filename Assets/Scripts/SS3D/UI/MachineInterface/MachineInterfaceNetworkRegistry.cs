#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections.Generic;

namespace SS3D.UI.MachineInterface
{
    public static class MachineInterfaceNetworkRegistry
    {
        private static readonly Dictionary<Type, INetworkSnapshotHandler> Handlers = new();

        static MachineInterfaceNetworkRegistry()
        {
            Register<ApcInterfaceSnapshot>(
                GetApcInterfaceId,
                ApcInterfaceSnapshotMapper.ToViewModel);
            Register<SmesInterfaceSnapshot>(
                GetSmesInterfaceId,
                SmesInterfaceSnapshotMapper.ToViewModel);
            Register<VendingInterfaceSnapshot>(
                GetVendingInterfaceId,
                VendingInterfaceSnapshotMapper.ToViewModel);
            Register<IdConsoleInterfaceSnapshot>(
                GetIdConsoleInterfaceId,
                IdConsoleInterfaceSnapshotMapper.ToViewModel);
            Register<PumpInterfaceSnapshot>(
                GetPumpInterfaceId,
                PumpInterfaceSnapshotMapper.ToViewModel);
            Register<FilterInterfaceSnapshot>(
                snapshot => snapshot.InterfaceId,
                FilterInterfaceSnapshotMapper.ToViewModel);
            Register<MixerInterfaceSnapshot>(
                snapshot => snapshot.InterfaceId,
                MixerInterfaceSnapshotMapper.ToViewModel);
            Register<CanisterInterfaceSnapshot>(
                snapshot => snapshot.InterfaceId,
                CanisterInterfaceSnapshotMapper.ToViewModel);
            Register<DisposalUnitInterfaceSnapshot>(
                snapshot => snapshot.InterfaceId,
                DisposalUnitInterfaceSnapshotMapper.ToViewModel);
            Register<GravityGeneratorInterfaceSnapshot>(
                snapshot => snapshot.InterfaceId,
                GravityGeneratorInterfaceSnapshotMapper.ToViewModel);
            Register<GeneratorInterfaceSnapshot>(
                snapshot => snapshot.InterfaceId,
                GeneratorInterfaceSnapshotMapper.ToViewModel);
            Register<ReagentDispenserInterfaceSnapshot>(
                snapshot => snapshot.InterfaceId,
                ReagentDispenserInterfaceSnapshotMapper.ToViewModel);
            Register<ChemicalHeaterInterfaceSnapshot>(
                snapshot => snapshot.InterfaceId,
                ChemicalHeaterInterfaceSnapshotMapper.ToViewModel);
            Register<ChemMasterInterfaceSnapshot>(
                snapshot => snapshot.InterfaceId,
                ChemMasterInterfaceSnapshotMapper.ToViewModel);
            Register<DestinationTaggerInterfaceSnapshot>(
                snapshot => snapshot.InterfaceId,
                DestinationTaggerInterfaceSnapshotMapper.ToViewModel);
            Register<HandLabelerInterfaceSnapshot>(
                snapshot => snapshot.InterfaceId,
                HandLabelerInterfaceSnapshotMapper.ToViewModel);
            Register<PhotocopierInterfaceSnapshot>(
                snapshot => snapshot.InterfaceId,
                PhotocopierInterfaceSnapshotMapper.ToViewModel);
            Register<GasAnalyzerInterfaceSnapshot>(
                snapshot => snapshot.InterfaceId,
                GasAnalyzerInterfaceSnapshotMapper.ToViewModel);
            Register<PlantAnalyzerInterfaceSnapshot>(
                snapshot => snapshot.InterfaceId,
                PlantAnalyzerInterfaceSnapshotMapper.ToViewModel);
            Register<SeedExtractorInterfaceSnapshot>(
                snapshot => snapshot.InterfaceId,
                SeedExtractorInterfaceSnapshotMapper.ToViewModel);
            Register<BiogeneratorInterfaceSnapshot>(
                snapshot => snapshot.InterfaceId,
                BiogeneratorInterfaceSnapshotMapper.ToViewModel);
            Register<MeterInterfaceSnapshot>(
                snapshot => snapshot.InterfaceId,
                MeterInterfaceSnapshotMapper.ToViewModel);
            Register<AirAlarmInterfaceSnapshot>(
                GetAirAlarmInterfaceId,
                AirAlarmInterfaceSnapshotMapper.ToViewModel);
            Register<ScrubberInterfaceSnapshot>(
                GetScrubberInterfaceId,
                ScrubberInterfaceSnapshotMapper.ToViewModel);
            Register<VentInterfaceSnapshot>(
                GetVentInterfaceId,
                VentInterfaceSnapshotMapper.ToViewModel);
            Register<OperativeUplinkSnapshot>(
                snapshot => snapshot.InterfaceId,
                OperativeUplinkSnapshotMapper.ToViewModel);
            Register<HealthScanSnapshot>(
                snapshot => snapshot.InterfaceId,
                HealthScanSnapshotMapper.ToViewModel);
            Register<WirePanelSnapshot>(
                snapshot => snapshot.InterfaceId,
                WirePanelSnapshotMapper.ToViewModel);
            Register<MachinePanelInterfaceSnapshot>(
                snapshot => snapshot.InterfaceId,
                MachinePanelInterfaceSnapshotMapper.ToViewModel);
            Register<SupermatterMonitorSnapshot>(
                snapshot => snapshot.InterfaceId,
                SupermatterMonitorSnapshotMapper.ToViewModel);
            Register<CommsConsoleSnapshot>(
                snapshot => snapshot.InterfaceId,
                CommsConsoleSnapshotMapper.ToViewModel);
        }

        public static void DispatchOpen<TSnapshot>(
            MachineInterfaceSubSystem subsystem,
            TSnapshot snapshot,
            IMachineInterfaceClientBridge bridge)
            where TSnapshot : struct
        {
            if (!Handlers.TryGetValue(typeof(TSnapshot), out INetworkSnapshotHandler handler))
            {
                return;
            }

            subsystem.OpenFromNetwork(
                handler.GetInterfaceId(snapshot),
                handler.ToViewModel(snapshot),
                bridge);
        }

        public static void DispatchRefresh<TSnapshot>(MachineInterfaceSubSystem subsystem, TSnapshot snapshot)
            where TSnapshot : struct
        {
            if (!Handlers.TryGetValue(typeof(TSnapshot), out INetworkSnapshotHandler handler))
            {
                return;
            }

            subsystem.RefreshFromNetwork(handler.GetInterfaceId(snapshot), handler.ToViewModel(snapshot));
        }

        private static string GetVendingInterfaceId(VendingInterfaceSnapshot snapshot) => snapshot.InterfaceId;

        private static string GetIdConsoleInterfaceId(IdConsoleInterfaceSnapshot snapshot) => snapshot.InterfaceId;

        private static string GetApcInterfaceId(ApcInterfaceSnapshot snapshot) => snapshot.InterfaceId;

        private static string GetSmesInterfaceId(SmesInterfaceSnapshot snapshot) => snapshot.InterfaceId;

        private static string GetPumpInterfaceId(PumpInterfaceSnapshot snapshot) => snapshot.InterfaceId;

        private static string GetAirAlarmInterfaceId(AirAlarmInterfaceSnapshot snapshot) => snapshot.InterfaceId;

        private static string GetScrubberInterfaceId(ScrubberInterfaceSnapshot snapshot) => snapshot.InterfaceId;

        private static string GetVentInterfaceId(VentInterfaceSnapshot snapshot) => snapshot.InterfaceId;

        /// <summary>A panel in another assembly adds its own snapshot with this, as it adds its look to <see cref="MachineInterfaceRegistry"/>.</summary>
        public static void Register<TSnapshot>(
            Func<TSnapshot, string> getInterfaceId,
            Func<TSnapshot, IMachineInterfaceViewModel> toViewModel)
            where TSnapshot : struct
        {
            Handlers[typeof(TSnapshot)] = new NetworkSnapshotHandler(
                snapshot => getInterfaceId((TSnapshot)snapshot),
                snapshot => toViewModel((TSnapshot)snapshot));
        }
    }
}
