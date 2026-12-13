using SS3D.Data.Persistence;
using SS3D.Systems.Engineering;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// An airlock's map setup, set per door in the map editor and saved with the map (<see cref="IPersistentSetup"/>):
    /// whether it opens when someone walks up or only when used (owner, 2026-12-13: a door that opens only by clicking),
    /// and whether it starts open and bolted (owner hand test, 2026-12-13: /tg/ maps bolt doors open or shut). The
    /// prefab's <c>_opensOnApproach</c> is that flag's default, so the external airlock still starts click-only.
    /// </summary>
    [RequireComponent(typeof(AirLockOpener))]
    public sealed class AirlockSetup : MonoBehaviour, IEditableSetup
    {
        private const string BoltedField = "bolted";

        private AirLockOpener _opener;
        private MachineWiring _wiring;
        private bool _defaultOpensOnApproach;

        // True while the door stands open because its setup opened it. A door that is open only because someone is walking
        // through must not save as open, or it would load held open (independent review, PR #1783).
        private bool _openedBySetup;

        // Kept from the first slice, when this held only the approach flag, so maps saved then still load.
        public string SetupKey => "airlockApproach";

        public string SetupTitle => "Airlock";

        private AirLockOpener Opener
        {
            get
            {
                if (_opener == null)
                {
                    _opener = GetComponent<AirLockOpener>();
                    _wiring = GetComponent<MachineWiring>();
                    _defaultOpensOnApproach = _opener.OpensOnApproach;
                }

                return _opener;
            }
        }

        private void Awake()
        {
            _ = Opener;
            enabled = false;
        }

        // Runs only while the setup holds the door open: the first time the door closes by any path, the hold is over.
        private void Update()
        {
            if (!Opener.IsOpen)
                SetOpenedBySetup(false);
        }

        public object DescribeSetup() => Current();

        public bool ShowsSetupField(string field) => field != BoltedField || _wiring != null;

        public void ApplyEditedSetup(object setup)
        {
            if (setup is DoorSetup door)
                Apply(door);
        }

        public string CaptureSetup()
        {
            DoorSetup current = Current();
            return current.opensOnApproach == _defaultOpensOnApproach && !current.open && !current.bolted
                ? null
                : JsonUtility.ToJson(current);
        }

        public void RestoreSetup(string json)
        {
            DoorSetup setup = new() { opensOnApproach = Opener != null && _defaultOpensOnApproach };
            if (!string.IsNullOrEmpty(json))
                JsonUtility.FromJsonOverwrite(json, setup);

            Apply(setup);
        }

        private DoorSetup Current() => new()
        {
            opensOnApproach = Opener.OpensOnApproach,
            open = _openedBySetup && Opener.IsOpen,
            bolted = Opener.IsBolted,
        };

        private void Apply(DoorSetup setup)
        {
            SetOpensOnApproach(setup.opensOnApproach);
            if (!Opener.IsServerInitialized)
                return;

            // Bolts hold the panels where they are, so they come up before the door moves and drop after.
            if (_wiring != null && Opener.IsBolted && (!setup.bolted || setup.open != Opener.IsOpen))
                _wiring.ServerSetBolted(false);

            SetOpen(setup.open);
            SetOpenedBySetup(setup.open && Opener.IsOpen);
            if (_wiring != null && setup.bolted != Opener.IsBolted)
                _wiring.ServerSetBolted(setup.bolted);
        }

        private void SetOpenedBySetup(bool openedBySetup)
        {
            _openedBySetup = openedBySetup;
            enabled = openedBySetup;
        }

        // Through the door's own paths: held open with no close timer, closed as a use would, or, unpowered (a map being
        // built has no APC yet), moved by hand as a crowbar does.
        private void SetOpen(bool open)
        {
            AirLockOpener opener = Opener;
            if (opener.IsOpen == open)
                return;

            if (!opener.IsPowered)
                opener.ServerPryWithoutPower();
            else if (open)
                opener.ServerDebugHoldOpen();
            else
                opener.ServerCloseFromInteraction();
        }

        /// <summary>
        /// Sets the flag and, on a spawned server door, joins or leaves the proximity service, which is what opens a door
        /// for whoever walks up (<see cref="AirLockOpener"/> registers at server start from the same flag).
        /// </summary>
        private void SetOpensOnApproach(bool opensOnApproach)
        {
            AirLockOpener opener = Opener;
            if (opener.OpensOnApproach == opensOnApproach)
                return;

            opener.OpensOnApproach = opensOnApproach;
            if (!opener.IsServerInitialized)
                return;

            if (opensOnApproach)
                AirLockProximityService.Instance.Register(opener);
            else
                AirLockProximityService.Instance.Unregister(opener);
        }

        [System.Serializable]
        private sealed class DoorSetup
        {
            [SetupField("Opens when walked up to")]
            public bool opensOnApproach = true;

            [SetupField("Open")]
            public bool open;

            [SetupField("Bolted")]
            public bool bolted;
        }
    }
}
