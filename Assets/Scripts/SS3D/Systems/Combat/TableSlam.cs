using SS3D.Core;
using SS3D.Systems.Entities.Grabbing;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Health;
using SS3D.Systems.Stamina;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// Someone on their way from the holder's arms onto a table (combat.md §5), on the server: carried up and over its edge,
    /// tipping forward, then dropped on it hard. What it does to them and to a glass table comes when they land. They lie across
    /// it with their legs over the holder's side, and get up on top of it as they would off the floor.
    /// </summary>
    internal sealed class TableSlam : IBodyFlight
    {
        /// <summary>The way up and over takes this long, seconds, and the drop no longer than this.</summary>
        private const float LiftSeconds = 0.3f;
        private const float DropSeconds = 0.4f;

        /// <summary>The drop starts with the hips this high over the table, m, at this speed, m/s, and is over this near it, m.</summary>
        private const float LiftHeight = 0.45f;
        private const float DropSpeed = 3.5f;
        private const float RestHeight = 0.25f;

        /// <summary>The hips land this far short of the table's middle, m, so that chest and head are on it too.</summary>
        private const float HipsShort = 0.2f;

        private const float MostSpeed = 8f;
        private const float MostTurn = 7f;

        /// <summary>The holder's body is no obstacle to them for this long, seconds.</summary>
        private const float PassSeconds = 1.2f;

        /// <summary>More than any glass table takes.</summary>
        private const float GlassForce = 50f;

        private readonly BodyDraggable _body;
        private readonly PlacedTileObject _table;
        private readonly GrabStage _stage;
        private readonly Rigidbody[] _bones;
        private readonly Transform _hips;
        private readonly Transform _head;
        private readonly BodyPass _pastHolder;
        private readonly BodyPass _pastTable;
        private readonly Vector3 _way;
        private readonly Vector3 _top;
        private readonly Vector3 _start;
        private float _flown;
        private bool _dropped;
        private bool _landed;

        private TableSlam(BodyDraggable body, Component holder, PlacedTileObject table, GrabStage stage)
        {
            _body = body;
            _table = table;
            _stage = stage;
            _bones = body.GetComponentsInChildren<Rigidbody>();
            Animator animator = body.GetComponent<Animator>();
            _hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            _head = animator.GetBoneTransform(HumanBodyBones.Head);
            _top = TileMaps.CentreOf(new TileCoord(table.MapId, table.WorldOrigin), table.tileObjectSO.surfaceHeight);
            _way = _top - holder.transform.position;
            _way.y = 0f;
            _way.Normalize();
            _start = _hips.position;
            _pastHolder = new BodyPass(body, holder);
            _pastTable = new BodyPass(body, table);
        }

        /// <summary>Server: out of the holder's grip and onto <paramref name="table"/>.</summary>
        public static void ServerSlam(BodyDraggable held, Component holder, PlacedTileObject table)
        {
            GrabStage stage = held.Grab.Stage;
            held.ServerSetDrag(false, holder.transform);
            held.GetComponent<Ragdoll>().ServerKnockdownAtLeast(GrabRules.SlammedSeconds);
            held.ServerFly(new TableSlam(held, holder, table, stage));
        }

        public void ServerBegin()
        {
            _pastHolder.Begin();
            _pastTable.Begin();
        }

        public bool ServerTick()
        {
            _flown += Time.fixedDeltaTime;
            if (_flown < LiftSeconds)
            {
                Carry(LiftSeconds - _flown);
                return true;
            }

            if (!_dropped)
            {
                _dropped = true;
                _pastTable.End();
                Move(Vector3.down * DropSpeed, Vector3.zero);
            }
            else if (!_landed && (_hips.position.y - _top.y < RestHeight || _flown > LiftSeconds + DropSeconds))
            {
                _landed = true;
                Land();
            }

            if (_flown < PassSeconds)
            {
                return true;
            }

            ServerEnd();
            return false;
        }

        public void ServerEnd()
        {
            _pastTable.End();
            _pastHolder.End();
        }

        /// <summary>One step of the way up and over: up first, so the edge is cleared, and turned to lie along the way.</summary>
        private void Carry(float left)
        {
            float step = Time.fixedDeltaTime;
            float done = Mathf.Clamp01((_flown + step) / LiftSeconds);
            Vector3 over = _top - (_way * HipsShort) + (Vector3.up * LiftHeight);
            Vector3 next = Vector3.Lerp(_start, over, Mathf.SmoothStep(0f, 1f, done));
            next.y = Mathf.Lerp(_start.y, over.y, 1f - ((1f - done) * (1f - done)));
            Quaternion.FromToRotation(_head.position - _hips.position, _way).ToAngleAxis(out float angle, out Vector3 axis);
            float turn = Mathf.Min(angle * Mathf.Deg2Rad / Mathf.Max(left, step), MostTurn);
            Move(Vector3.ClampMagnitude((next - _hips.position) / step, MostSpeed), axis * turn);
        }

        /// <summary>The whole body as one, about its hips.</summary>
        private void Move(Vector3 velocity, Vector3 spin)
        {
            foreach (Rigidbody bone in _bones)
            {
                if (bone != null && !bone.isKinematic)
                {
                    bone.linearVelocity = velocity + Vector3.Cross(spin, bone.worldCenterOfMass - _hips.position);
                    bone.angularVelocity = spin;
                }
            }
        }

        private void Land()
        {
            bool choked = _stage == GrabStage.Choke;
            if (_body.TryGetComponent(out HumanHealthController health))
            {
                health.ApplyDamage(choked ? BodyZone.Head : BodyZone.Chest, choked ? GrabRules.SlamHeadBrute : GrabRules.SlamBrute, 0f);
            }

            if (_body.TryGetComponent(out StaminaController stamina))
            {
                stamina.ServerDepleteStamina(Mathf.Min(choked ? GrabRules.SlamChokedStamina : GrabRules.SlamStamina, stamina.ServerCurrentStaminaAbsolute));
            }

            if (_table == null)
            {
                return;
            }

            TileObjectSo so = _table.tileObjectSO;
            if (StructuralIntegrityRules.IsGlassTable(so) && SubSystems.TryGet(out StructuralDamageSubSystem structural))
            {
                structural.TryApplyStructuralDamage(new TileCoord(_table.MapId, _table.WorldOrigin), GlassForce, StructuralDamageSource.Other, _top, Vector3.up);
            }
            else if (SubSystems.TryGet(out TileSubSystem tiles))
            {
                tiles.ServerNotifyStructuralImpact(_top, Vector3.zero, StructuralMaterials.Resolve(so), StructuralImpactCue.Hit);
            }
        }
    }
}
