using SS3D.Core;
using SS3D.Systems.Comms;
using SS3D.Systems.Electricity;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// A pad in the floor on which the station AI shows itself while it talks to someone nearby (ai-cyborgs.md §10). It works
    /// while it has power and is whole. Who it speaks to is the AI's choice, on the server; each client shows the figure
    /// along with the voice it plays.
    /// </summary>
    [RequireComponent(typeof(PlacedTileObject))]
    [RequireComponent(typeof(BasicPowerConsumer))]
    public sealed class HoloPad : MonoBehaviour, IDeviceMouth
    {
        /// <summary>Metres within which it answers someone in place of a camera.</summary>
        public const float Reach = 6f;

        /// <summary>Over the figure's head, so that its words don't cover it.</summary>
        private const float MouthHeight = 1.95f;

        [SerializeField] private BasicPowerConsumer _powerConsumer;
        [SerializeField] private HologramFigure _figure;

        private PlacedTileObject _placed;
        private IBreakable _casing;

        public Vector3 Mouth => transform.position + (Vector3.up * MouthHeight);

        public PlacedTileObject Placed => _placed != null ? _placed : _placed = GetComponent<PlacedTileObject>();

        public bool IsWorking => (_casing == null || !_casing.IsBroken) && PowerGate.IsPowered(_powerConsumer, NullConsumerPolicy.Deny);

        public HologramFigure Figure => _figure;

        private void Awake() => TryGetComponent(out _casing);

        private void OnEnable()
        {
            SceneRegistry<HoloPad>.Register(this);
            SceneRegistry<IDeviceMouth>.Register(this);
        }

        private void OnDisable()
        {
            SceneRegistry<HoloPad>.Unregister(this);
            SceneRegistry<IDeviceMouth>.Unregister(this);
        }

        public void BeginSpeaking(Vector3? toward) => _figure.Appear(toward);

        public void EndSpeaking() => _figure.Vanish();
    }
}
