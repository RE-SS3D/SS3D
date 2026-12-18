using SS3D.Core;
using SS3D.Systems.Area;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.Serialization;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Resolves door access requirements from a per-door override or the destination area default.
    /// </summary>
    [RequireComponent(typeof(AuthLogDeviceBehaviour))]
    public sealed class AirLockAccessGate : MonoBehaviour
    {
        [SerializeField]
        private bool _requireAccess = true;

        // Old prefab masks described the door skin (civilian/security), not an authored exception.
        [FormerlySerializedAs("_overrideRequiredAccessBits")]
        [SerializeField]
        private ulong _fallbackRequiredAccessBits;

        private AuthLogDeviceBehaviour _authLogDevice;

        // Server, this round: an admin's changes (the admin inspector). Not saved with the map.
        private bool _emergencyAccess;
        private bool _hasOverride;
        private AccessMask _overrideAccess;
        private bool _overrideNeedsAll = true;

        public IAuthLogDevice AuthLogDevice => _authLogDevice;

        /// <summary>/tg/ emergency access: anyone with a body opens it, ID or not.</summary>
        public bool EmergencyAccess => _emergencyAccess;

        /// <summary>True when an admin set this door's access, in place of its room's.</summary>
        public bool HasAccessOverride => _hasOverride;

        /// <summary>False when any one of the required levels will do; only an admin's access can say so.</summary>
        public bool NeedsAll => !_hasOverride || _overrideNeedsAll;

        /// <summary>Server: turns emergency access on or off.</summary>
        public void ServerSetEmergencyAccess(bool on) => _emergencyAccess = on;

        /// <summary>Server: this door asks for <paramref name="required"/> (none: anyone), all of it or any one level.</summary>
        public void ServerSetRequiredAccess(AccessMask required, bool needsAll)
        {
            _hasOverride = true;
            _overrideAccess = required;
            _overrideNeedsAll = needsAll;
        }

        /// <summary>Server: back to the room's access.</summary>
        public void ServerClearRequiredAccess()
        {
            _hasOverride = false;
            _overrideAccess = AccessMask.None;
            _overrideNeedsAll = true;
        }

        private void Awake()
        {
            _authLogDevice = GetComponent<AuthLogDeviceBehaviour>();
        }

        public AccessMask ResolveRequiredAccess()
        {
            if (_hasOverride)
            {
                return _overrideAccess;
            }

            if (!_requireAccess)
            {
                return AccessMask.None;
            }

            TryGetAreaRecord(out AreaRecord record);
            return ResolveAreaRequiredAccess(record, new AccessMask(_fallbackRequiredAccessBits));
        }

        /// <summary>Assigned room metadata overrides legacy door-skin defaults, including public rooms.</summary>
        public static AccessMask ResolveAreaRequiredAccess(AreaRecord record, AccessMask fallback)
        {
            if (record == null)
                return fallback;

            return !record.DefaultRequiredAccess.IsNone
                ? record.DefaultRequiredAccess
                : AreaAccessDefaults.FromParentTag(record.ParentTag);
        }

        public bool TryAuthorizeCollider(Collider other, out HumanInventory inventory, out AccessCheckResult result)
        {
            inventory = other != null ? other.GetComponentInParent<HumanInventory>() : null;
            return TryAuthorizeInventory(inventory, out result);
        }

        /// <summary>
        /// Server: whether a card holding <paramref name="held"/> opens the door, for a passer that carries no inventory (a
        /// bot). Nothing is written to the access log.
        /// </summary>
        public bool Allows(AccessMask held)
        {
            if ((!_requireAccess && !_hasOverride) || _emergencyAccess)
            {
                return true;
            }

            AccessMask required = ResolveRequiredAccess();
            return NeedsAll ? held.HasAll(required) : held.HasAny(required);
        }

        public bool TryAuthorizeInventory(HumanInventory inventory, out AccessCheckResult result)
        {
            result = AccessCheckResult.Fail(AccessCheckFailureReason.NoCredential);

            if (!_requireAccess && !_hasOverride)
            {
                result = AccessCheckResult.Pass(new CrewRecordId(CrewRecordId.None), AccessMask.None);
                return true;
            }

            if (inventory == null)
            {
                return false;
            }

            if (_emergencyAccess)
            {
                result = AccessCheckResult.Pass(new CrewRecordId(CrewRecordId.None), AccessMask.None);
                return true;
            }

            AccessMask required = ResolveRequiredAccess();
            if (required.IsNone)
            {
                result = AccessCheckResult.Pass(new CrewRecordId(CrewRecordId.None), AccessMask.None);
                return true;
            }

            if (!SubSystems.TryGet(out IdAccessSubSystem idAccess))
            {
                return false;
            }

            result = idAccess.CheckAccess(inventory, required, _authLogDevice, NeedsAll);
            return result.Passed;
        }

        private bool TryGetAreaRecord(out AreaRecord record)
        {
            record = null;

            if (!SubSystems.TryGet(out AreaSubSystem areaSubSystem)
                || !SubSystems.TryGet(out TileSubSystem tileSubSystem))
            {
                return false;
            }

            TileCoord coord = tileSubSystem.QueryService.WorldToTile(transform.position);
            return areaSubSystem.TryGetAreaForTile(coord, out record);
        }
    }
}
