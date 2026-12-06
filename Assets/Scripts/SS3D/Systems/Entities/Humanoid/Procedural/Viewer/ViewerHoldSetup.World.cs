using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The grip's numbers in world terms. The panel's numbers follow the top bar's AXES switch: LOCAL shows the grip as it is
    /// stored (in the item's own frame), WORLD shows where the edited thing is in the world (the item in the hand, or the
    /// grip marker on a placed weapon) and sets it there, the hand staying where it is. The edit is the gizmo's own
    /// (<see cref="ShiftWorld"/>): the thing turns by the difference of the two rotations about the gizmo's point, and moves by
    /// what is left.
    /// </summary>
    public sealed partial class ViewerHoldSetup
    {
        private bool _worldCached;
        private Vector3 _worldPosition;
        private Quaternion _worldRotation = Quaternion.identity;
        private Vector3 _worldPivotLocal;

        /// <summary>The numbers are in world terms (the AXES switch is on WORLD).</summary>
        internal bool NumbersWorld => !_gizmoLocal;

        /// <summary>What the world numbers are the place of, for the panel.</summary>
        internal string WorldWhat
        {
            get
            {
                if (Context != ViewerHoldContext.Combat)
                {
                    return "THE ITEM IN THE WORLD";
                }

                return CombatTarget == ViewerCombatTarget.Weapon ? "THE WEAPON IN THE WORLD"
                    : HandMovesOnWeapon ? "THE HAND IN THE WORLD"
                    : !Placed && CombatTarget == ViewerCombatTarget.TriggerHand ? "THE WEAPON IN THE WORLD"
                    : "THE GRIP MARKER IN THE WORLD";
            }
        }

        /// <summary>The world pose of the thing the grip numbers edit (what the hand holds), or false when it is not on screen.</summary>
        internal bool TryGetEditedWorld(out Vector3 position, out Quaternion rotation)
        {
            if (_worldCached)
            {
                position = _worldPosition;
                rotation = _worldRotation;
                return true;
            }

            Transform thing = EditedThing();
            if (thing == null)
            {
                position = default;
                rotation = Quaternion.identity;
                return false;
            }

            thing.GetPositionAndRotation(out position, out rotation);
            return true;
        }

        /// <summary>Puts what the grip numbers edit at a world pose, by the gizmo's own way (an undo step with its neighbours).</summary>
        internal void SetEditedWorld(Vector3 position, Quaternion rotation)
        {
            if (_edit == null || !CanEditHand(_editLeft) || !TryGetEditedWorld(out Vector3 now, out Quaternion nowRotation) || !TryGetPivot(out Vector3 pivot))
            {
                return;
            }

            Quaternion turn = rotation * Quaternion.Inverse(nowRotation);
            Vector3 move = position - (pivot + (turn * (now - pivot)));
            Vector3 pivotLocal = Quaternion.Inverse(nowRotation) * (pivot - now);
            Record("grip", () => ShiftWorld(move, turn), true);

            // A carry, throw or point grip is stored, so another number typed before the body poses again starts from this one.
            // A combat hold reads the scene's own pose, which the next frame has.
            _worldCached = Context != ViewerHoldContext.Combat;
            _worldPosition = position;
            _worldRotation = rotation;
            _worldPivotLocal = pivotLocal;
        }

        /// <summary>The thing the numbers edit: the item in the edited hand, the weapon, or the grip marker of a hand on a placed weapon.</summary>
        private Transform EditedThing()
        {
            if (!_active || _edit == null)
            {
                return null;
            }

            ViewerItemPositioning positioning = _viewer.ItemPositioning;
            if (Context != ViewerHoldContext.Combat)
            {
                return ItemRootOf(EditedSlot);
            }

            switch (CombatTarget)
            {
                case ViewerCombatTarget.Weapon:
                    return positioning.HeldItemRoot;
                case ViewerCombatTarget.OtherHand:
                    return positioning.SecondaryGrip;
                default:
                    return Placed ? positioning.PrimaryGrip : HandMovesOnWeapon ? positioning.PrimaryHand : positioning.HeldItemRoot;
            }
        }

        /// <summary>The point the gizmo turns about: where it sits.</summary>
        private bool TryGetPivot(out Vector3 pivot)
        {
            if (_worldCached)
            {
                pivot = _worldPosition + (_worldRotation * _worldPivotLocal);
                return true;
            }

            bool built = Context == ViewerHoldContext.Combat ? TryBuildCombatFrame() : TryBuildFrame(out _);
            pivot = _frame.Anchor;
            return built;
        }
    }
}
