using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// How an item is held with a second gun in the other hand (<see cref="HeldItemDualWield"/>, saved with the item in the poses
    /// asset): the second gun is the one-handed hold mirrored, or each hand has a hand pose of its own for two guns
    /// (<see cref="HeldItemSituation.AimDualWield"/>, edited on the Hand pose tab with both hands shown), and the hands sit a
    /// little nearer, further or lower than the body's own dual wield settings put them. The grips, where a gun sits in its
    /// hand, stay the one-handed hold's in both: they are edited with one hand shown.
    /// </summary>
    public sealed partial class ViewerHoldSetup
    {
        /// <summary>Two guns are shown and each hand has a hand pose of its own for them.</summary>
        internal bool DualCustomShown => DualWield && _edit.DualCustom;

        /// <summary>The item gives each hand its own hand pose while two guns are aimed (the setting, shown or not).</summary>
        public bool DualCustom => _edit != null && _edit.DualCustom;

        /// <summary>Where the hands sit while two guns are aimed, over the body's own settings: x each hand's distance from the centre line, y below the aim line, z out along it, metres.</summary>
        public Vector3 DualOffset => _edit != null ? _edit.DualOffset : Vector3.zero;

        /// <summary>The setting is on offer: a gun aimed in one hand, which is what a second gun can join.</summary>
        public bool CanSetDual => _active && _edit != null && _viewer.OneHandedAim && Mode == ViewerHoldMode.Aim;

        /// <summary>The two-guns setting is changed and not saved.</summary>
        public bool DualDirty => _edit != null && _edit.DualDirty;

        /// <summary>Mirrored (the second gun held as the first) or a hand pose of its own for each hand, as an undo step.</summary>
        public void SetDualCustom(bool custom)
        {
            if (!CanSetDual || _edit.DualCustom == custom)
            {
                return;
            }

            _gizmo.Cancel();
            _worldCached = false;
            Record(custom ? "two guns: pose for each hand" : "two guns: mirrored", () =>
            {
                _edit.DualCustom = custom;
                TouchSituation();
            });
        }

        /// <summary>Sets where the hands sit while two guns are aimed (a typed number); a run of them is one undo step.</summary>
        public void SetDualOffset(Vector3 offset)
        {
            if (!CanSetDual || (_edit.DualOffset - offset).sqrMagnitude < 1e-10f)
            {
                return;
            }

            Record("two guns: hand spread", () =>
            {
                _edit.DualOffset = offset;
                TouchSituation();
            }, true);
        }

        /// <summary>
        /// The combat gizmo moves the two guns' hands (the hand spread) in place of a grip: two guns are shown on the Grip tab, where
        /// a grip cannot be edited (see <c>TwoGunsBlock</c>). Dragging the hand that holds the weapon moves both, mirrored.
        /// </summary>
        internal bool EditsSpread => DualWield && Context == ViewerHoldContext.Combat && _tab == ViewerHoldTab.Grip;

        /// <summary>The gun hand the spread gizmo sits on (the weapon's), or null when there is no body yet.</summary>
        private Transform SpreadHand()
        {
            ProceduralRig rig = _viewer.ProceduralAnimator != null ? _viewer.ProceduralAnimator.Rig : null;
            return rig == null ? null : (WeaponLeft ? rig.ArmLeft : rig.ArmRight).End;
        }

        /// <summary>Where the body aims from its neck: the direction the hand spread is measured along (as <c>PoseGunArm</c> does).</summary>
        private Vector3 SpreadAim()
        {
            ProceduralHumanoidAnimator body = _viewer.ProceduralAnimator;
            Vector3 aim = body.Rig.Root.forward;
            if (body.Combat.HasAimPoint)
            {
                Vector3 toAim = body.Combat.AimPoint - body.Rig.Neck.position;
                aim = toAim.sqrMagnitude > 1e-4f ? toAim.normalized : aim;
            }

            return aim;
        }

        /// <summary>The spread gizmo's place: on the gun hand, its axes out to the side, up and along the aim; false when there is no hand to put it on.</summary>
        private bool TryBuildSpreadFrame()
        {
            Transform hand = SpreadHand();
            if (hand == null)
            {
                return false;
            }

            // The hand follows the grip a frame behind the edit, so the arrows go with the drag until it has caught up.
            SetFrame(hand.position, Quaternion.LookRotation(SpreadAim()), ViewerGizmo.Tool.Move, true);
            return true;
        }

        /// <summary>The gizmo moved by <paramref name="move"/> (world): the hand spread takes it as out to the gun hand's side, down and along the aim, and the other hand mirrors it.</summary>
        private void ShiftSpread(Vector3 move)
        {
            if (_edit == null || _viewer.ProceduralAnimator == null)
            {
                return;
            }

            Vector3 aim = SpreadAim();
            Vector3 toSide = Vector3.Cross(Vector3.up, aim).normalized * (WeaponLeft ? -1f : 1f);
            Vector3 offset = _edit.DualOffset + new Vector3(Vector3.Dot(move, toSide), -Vector3.Dot(move, Vector3.up), Vector3.Dot(move, aim));
            offset.x = Mathf.Clamp(offset.x, -MaxSpread, MaxSpread);
            offset.y = Mathf.Clamp(offset.y, -MaxSpread, MaxSpread);
            offset.z = Mathf.Clamp(offset.z, -MaxSpread, MaxSpread);
            _edit.DualOffset = offset;
            TouchSituation();
        }

        /// <summary>How far the hands can be moved from the body's own dual wield settings, metres each way.</summary>
        private const float MaxSpread = 0.4f;

        /// <summary>Each hand's own pose for two guns starts as the one-handed aim's, to tweak from there (what a hand has set is replaced), as an undo step.</summary>
        public void StartDualFromOneHanded()
        {
            if (_edit == null || !_edit.DualCustom)
            {
                return;
            }

            Record("two guns: poses from one-handed", () =>
            {
                _edit.SeedDualFromOneHanded(true);
                TouchSituation();
            });
            Say("Both hands start as the one-handed aim's pose.", ViewerStatusKind.Info);
        }
    }
}
