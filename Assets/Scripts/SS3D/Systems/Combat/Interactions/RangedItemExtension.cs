using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Combat.Interactions
{
    /// <summary>
    /// An item that is held and aimed as a gun is, whether or not it shoots: how it sits in the hands (<see cref="HoldStyle"/>, a
    /// pistol held out in one hand or a rifle at the shoulder or from the hip), where it points from (<see cref="Muzzle"/>), and
    /// that the other hand can go on it (<see cref="TwoHandGripInteraction"/>). The hold, the grip, the stance and the aim
    /// (<see cref="TwoHandedWeaponRules"/>, the body bridge and the procedural body) read this, never the gun. What the item does
    /// when aimed is its own: a gun fires (<see cref="RangedWeaponItemExtension"/>, which is one), a tool that isn't a gun does
    /// what its <c>IAimedTool</c> does (the rapid pipe dispenser).
    /// </summary>
    public class RangedItemExtension : MonoBehaviour, IInteractionSourceExtension
    {
        [Tooltip("How it is held and aimed. A gun takes its own from its profile.")]
        [SerializeField] private WeaponHoldStyle _holdStyle = WeaponHoldStyle.Pistol;
        [Tooltip("The end that points, its forward the way it points: the aim turns it onto the aim point. Wired by the prefab recipe.")]
        [SerializeField] private Transform _muzzle;

        /// <summary>How it is held and aimed.</summary>
        public virtual WeaponHoldStyle HoldStyle => _holdStyle;

        /// <summary>The muzzle transform when the prefab recipe has wired one; otherwise a child named Muzzle, or null.</summary>
        public Transform Muzzle => _muzzle != null ? _muzzle : transform.Find("Muzzle");

        /// <summary>
        /// World pose for the aim and the muzzle flash. Uses the wired socket when present; otherwise a short offset along the
        /// item's forward.
        /// </summary>
        public void GetMuzzleWorldPose(out Vector3 position, out Vector3 forward)
        {
            Transform muzzle = Muzzle;
            if (muzzle != null && muzzle != transform)
            {
                position = muzzle.position;
                forward = muzzle.forward.sqrMagnitude > 0.0001f ? muzzle.forward.normalized : transform.forward;
                return;
            }

            forward = transform.forward.sqrMagnitude > 0.0001f ? transform.forward.normalized : Vector3.forward;
            position = transform.position + (forward * 0.35f);
        }

        /// <summary>Anything aimed this way takes both hands, as any gun is held with one.</summary>
        public virtual void GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
            interactions.Add(InteractionEntry.SourceOnly(new TwoHandGripInteraction(this)));
        }

        /// <summary>
        /// Prefab setup: makes <paramref name="root"/> an item aimed with <paramref name="holdStyle"/>, pointing from a Muzzle
        /// child at <paramref name="muzzlePosition"/>, forward along <paramref name="muzzleRotation"/>, in the item's own space.
        /// For an item that isn't a gun; a gun's recipe sets up its <see cref="RangedWeaponItemExtension"/>.
        /// </summary>
        public static RangedItemExtension SetUp(GameObject root, WeaponHoldStyle holdStyle, Vector3 muzzlePosition, Quaternion muzzleRotation)
        {
            if (!root.TryGetComponent(out RangedItemExtension ranged))
            {
                ranged = root.AddComponent<RangedItemExtension>();
            }

            Transform muzzle = root.transform.Find("Muzzle");
            if (muzzle == null)
            {
                muzzle = new GameObject("Muzzle").transform;
                muzzle.SetParent(root.transform, false);
            }

            muzzle.SetLocalPositionAndRotation(muzzlePosition, muzzleRotation);
            ranged._holdStyle = holdStyle;
            ranged._muzzle = muzzle;
            return ranged;
        }
    }
}
