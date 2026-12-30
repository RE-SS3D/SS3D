using System.Collections.Generic;
using SS3D.Systems.Tile;
using SS3D.Systems.Audio;
using UnityEngine;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>
    /// Client-visible structural stage feedback: modelled damage pieces or a damage overlay, fallback tint, and optional
    /// Cracked hiss.
    /// Driven by <see cref="PlacedTileObject"/> integrity SyncVar / local writes — no HUD. A glazed dual-grid window
    /// shows two stages: its own (the glass) as fractures on the pane, and its frame's
    /// (<see cref="WindowFrameIntegrity"/>, <see cref="ApplyFrame"/>) as dents on the rest.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StructuralIntegrityPresenter : MonoBehaviour
    {
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private static readonly Color IntactTint = Color.white;
        private static readonly Color DamagedTint = new Color(0.78f, 0.74f, 0.68f, 1f);
        private static readonly Color CrackedTint = new Color(0.62f, 0.42f, 0.38f, 1f);

        [SerializeField]
        [Tooltip("Meshes placed on the wall's faces at Damaged. With none, the wall takes the damage overlay instead.")]
        private Mesh[] _damagedPieces;

        [SerializeField]
        private Mesh[] _crackedPieces;

        [SerializeField]
        [Min(0.1f)]
        [Tooltip("Size of the damage pieces against their modelled size. Faces too narrow for it get a smaller one.")]
        private float _pieceSize = 1f;

        [SerializeField]
        [Range(0f, 1f)]
        [Tooltip("How dark the scorch round the pieces gets at Damaged.")]
        private float _damagedScorchDarkness = 0.4f;

        [SerializeField]
        [Range(0f, 1f)]
        [Tooltip("How dark the scorch round the pieces gets at Cracked.")]
        private float _crackedScorchDarkness = 0.85f;

        [SerializeField]
        private AudioClip _crackedHiss;

        [SerializeField]
        [Range(0f, 1f)]
        private float _hissVolume = 0.35f;

        private Renderer[] _renderers;
        private MaterialPropertyBlock _block;
        private AudioSource _hissSource;
        private List<(MeshRenderer Surface, MeshRenderer Overlay)> _wallOverlays;
        private List<(MeshRenderer Surface, MeshRenderer Overlay)> _frameOverlays;
        private WallDamagePieces _pieces;
        private StructuralIntegrityStage _applied = StructuralIntegrityStage.Intact;
        private StructuralIntegrityStage _frameApplied = StructuralIntegrityStage.Intact;

        private void Awake()
        {
            _block = new MaterialPropertyBlock();
            CacheRenderers();
            UpdateOverlaySync();
        }

        private void OnDisable()
        {
            StopHiss();
        }

        /// <summary>Fallback tint for structural surfaces without a steel wall overlay.</summary>
        public static Color ResolveTint(StructuralIntegrityStage stage)
        {
            return stage switch
            {
                StructuralIntegrityStage.Damaged => DamagedTint,
                StructuralIntegrityStage.Cracked => CrackedTint,
                StructuralIntegrityStage.Destroyed => CrackedTint,
                _ => IntactTint,
            };
        }

        public void Apply(StructuralIntegrityStage stage)
        {
            if (_block == null)
                _block = new MaterialPropertyBlock();

            if (_renderers == null || _renderers.Length == 0)
                CacheRenderers();

            _applied = stage;
            UpdateOverlaySync();
            if (TryGetComponent(out MachineGlass glass))
                glass.Apply(stage);

            if (_damagedPieces is { Length: > 0 } && _crackedPieces is { Length: > 0 }
                && TryGetComponent(out MeshRenderer surface))
            {
                ApplyPieces(stage, surface);
                UpdateHiss(stage);
                return;
            }

            if (TryGetComponent(out PlacedTileObject wall) && SteelWallDamageVfx.SupportsOverlay(wall))
            {
                ApplyWallOverlays(stage);
                UpdateHiss(stage);
                return;
            }

            // Intact: clear MPB so undamaged walls stay SRP Batcher / GPU Instancing friendly.
            if (stage == StructuralIntegrityStage.Intact)
            {
                for (int i = 0; i < _renderers.Length; i++)
                {
                    Renderer renderer = _renderers[i];
                    if (renderer != null)
                        renderer.SetPropertyBlock(null);
                }

                StopHiss();
                return;
            }

            Color tint = ResolveTint(stage);
            for (int i = 0; i < _renderers.Length; i++)
            {
                Renderer renderer = _renderers[i];
                if (renderer == null)
                    continue;

                renderer.GetPropertyBlock(_block);
                _block.SetColor(ColorId, tint);
                if (renderer.sharedMaterial != null && renderer.sharedMaterial.HasProperty(BaseColorId))
                    _block.SetColor(BaseColorId, tint);

                renderer.SetPropertyBlock(_block);
            }

            UpdateHiss(stage);
        }

        /// <summary>A glazed dual-grid window's frame stage (<see cref="WindowFrameIntegrity"/>): dents on everything but the pane.</summary>
        public void ApplyFrame(StructuralIntegrityStage stage)
        {
            if (_renderers == null || _renderers.Length == 0)
                CacheRenderers();

            _frameApplied = stage;
            UpdateOverlaySync();
            ApplyOverlays(ref _frameOverlays, stage, frame: true);
            RefreshOverlayMeshes(_frameOverlays, _frameApplied, glass: false);
        }

        private void ApplyPieces(StructuralIntegrityStage stage, MeshRenderer surface)
        {
            if (stage is not (StructuralIntegrityStage.Damaged or StructuralIntegrityStage.Cracked))
            {
                _pieces?.Hide();
                return;
            }

            if (_pieces == null)
            {
                // Picked by tile, so every client sees the same damage.
                Vector2Int tile = TryGetComponent(out PlacedTileObject placed) ? placed.WorldOrigin : Vector2Int.zero;
                _pieces = new WallDamagePieces(surface, Mathf.Abs(tile.x * 7 + tile.y * 13));
            }

            bool cracked = stage == StructuralIntegrityStage.Cracked;
            _pieces.Show(cracked ? _crackedPieces : _damagedPieces, _pieceSize,
                cracked ? _crackedScorchDarkness : _damagedScorchDarkness);
        }

        private void ApplyWallOverlays(StructuralIntegrityStage stage)
        {
            ApplyOverlays(ref _wallOverlays, stage, frame: false);
            RefreshWallOverlayMesh();
        }

        private void ApplyOverlays(ref List<(MeshRenderer Surface, MeshRenderer Overlay)> overlays,
            StructuralIntegrityStage stage, bool frame)
        {
            bool marked = IsMarked(stage);
            if (marked && overlays == null && TryGetComponent(out PlacedTileObject placed))
            {
                overlays = new();
                bool split = StructuralHitResolver.HasSeparateFrame(placed);
                foreach (Renderer renderer in _renderers)
                {
                    // A window whose frame stands on its own marks the glass on its stage and the frame on the frame's.
                    if (renderer is MeshRenderer surface
                        && SteelWallDamageVfx.IsDamageSurface(surface, placed)
                        && (!split || (surface.name == StructuralHitResolver.PaneChild) != frame)
                        && SteelWallDamageVfx.CreateOverlay(surface) is { } overlay)
                        overlays.Add((surface, overlay));
                }
            }

            if (overlays == null)
                return;

            foreach (var (_, overlay) in overlays)
                overlay.gameObject.SetActive(marked);
        }

        internal void RefreshWallOverlayMesh()
        {
            _pieces?.Sync();
            bool split = TryGetComponent(out PlacedTileObject placed) && StructuralHitResolver.HasSeparateFrame(placed);
            RefreshOverlayMeshes(_wallOverlays, _applied, glass: split);
            RefreshOverlayMeshes(_frameOverlays, _frameApplied, glass: false);
        }

        private void RefreshOverlayMeshes(List<(MeshRenderer Surface, MeshRenderer Overlay)> overlays,
            StructuralIntegrityStage stage, bool glass)
        {
            if (overlays == null || !IsMarked(stage))
                return;

            TryGetComponent(out PlacedTileObject placed);
            foreach (var (surface, overlay) in overlays)
            {
                if (surface.TryGetComponent(out MeshFilter filter) && filter.sharedMesh != null)
                {
                    SteelWallDamageVfx.SetStage(overlay, filter.sharedMesh, stage >= StructuralIntegrityStage.Cracked);
                    if (glass && placed != null)
                        SteelWallDamageVfx.ConfigurePane(overlay, filter.sharedMesh, placed);
                    else if (placed != null)
                        SteelWallDamageVfx.ConfigureSurface(overlay, filter.sharedMesh, placed);
                }
            }

            SyncWallOverlayVisibility();
        }

        // Destroyed shows as Cracked: a big blast's wreckage stands for a second or two before it comes off the map.
        private static bool IsMarked(StructuralIntegrityStage stage) =>
            stage is StructuralIntegrityStage.Damaged or StructuralIntegrityStage.Cracked or StructuralIntegrityStage.Destroyed;

        /// <summary>
        /// Every wall carries a presenter, but only a marked one (dents or damage pieces) has overlays to keep in step
        /// with its surfaces, so the rest stay disabled and cost no <see cref="LateUpdate"/>.
        /// </summary>
        private void UpdateOverlaySync() => enabled = IsMarked(_applied) || IsMarked(_frameApplied);

        private void LateUpdate()
        {
            _pieces?.Sync();
            SyncWallOverlayVisibility();
        }

        private void SyncWallOverlayVisibility()
        {
            // Construction variants and host AOI can toggle the source renderer independently.
            SyncVisibility(_wallOverlays);
            SyncVisibility(_frameOverlays);
        }

        private static void SyncVisibility(List<(MeshRenderer Surface, MeshRenderer Overlay)> overlays)
        {
            if (overlays == null)
                return;

            foreach (var (surface, overlay) in overlays)
                overlay.forceRenderingOff = !surface.enabled || surface.forceRenderingOff;
        }

        private void UpdateHiss(StructuralIntegrityStage stage)
        {
            if (stage >= StructuralIntegrityStage.Cracked
                && TryGetComponent(out PlacedTileObject placed)
                && placed.tileObjectSO != null
                && placed.GenericType == TileObjectGenericType.Wall)
                EnsureHissPlaying();
            else
                StopHiss();
        }

        public StructuralIntegrityStage AppliedStage => _applied;

        public StructuralIntegrityStage AppliedFrameStage => _frameApplied;

        private void CacheRenderers()
        {
            _renderers = GetComponentsInChildren<Renderer>(true);
        }

        private void EnsureHissPlaying()
        {
            if (_crackedHiss == null || !isActiveAndEnabled)
                return;

            if (_hissSource == null)
            {
                _hissSource = gameObject.AddComponent<AudioSource>();
                _hissSource.playOnAwake = false;
                _hissSource.loop = true;
                _hissSource.spatialBlend = 1f;
                _hissSource.rolloffMode = AudioRolloffMode.Linear;
                _hissSource.minDistance = 1f;
                _hissSource.maxDistance = 12f;
                _hissSource.outputAudioMixerGroup = MainAudioMixer.FindGroup(MainAudioMixer.SfxGroup);
                gameObject.AddComponent<AudioSourceOcclusion>();
            }

            if (_hissSource.isPlaying && _hissSource.clip == _crackedHiss)
                return;

            _hissSource.clip = _crackedHiss;
            GetComponent<AudioSourceOcclusion>().PrepareForPlayback(_hissVolume);
            _hissSource.Play();
        }

        private void StopHiss()
        {
            if (_hissSource != null && _hissSource.isPlaying)
                _hissSource.Stop();
        }
    }
}
