using SS3D.Core;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Screens;
using SS3D.Systems.Shuttles;
using SS3D.Systems.SpaceSky;
using UnityEngine;

namespace SS3D.Systems.ScreenEffects
{
    /// <summary>
    /// What a <see cref="ShuttleDrive"/> does to the view of a player aboard, on their own client: the sky outside is
    /// hyperspace while the shuttle is in it, and the view shakes as it goes in and comes out.
    /// </summary>
    [RequireComponent(typeof(ShuttleDrive))]
    public sealed class ShuttleDriveView : MonoBehaviour
    {
        private const float FadeSeconds = 0.35f;

        private const float ShakeAmplitude = 0.35f;
        private const float ShakeSeconds = 1.8f;

        /// <summary>A sitter's share of the shake (/tg/ <c>shuttle_move_callbacks.dm</c>).</summary>
        private const float SeatedShare = 0.25f;

        private ShuttleDrive _drive;
        private float _shown;

        private static CameraFollow View => SceneRegistry<CameraFollow>.Count > 0 ? SceneRegistry<CameraFollow>.All[0] : null;

        private void Awake()
        {
            _drive = GetComponent<ShuttleDrive>();
            _drive.Changed += HandleDriveChanged;
        }

        private void OnDestroy()
        {
            _drive.Changed -= HandleDriveChanged;
            if (_shown > 0f)
            {
                Show(0f);
            }
        }

        private void LateUpdate()
        {
            bool inside = _drive.State == ShuttleDriveState.Hyperspace && IsAboard(View);
            float shown = Mathf.MoveTowards(_shown, inside ? 1f : 0f, Time.deltaTime / FadeSeconds);
            if (shown > 0f || _shown > 0f)
            {
                Show(shown);
            }
        }

        private void Show(float amount)
        {
            _shown = amount;
            if (SubSystems.TryGet(out SpaceSkySubSystem sky))
            {
                sky.ShowHyperspace(amount, _drive.Heading);
            }
        }

        private void HandleDriveChanged(ShuttleDriveState before, ShuttleDriveState now)
        {
            CameraFollow view = View;
            if (!ShuttleDrive.IsJump(before, now) || !IsAboard(view))
            {
                return;
            }

            bool seated = view.Target.TryGetComponent(out HumanoidBodyStateMachine body) && body.Snapshot.IsSeated;
            view.AddImpulse(ShakeAmplitude * (seated ? SeatedShare : 1f), ShakeSeconds);
        }

        private bool IsAboard(CameraFollow view) =>
            view != null && view.Target != null && ShuttleGrid.Near(view.Target.transform.position) == _drive.Grid;
    }
}
