using SS3D.Data.Persistence;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Whether an airlock opens when someone walks up to it, or only when it is used, set per door in the map editor
    /// (owner, 2026-12-13: a door that opens only by clicking). The prefab's <c>_opensOnApproach</c> is the default, so the
    /// external airlock still starts click-only. Saved with the map like any other setup (<see cref="IPersistentSetup"/>).
    /// </summary>
    [RequireComponent(typeof(AirLockOpener))]
    public sealed class AirlockApproachSetup : MonoBehaviour, IEditableSetup
    {
        private AirLockOpener _opener;
        private bool _defaultOpensOnApproach;

        public string SetupKey => "airlockApproach";

        public string SetupTitle => "Airlock";

        private AirLockOpener Opener
        {
            get
            {
                if (_opener == null)
                {
                    _opener = GetComponent<AirLockOpener>();
                    _defaultOpensOnApproach = _opener.OpensOnApproach;
                }

                return _opener;
            }
        }

        private void Awake() => _ = Opener;

        public object DescribeSetup() => new ApproachSetup { opensOnApproach = Opener.OpensOnApproach };

        public bool ShowsSetupField(string field) => true;

        public void ApplyEditedSetup(object setup)
        {
            if (setup is ApproachSetup approach)
                SetOpensOnApproach(approach.opensOnApproach);
        }

        public string CaptureSetup() =>
            Opener.OpensOnApproach == _defaultOpensOnApproach
                ? null
                : JsonUtility.ToJson(new ApproachSetup { opensOnApproach = Opener.OpensOnApproach });

        public void RestoreSetup(string json)
        {
            ApproachSetup setup = new() { opensOnApproach = Opener != null && _defaultOpensOnApproach };
            if (!string.IsNullOrEmpty(json))
                JsonUtility.FromJsonOverwrite(json, setup);

            SetOpensOnApproach(setup.opensOnApproach);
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
        private sealed class ApproachSetup
        {
            [SetupField("Opens when walked up to")]
            public bool opensOnApproach = true;
        }
    }
}
