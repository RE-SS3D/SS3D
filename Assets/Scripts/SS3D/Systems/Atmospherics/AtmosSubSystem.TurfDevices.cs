using System.Collections.Generic;

namespace SS3D.Systems.Atmospherics
{
    public sealed partial class AtmosSubSystem
    {
        private readonly List<IAtmosTurfDevice> _turfDevices = new() { new AtmosCondensation() }; // Decisions 68, 70

        /// <summary>Server: ticks <paramref name="device"/> every atmos tick until it unregisters.</summary>
        public void RegisterTurfDevice(IAtmosTurfDevice device)
        {
            if (device != null && !_turfDevices.Contains(device))
                _turfDevices.Add(device);
        }

        public void UnregisterTurfDevice(IAtmosTurfDevice device) => _turfDevices.Remove(device);

        private void TickTurfDevices()
        {
            for (int i = _turfDevices.Count - 1; i >= 0; i--)
            {
                if (i < _turfDevices.Count)
                    _turfDevices[i].ServerTick(LedgerSite, AtmosConstants.TickInterval);
            }
        }
    }
}
