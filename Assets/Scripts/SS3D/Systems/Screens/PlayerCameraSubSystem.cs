using Coimbra.Services.Events;
using DG.Tweening;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Logging;
using SS3D.Rendering.URP;
using SS3D.Systems.Entities.Events;
using SS3D.Systems.Rounds;
using SS3D.Systems.Rounds.Events;
using SS3D.Systems.Screens.Events;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Screens
{
    /// <summary>
    /// Sets the camera follow for the local player.
    /// </summary>
    public class PlayerCameraSubSystem : SubSystem
    {
        [SerializeField]
        private Camera _camera;
        [SerializeField]
        private CameraFollow _cameraFollow;
        [SerializeField]
        private Volume _volume;
        [SerializeField]
        private VolumeProfile _lobbyVolumeProfile;
        [SerializeField]
        private VolumeProfile _gameplayVolumeProfile;

        private Sequence _fovSequence;

        /// <summary>What the local player controls: the camera's target whenever nothing is being spectated.</summary>
        private GameObject _playerTarget;

        /// <summary>What a ghost follows (<c>observer.md</c> §3), shown instead of the ghost itself; null when none.</summary>
        private GameObject _spectateTarget;

        /// <summary>The camera follows something other than the local player (a ghost following someone).</summary>
        public bool IsSpectating => _spectateTarget != null;

        /// <summary>The local player has a body (a ghost counts) to look from.</summary>
        public bool HasBody => _playerTarget != null;

        private bool _worldEmpty;

        /// <summary>The field of view the camera rests at, as its prefab has it.</summary>
        private float _restFieldOfView;

        protected override void OnAwake()
        {
            base.OnAwake();

            if (_volume == null)
            {
                TryGetComponent(out _volume);
            }

            if (_camera != null)
            {
                _restFieldOfView = _camera.fieldOfView;
            }

            ApplyVolumeProfileForCurrentRoundState();
            AddHandle(LocalPlayerObjectChanged.AddListener(HandlePlayerObjectChanged));
            AddHandle(RoundStateUpdated.AddListener(HandleRoundStateUpdated));
        }

        /// <summary>
        /// Called when the player object is changed.
        /// </summary>
        /// <param name="context"></param>
        /// <param name="e"></param>
        private void HandlePlayerObjectChanged(ref EventContext context, in LocalPlayerObjectChanged e)
        {
            GameObject target = e.PlayerObject;
            if (target == null)
            {
                // The session ended with no body to follow (Entity.AnnounceNoLocalBody); the next one sets a target.
                return;
            }

#if !UNITY_SERVER
            _fovSequence?.Kill();
            _fovSequence = DOTween.Sequence();

            _fovSequence.Append(_camera.DOFieldOfView(_restFieldOfView + 10f, 0.1f));
            _fovSequence.Append(_camera.DOFieldOfView(_restFieldOfView, .7F));
#endif

            Log.Information(this, "setting new camera target {gameObject}", Logs.Generic, target.name);
            _playerTarget = target;
            _spectateTarget = null;
            _cameraFollow.SetTarget(target);
            ApplyGameplayVolumeProfile();

            new CameraTargetChanged(GameObject).Invoke(this);
        }

        /// <summary>
        /// Points the camera at <paramref name="target"/> instead of the local player: a ghost following someone watches them,
        /// not its own circling (<c>observer.md</c> §3). The view glides over. <see cref="ClearSpectateTarget"/> or a new
        /// player object puts it back.
        /// </summary>
        public void SetSpectateTarget(GameObject target)
        {
            if (target == null)
            {
                ClearSpectateTarget();
                return;
            }

            _spectateTarget = target;
            _cameraFollow.SetTarget(target);
            new CameraTargetChanged(GameObject).Invoke(this);
        }

        /// <summary>The camera goes back to the local player, if it was spectating.</summary>
        public void ClearSpectateTarget()
        {
            if (_spectateTarget == null)
            {
                return;
            }

            _spectateTarget = null;
            if (_playerTarget != null)
            {
                _cameraFollow.SetTarget(_playerTarget);
                new CameraTargetChanged(GameObject).Invoke(this);
            }
        }

        /// <summary>
        /// While the world is empty (EmptyWorldRule) there is nothing to shade, so the camera counts as unlit and skips
        /// ambient occlusion.
        /// </summary>
        public void SetWorldEmpty(bool empty)
        {
            if (empty == _worldEmpty || _camera == null)
            {
                return;
            }

            _worldEmpty = empty;
            StationShadingFeature.SetUnlit(_camera, empty);
        }

        protected override void OnDestroyed()
        {
            SetWorldEmpty(false);
            base.OnDestroyed();
        }

        private void HandleRoundStateUpdated(ref EventContext context, in RoundStateUpdated e)
        {
            ApplyVolumeProfile(e.RoundState);
        }

        private void ApplyVolumeProfileForCurrentRoundState()
        {
            if (SubSystems.TryGet(out RoundSubSystem roundSubSystem))
            {
                ApplyVolumeProfile(roundSubSystem.CurrentRoundState);
                return;
            }

            ApplyLobbyVolumeProfile();
        }

        private void ApplyVolumeProfile(RoundState roundState)
        {
            if (IsGameplayRoundState(roundState))
            {
                ApplyGameplayVolumeProfile();
            }
            else
            {
                ApplyLobbyVolumeProfile();
            }
        }

        private static bool IsGameplayRoundState(RoundState roundState)
        {
            return roundState is RoundState.Preparing or RoundState.WarmingUp or RoundState.Ongoing;
        }

        private void ApplyLobbyVolumeProfile()
        {
            if (_volume == null || _lobbyVolumeProfile == null)
            {
                return;
            }

            _volume.sharedProfile = _lobbyVolumeProfile;
        }

        private void ApplyGameplayVolumeProfile()
        {
            if (_volume == null || _gameplayVolumeProfile == null)
            {
                return;
            }

            _volume.sharedProfile = _gameplayVolumeProfile;
        }
    }
}