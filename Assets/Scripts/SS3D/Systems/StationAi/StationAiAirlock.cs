using SS3D.Systems.Engineering;
using SS3D.Systems.Furniture;
using SS3D.Systems.Furniture.FireSafety;
using SS3D.Systems.IdAccess;
using UnityEngine;

namespace SS3D.Systems.StationAi
{
    /// <summary>Server: the AI's line to one airlock. It needs no card, and is stopped by whatever stops the motors.</summary>
    public sealed class StationAiAirlock : IStationAiDoor
    {
        /// <summary>Long enough to walk through.</summary>
        private const float FirelockSeconds = 6f;

        private readonly AirLockOpener _opener;
        private readonly MachineWiring _wiring;
        private readonly AirLockAccessGate _gate;
        private readonly string _user;

        public StationAiAirlock(AirLockOpener opener, string user)
        {
            _opener = opener;
            _wiring = opener.GetComponent<MachineWiring>();
            _gate = opener.GetComponent<AirLockAccessGate>();
            _user = user;
        }

        // A door that was taken down is gone (Unity's null), like one whose wire is cut.
        public bool IsLinked => _opener && (!_wiring || _wiring.AiLinked);
        public bool HasPower => _opener && _opener.IsPowered;
        public bool IsOpen => _opener && _opener.IsOpen;
        public bool IsBolted => _opener && _opener.IsBolted;
        public bool IsWelded => _opener && _opener.IsWelded;
        public bool IsSealed => _opener && _opener.IsSealed;
        public bool BoltsAnswer => _wiring && _wiring.BoltsAnswer;

        // The open wire's pulse works the door for anyone, shuts it again after its delay, and toggles, so only when shut.
        public void Open()
        {
            if (!_opener.IsOpen) _opener.ServerPulseOpen();
        }

        public void LiftFirelock() => Firelock.ServerLiftAround(_opener, FirelockSeconds);

        public void Close() => _opener.ServerCloseFromInteraction();

        public void SetBolted(bool bolted) => _wiring.ServerSetBolted(bolted);

        public void LogUse()
        {
            if (!_gate || _gate.AuthLogDevice?.AuthLog == null) return;
            _gate.AuthLogDevice.AuthLog.Append(new AuthLogEntry(Time.timeAsDouble, _gate.AuthLogDevice.DeviceId,
                new CrewRecordId(CrewRecordId.None), _user, _gate.ResolveRequiredAccess(), passed: true));
        }
    }
}
