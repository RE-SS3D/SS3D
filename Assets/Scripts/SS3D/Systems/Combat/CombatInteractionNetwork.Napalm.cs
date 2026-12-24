using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Health;
using UnityEngine;
namespace SS3D.Systems.Combat
{
    public sealed partial class CombatInteractionNetwork
    {
        private readonly NapalmSpray _napalmSpray = new();

        private void ServerFireNapalm(RangedWeaponItemExtension weapon, Ray aimRay, Vector3 muzzle)
        {
            Vector3 centre = aimRay.direction.normalized;
            Vector3 endpoint = muzzle + centre * NapalmSprayRules.Range;
            bool landed = _napalmSpray.ServerFire(weapon, GetComponentInChildren<HumanHealthController>(), centre, muzzle);
            ClearMeleeAimPoint();
            // This endpoint defines aim only. Persistent flames come from actual server surface contacts,
            // never from the cursor point, and the spray itself always travels the full short-range fan.
            ServerNotifyRangedFireState(weapon, landed, false, endpoint, centre, endpoint, Vector3.zero);
        }
    }
}
