using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Furniture.TrashRoom
{
    /// <summary>
    /// Server: draws onto a belt or a mass driver what is stuck just beside it, where nothing else would ever move it: in the gap to
    /// a wall or a shut door, or on top of a machine the belts serve. What lies on open floor next to it stays there.
    /// </summary>
    internal sealed class CarrierEdge
    {
        private const float LookSeconds = 0.5f;

        /// <summary>How far past the edge a thing's middle may be, metres: to the middle of the wall there, no further.</summary>
        private const float Reach = 0.5f;
        private const float Half = 0.5f;

        /// <summary>To a little under the top of the walls, where a ledge may hold something.</summary>
        private const float Height = 2.4f;

        private const float Speed = 1.5f;

        private Collider[] _found = new Collider[64];
        private float _nextLook;

        /// <summary>Server: <paramref name="carrier"/> is a tile across, its things riding at world height <paramref name="top"/>.</summary>
        public void ServerTick(Transform carrier, float top)
        {
            if (Time.time < _nextLook)
            {
                return;
            }

            _nextLook = Time.time + (LookSeconds * Random.Range(0.8f, 1.2f));
            Vector3 middle = carrier.position;
            int map = TileMaps.TileOf(carrier).MapId;
            TileCoord own = ConveyorBelt.TileAt(middle, map);
            int count;
            while ((count = Physics.OverlapBoxNonAlloc(middle + (Vector3.up * (Height * 0.5f)), new Vector3(Half + Reach, Height * 0.5f, Half + Reach),
                _found, carrier.rotation, Physics.AllLayers, QueryTriggerInteraction.Ignore)) == _found.Length)
            {
                _found = new Collider[_found.Length * 2];
            }

            for (int i = 0; i < count; i++)
            {
                Rigidbody body = _found[i].attachedRigidbody;
                if (body != null && IsStuck(body.worldCenterOfMass, middle, own, map))
                {
                    Draw(body, middle, top);
                }
            }
        }

        /// <summary>Server: draws <paramref name="item"/> onto the carrier in the <paramref name="middle"/> of its tile.</summary>
        public static void ServerDrawItem(Item item, Rigidbody body, Vector3 middle, float top) =>
            BeltRide.ServerDraw(item, Toward(body, middle), top);

        private static bool IsStuck(Vector3 at, Vector3 middle, TileCoord own, int map)
        {
            float off = Mathf.Max(Mathf.Abs(at.x - middle.x), Mathf.Abs(at.z - middle.z)) - Half;
            if (off <= 0f || off > Reach || ConveyorBelt.TryGetAt(at, map, out IItemCarrier _))
            {
                return false;
            }

            return ConveyorBelt.IsShut(own, ConveyorBelt.TileAt(at, map)) || ConveyorBelt.TryGetAt(at, map, out Recycler _)
                || ConveyorBelt.TryGetAt(at, map, out StackingMachine _) || ConveyorBelt.TryGetAt(at, map, out DisposalUnit _);
        }

        private static Vector3 Toward(Rigidbody body, Vector3 middle)
        {
            Vector3 way = middle - body.worldCenterOfMass;
            way.y = 0f;
            return way.normalized * Speed;
        }

        private static void Draw(Rigidbody body, Vector3 middle, float top)
        {
            if (body.GetComponentInParent<Item>() is Item item && item != null)
            {
                ServerDrawItem(item, body, middle, top);
            }
            else if (body.GetComponentInParent<Ragdoll>() is Ragdoll ragdoll && ragdoll != null && ragdoll.IsRagdollPhase)
            {
                ragdoll.ServerWakeRagdoll();
                if (!body.isKinematic)
                {
                    Vector3 way = Toward(body, middle);
                    body.linearVelocity = new Vector3(way.x, Mathf.Max(body.linearVelocity.y, 0f), way.z);
                }
            }
        }
    }
}
