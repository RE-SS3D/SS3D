using System.Collections.Generic;
using FishNet.Object;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Entities;
using SS3D.Systems.Health;
using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>World-owned surface fuel, scorch records and burning bodies. No client-authoritative damage.</summary>
    public sealed class NapalmSubSystem : NetworkSubSystem
    {
        private const float TickSeconds = 0.25f;
        public const int MaxBurningBodies = 64;
        private readonly NapalmPatchSet _fuel = new();
        private readonly List<HumanHealthController> _bodies = new();
        private readonly List<ZoneTargetCollider> _limbs = new();
        private readonly List<BurningBody> _burning = new();

        /// <summary>Every peer: the bodies on fire by object id, and when their fire goes out by itself (<see cref="Time.time"/>).</summary>
        private readonly Dictionary<int, float> _alight = new();
        private bool _dirty;
        private int _nextBodyId;
        private static SimulationChannel Channel => SimulationClock.GetOrCreate("napalm", TickSeconds, true);

        private sealed class BurningBody
        {
            public int Id;
            /// <summary>The person burning; null for a creature.</summary>
            public HumanHealthController Health;
            public ICreatureHealth Creature;
            public NetworkObject Body;
            public Collider Limb;
            public BodyZone Zone;
            public float Remaining;
            public float DamageCredit;
        }

        /// <summary>Every peer: a body caught fire, or one went out.</summary>
        public event System.Action BurningChanged;

        /// <summary>Any peer: whether <paramref name="body"/> is on fire, as far as this peer has heard.</summary>
        public static bool IsAlight(NetworkObject body) =>
            body != null && SubSystems.TryGet(out NapalmSubSystem napalm) && napalm != null
            && napalm._alight.TryGetValue(body.ObjectId, out float until) && until > Time.time;

        public override void OnStartServer()
        {
            base.OnStartServer();
            Channel.Subscribe(TickServer);
        }

        public override void OnStopServer()
        {
            Channel.Unsubscribe(TickServer);
            _fuel.Clear();
            _burning.Clear();
            _dirty = false;
            base.OnStopServer();
        }

        public override void OnStopClient()
        {
            NapalmSurfaceVfx.Clear();
            _alight.Clear();
            BurningChanged?.Invoke();
            base.OnStopClient();
        }

        public void Deposit(RaycastHit hit)
        {
            if (this.RefuseOnClient()) return;
            _fuel.Deposit(hit.collider, hit.point, hit.normal);
            _dirty = true;
        }

        /// <summary>
        /// Server: heat every tile the flame crosses, so a spray through plasma sets it alight (/tg/ flame_turf).
        /// </summary>
        public void ExposeSprayHeat(Vector3 muzzle, Vector3 direction, float distance)
        {
            if (!IsServerInitialized || !SubSystems.TryGet(out AtmosSubSystem atmos)) return;
            for (float d = 0f; d <= distance; d += NapalmSprayRules.HeatStep)
                atmos.ServerExposeHeat(muzzle + direction * d, NapalmSprayRules.FlameTemperature);
        }

        /// <summary>Spray contact and walking into a pool refresh one coating per body, never stacking DPS.</summary>
        public void Ignite(HumanHealthController health, BodyZone zone, Collider limb)
        {
            if (this.RefuseOnClient()) return;
            if (health == null || !health.IsServerInitialized || EntityInvincibility.IsInvincible(health)) return;
            foreach (BurningBody burning in _burning)
            {
                if (burning.Health != health) continue;
                burning.Remaining = NapalmPatchSet.BurnSeconds;
                _dirty = true;
                return;
            }
            Add(new BurningBody { Health = health, Body = health.NetworkObject, Limb = limb, Zone = zone });
        }

        /// <summary>A creature catches fire as a person does (npcs.md §6): one coating, refreshed on contact.</summary>
        public void Ignite(ICreatureHealth creature)
        {
            if (this.RefuseOnClient()) return;
            if (creature == null || !creature.CanBurn || !creature.Root.TryGetComponent(out NetworkObject body)) return;
            foreach (BurningBody burning in _burning)
            {
                if (burning.Creature != creature) continue;
                burning.Remaining = NapalmPatchSet.BurnSeconds;
                _dirty = true;
                return;
            }
            Add(new BurningBody { Creature = creature, Body = body, Limb = body.GetComponentInChildren<Collider>(), Zone = BodyZone.Chest });
        }

        private void Add(BurningBody burning)
        {
            if (_burning.Count >= MaxBurningBodies) _burning.RemoveAt(0);
            burning.Id = --_nextBodyId;
            burning.Remaining = NapalmPatchSet.BurnSeconds;
            _burning.Add(burning);
            _dirty = true;
        }

        /// <summary>Coats the body at the limb closest to a burning point (blowback onto the shooter).</summary>
        public void IgniteNearest(HumanHealthController health, Vector3 point)
        {
            if (this.RefuseOnClient()) return;
            if (health == null) return;
            _limbs.Clear();
            health.GetComponentsInChildren(true, _limbs);
            ZoneTargetCollider nearest = null;
            Collider nearestLimb = null;
            float best = float.MaxValue;
            foreach (ZoneTargetCollider zone in _limbs)
            {
                Collider limb = zone.GetComponent<Collider>();
                if (limb == null || !limb.enabled) continue;
                float distance = limb.bounds.SqrDistance(point);
                if (distance >= best) continue;
                best = distance;
                nearest = zone;
                nearestLimb = limb;
            }
            if (nearest != null) Ignite(health, nearest.Zone, nearestLimb);
        }

        public void ClearFuel()
        {
            if (this.RefuseOnClient()) return;
            _fuel.Clear();
            _burning.Clear();
            _dirty = false;
            ObserversSyncPatches(System.Array.Empty<NapalmPatchSnapshot>());
        }

        /// <summary>Puts out the burning fuel and people where <paramref name="reached"/> says the water lands. Scorches stay.</summary>
        public void ServerDouse(System.Predicate<Vector3> reached)
        {
            if (this.RefuseOnClient()) return;
            foreach (NapalmPatchSet.Patch patch in _fuel.Patches)
            {
                // Off the surface, so fuel on a wall's face counts as in the room.
                if (patch.Remaining <= 0f || patch.Surface == null || !reached(patch.Point + (patch.Normal * 0.3f))) continue;
                patch.Remaining = 0f;
                _dirty = true;
            }
            for (int i = _burning.Count - 1; i >= 0; i--)
            {
                if (_burning[i].Body == null || !reached(_burning[i].Body.transform.position)) continue;
                _burning.RemoveAt(i);
                _dirty = true;
            }
        }

        private void TickServer()
        {
            if (!IsServerInitialized) return;
            _dirty |= _fuel.Step(TickSeconds);
            bool surfaceBurning = false;
            foreach (NapalmPatchSet.Patch patch in _fuel.Patches)
                if (patch.Remaining > 0f) { surfaceBurning = true; break; }
            if (surfaceBurning) ExposeBurningPatches();
            if (surfaceBurning)
            {
                SceneRegistry<HumanHealthController>.CopyTo(_bodies);
                foreach (HumanHealthController health in _bodies)
                {
                    if (health == null || !health.IsServerInitialized || EntityInvincibility.IsInvincible(health)) continue;
                    _limbs.Clear();
                    health.GetComponentsInChildren(true, _limbs);
                    foreach (NapalmPatchSet.Patch patch in _fuel.Patches)
                    {
                        if (patch.Remaining <= 0f) continue;
                        bool touching = false;
                        foreach (ZoneTargetCollider zone in _limbs)
                        {
                            Collider limb = zone.GetComponent<Collider>();
                            if (!NapalmSprayRules.Touches(patch.Point, patch.Normal, limb)) continue;
                            Ignite(health, zone.Zone, limb);
                            touching = true;
                            break;
                        }
                        if (touching) break;
                    }
                }
                IgniteCreaturesOnPatches();
            }
            for (int i = _burning.Count - 1; i >= 0; i--)
            {
                BurningBody burning = _burning[i];
                if (burning.Body == null || !burning.Body.IsServerInitialized || !burning.Body.gameObject.activeInHierarchy
                    || burning.Creature is { CanBurn: false })
                {
                    _burning.RemoveAt(i);
                    _dirty = true;
                    continue;
                }
                if (burning.Health != null) CharacterSoot.ServerExposeZone(burning.Health, burning.Zone, TickSeconds);
                // Coalesce continuous exposure: flat armor absorption must not erase every 0.25-second micro-hit.
                burning.DamageCredit += TickSeconds;
                if (burning.DamageCredit >= 1f)
                {
                    if (burning.Creature != null) burning.Creature.ServerBurn(NapalmPatchSet.BurnPerSecond);
                    else burning.Health.ApplyDamage(burning.Zone, 0f, NapalmPatchSet.BurnPerSecond);
                    burning.DamageCredit -= 1f;
                }
                FireRoll roll = burning.Health != null && burning.Health.TryGetComponent(out FireRoll its) && its.IsRolling ? its : null;
                burning.Remaining -= roll != null ? TickSeconds * FireRollRules.BurnsOutTimes : TickSeconds;
                if (burning.Remaining > 0f) continue;
                if (roll != null) roll.ServerBurnedOut();
                _burning.RemoveAt(i);
                _dirty = true;
            }
            // Clients count fuel down locally; only starts, refreshes, expiries and surface moves are sent.
            if (!_dirty) return;
            _dirty = false;
            NapalmPatchSnapshot[] snapshot = new NapalmPatchSnapshot[_fuel.Patches.Count + _burning.Count];
            for (int i = 0; i < _fuel.Patches.Count; i++)
            {
                NapalmPatchSet.Patch patch = _fuel.Patches[i];
                snapshot[i] = new NapalmPatchSnapshot
                {
                    Id = patch.Id, Point = patch.Point, Normal = patch.Normal, Remaining = patch.Remaining,
                };
            }
            for (int i = 0; i < _burning.Count; i++)
            {
                BurningBody burning = _burning[i];
                snapshot[_fuel.Patches.Count + i] = new NapalmPatchSnapshot
                {
                    Id = burning.Id, IsBody = true, BodyObjectId = burning.Body.ObjectId, Zone = burning.Zone,
                    Point = burning.Limb != null ? burning.Limb.bounds.center : burning.Body.transform.position + Vector3.up,
                    Normal = Vector3.up, Remaining = burning.Remaining,
                };
            }
            ObserversSyncPatches(snapshot);
        }

        private void IgniteCreaturesOnPatches()
        {
            IReadOnlyList<ICreatureHealth> creatures = SceneRegistry<ICreatureHealth>.All;
            for (int i = creatures.Count - 1; i >= 0; i--)
            {
                ICreatureHealth creature = creatures[i];
                if (!creature.CanBurn) continue;
                Collider body = creature.Root.GetComponentInChildren<Collider>();
                foreach (NapalmPatchSet.Patch patch in _fuel.Patches)
                {
                    if (patch.Remaining <= 0f || !NapalmSprayRules.Touches(patch.Point, patch.Normal, body)) continue;
                    Ignite(creature);
                    break;
                }
            }
        }

        /// <summary>A burning patch is an open flame on its tile: plasma there catches while it burns.</summary>
        private void ExposeBurningPatches()
        {
            if (!SubSystems.TryGet(out AtmosSubSystem atmos)) return;
            foreach (NapalmPatchSet.Patch patch in _fuel.Patches)
            {
                // Lift off the surface so fuel on a wall face heats the room side, not the wall tile.
                if (patch.Remaining > 0f)
                    atmos.ServerExposeHeat(patch.Point + patch.Normal * 0.3f, NapalmSprayRules.FlameTemperature);
            }
        }

        [ObserversRpc(BufferLast = true, RunLocally = true)]
        private void ObserversSyncPatches(NapalmPatchSnapshot[] patches)
        {
            NapalmSurfaceVfx.Sync(patches);
            _alight.Clear();
            foreach (NapalmPatchSnapshot patch in patches)
            {
                if (patch.IsBody) _alight[patch.BodyObjectId] = Time.time + patch.Remaining;
            }

            BurningChanged?.Invoke();
        }
    }
}
