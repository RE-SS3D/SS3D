using FishNet.Object.Synchronizing;
using SS3D.Core.Behaviours;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>
    /// The frame of a glazed dual-grid window, on an integrity of its own (owner, 2026-12-05: the glass is damaged on its
    /// own, by where a hit lands). The window's <see cref="PlacedTileObject"/> integrity is its glass; this is the steel
    /// around it, struck when a hit lands on the frame's mesh (<see cref="StructuralHitResolver"/>). Breaking the glass
    /// swaps the tile for <see cref="EmptyFrame"/>, which carries this integrity on; breaking the frame clears the tile.
    /// Session-only like the window's own integrity (neither is saved).
    /// </summary>
    public sealed class WindowFrameIntegrity : NetworkActor, IQueuedIntegrityPresentation
    {
        [Tooltip("The tile this window becomes when its glass breaks (WindowFrameRules).")]
        [SerializeField]
        private TileObjectSo _emptyFrame;

        private readonly SyncVar<float> _syncRemaining = new(-1f);
        private readonly SyncVar<StructuralIntegrityStage> _syncStage = new(StructuralIntegrityStage.Intact);

        // EditMode and unspawned objects can't write SyncVars (see PlacedTileObject.ServerSetIntegrity).
        private float _localRemaining = -1f;
        private StructuralIntegrityStage _localStage = StructuralIntegrityStage.Intact;
        private bool _usesLocal;

        /// <summary>The tile the window becomes when its glass breaks; null leaves the old behaviour (the tile clears).</summary>
        public TileObjectSo EmptyFrame => _emptyFrame;

        /// <summary>Remaining frame integrity; negative until first struck.</summary>
        public float Remaining => _usesLocal ? _localRemaining : _syncRemaining.Value;

        public StructuralIntegrityStage Stage => _usesLocal ? _localStage : _syncStage.Value;

        /// <summary>The frame's full integrity: the empty frame's, so it carries on unchanged when the glass breaks.</summary>
        public float MaxIntegrity => StructuralIntegrityRules.ResolveFrameMaxIntegrity(_emptyFrame != null && _emptyFrame.reinforced);

        public StructuralResistance Resistance =>
            StructuralIntegrityRules.ResolveFrameResistance(_emptyFrame != null && _emptyFrame.reinforced);

#if UNITY_EDITOR
        /// <summary>Editor recipes and tests.</summary>
        public void EditorSet(TileObjectSo emptyFrame) => _emptyFrame = emptyFrame;
#endif

        protected override void OnAwake()
        {
            base.OnAwake();
            _syncStage.OnChange += SyncStage;
        }

        /// <summary>Server (or EditMode) write of the frame's integrity.</summary>
        public void ServerSet(float remaining, StructuralIntegrityStage stage)
        {
            if (!CanWriteSyncVars())
            {
                _usesLocal = true;
                _localRemaining = remaining;
                _localStage = stage;
                Present(stage);
                return;
            }

            _usesLocal = false;
            _syncRemaining.Value = remaining;
            _syncStage.Value = stage;

            // Host/server: OnChange may not fire on assign.
            Present(stage);
        }

        private void SyncStage(StructuralIntegrityStage previous, StructuralIntegrityStage next, bool asServer)
        {
            if (!asServer)
                Present(next);
        }

        bool IQueuedIntegrityPresentation.PresentationQueued { get; set; }

        void IQueuedIntegrityPresentation.PresentQueuedIntegrity() => ApplyPresentation(Stage);

        private void Present(StructuralIntegrityStage stage)
        {
            if (!IntegrityPresentationQueue.TryEnqueue(this))
                ApplyPresentation(stage);
        }

        private void ApplyPresentation(StructuralIntegrityStage stage)
        {
            if (!TryGetComponent(out StructuralIntegrityPresenter presenter))
                presenter = gameObject.AddComponent<StructuralIntegrityPresenter>();

            presenter.ApplyFrame(stage);
        }

        private bool CanWriteSyncVars()
        {
            if (!UnityEngine.Application.isPlaying)
                return true;

            return NetworkObject != null && NetworkObject.IsSpawned && IsServerInitialized;
        }
    }
}
