using FishNet.Object;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Inputs;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Selection;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Entities.Observing
{
    /// <summary>
    /// A ghost points (<c>observer.md</c> §3). /tg/ <c>observer.dm</c> <c>_pointed</c>: a ghost's point is a visible
    /// message from an invisible mob, so only those who see ghosts see it. Here: the same middle click as the living
    /// (<see cref="PointAim"/>), the arm raised on the ghost (which only ghosts are sent), and the "X is pointing at Y"
    /// line told to ghosts alone (<see cref="ServerGhostPointed"/>). Nothing about it reaches the living, so it carries
    /// nothing back into the round (§1). Lives on the ghost prefab.
    /// </summary>
    public sealed class GhostPointing : NetworkBehaviour
    {
        /// <summary>A ghost has no hand selection; it points with its right, as most bodies do.</summary>
        public const HandSide Side = HandSide.Right;

        private InputAction _key;
        private bool _pressed;
        private Vector2 _pressedAt;
        private float _travel;
        private bool _pointing;
        private float _startedAt;
        private float _clickedAt = float.NegativeInfinity;

        // Server
        private float _nextPointAllowed;
        private bool _pointRelayed;

        public override void OnStartClient()
        {
            base.OnStartClient();
            Gesture();
        }

        private void Update()
        {
            if (!IsClientInitialized || !IsOwner)
                return;

            _key ??= SubSystems.GetOrNull<InputSubSystem>()?.Point;
            Mouse mouse = Mouse.current;
            if (mouse != null && _key != null)
                PollClick(mouse);

            bool moving = TryGetComponent(out HumanoidController controller) && controller.HasMovementInput;
            if (_pointing && PointRules.ShouldStop(Time.time - _startedAt, moving, true))
                Cancel();
        }

        private void PollClick(Mouse mouse)
        {
            Vector2 cursor = mouse.position.ReadValue();
            if (!_pressed)
            {
                if (HeldKey.WentDown(_key) && _key.enabled && UnityEngine.Application.isFocused && !InputInterface.IsPointerOverInterface())
                {
                    _pressed = true;
                    _pressedAt = cursor;
                    _travel = 0f;
                }

                return;
            }

            _travel = Mathf.Max(_travel, (cursor - _pressedAt).magnitude);
            if (!_key.enabled || !UnityEngine.Application.isFocused)
            {
                _pressed = false;
                return;
            }

            if (HeldKey.IsDown(_key))
                return;

            _pressed = false;
            // A middle press that travels is the camera's mouse rotation, not a point.
            if (!HeldKey.IsOnMouse(_key) || PointRules.IsClick(_travel))
                Point();
        }

        private void Point()
        {
            if (Time.time - _clickedAt < PointRules.OwnerRepeatSeconds || !TryGetComponent(out HumanoidController controller)
                || !controller.TryGetCombatAimRay(out Ray ray, out Vector3 point))
            {
                return;
            }

            NetworkObject target = PointedAt(ray, ref point);
            if (!RpcInput.IsInStation(point))
                return;

            _clickedAt = Time.time;
            _pointing = true;
            _startedAt = Time.time;
            Gesture().Aim(Side, point);
            CmdPoint(point, target);
            SubSystems.GetOrNull<EntitySubSystem>()?.RaiseOwnerGhostPointed(NetworkObject, target);
        }

        private void Cancel()
        {
            _pointing = false;
            Gesture().Stop();
            CmdStopPointing();
        }

        /// <summary>The highlighted object, when the click's spot is on it and close enough to name; null for a bare spot.</summary>
        private NetworkObject PointedAt(Ray ray, ref Vector3 point)
        {
            if (!SubSystems.TryGet(out SelectionSubSystem selection) || !selection.TryGetCurrentSelectable(out Selectable highlighted)
                || highlighted == null || highlighted.transform.IsChildOf(transform))
            {
                return null;
            }

            if (!SelectionTargetUtility.TryRaycastSelectable(ray, highlighted, out Vector3 hit, out _)
                || !PointRules.IsInNameRange(Eye(), hit))
            {
                return null;
            }

            point = hit;
            return highlighted.GetComponentInParent<NetworkObject>();
        }

        // Owner-only (RequireOwnership). The spot is bounded to the station and rate limited as the living's point is; the
        // target is only named if it really is at the spot, within naming range of the ghost.
        [AuthorityCheck(AuthorityKind.ServerDerived, "the caller's own ghost; spot bounded to the station and rate limited (PointRules.ServerAccepts); the named target must be at the spot and within naming range of the ghost")]
        [ServerRpc]
        private void CmdPoint(Vector3 point, NetworkObject target)
        {
            if (!PointRules.ServerAccepts(Time.time, _nextPointAllowed, RpcInput.IsInStation(point), true, true))
                return;

            _nextPointAllowed = Time.time + PointRules.MinRepeatSeconds;
            _pointRelayed = true;
            RpcPointed(point);
            SubSystems.GetOrNull<EntitySubSystem>()?.RaiseServerGhostPointed(NetworkObject, IsAt(target, point) ? target : null);
        }

        [ServerRpc]
        private void CmdStopPointing()
        {
            if (!_pointRelayed)
                return;

            _pointRelayed = false;
            RpcPointStopped();
        }

        // Only ghosts observe a ghost (GhostObserverCondition), so the arm reaches ghosts alone.
        [ObserversRpc(ExcludeOwner = true)]
        private void RpcPointed(Vector3 point) => Gesture().Aim(Side, point);

        [ObserversRpc(ExcludeOwner = true)]
        private void RpcPointStopped() => Gesture().Stop();

        /// <summary>Server: the named target is at the spot (its colliders within the slack) and the spot within naming range.</summary>
        private bool IsAt(NetworkObject target, Vector3 point)
        {
            if (target == null || target == NetworkObject || !PointRules.IsInNameRange(Eye(), point, PointRules.NameSlackMetres))
                return false;

            float sqrSlack = PointRules.NameSlackMetres * PointRules.NameSlackMetres;
            foreach (Collider collider in target.GetComponentsInChildren<Collider>())
            {
                if (collider.enabled && !collider.isTrigger && collider.bounds.SqrDistance(point) <= sqrSlack)
                    return true;
            }

            return false;
        }

        private Vector3 Eye() => transform.position + Vector3.up * 1.5f;

        private HumanoidPointGesture Gesture()
        {
            if (!TryGetComponent(out HumanoidPointGesture gesture))
                gesture = gameObject.AddComponent<HumanoidPointGesture>();

            return gesture;
        }
    }
}
