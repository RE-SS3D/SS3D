using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;

namespace SS3D.Systems.Supermatter
{
    /// <summary>
    /// Where the crystal's arcs go, /tg/'s <c>supermatter_zap</c> (<c>SM/supermatter.dm</c>). An arc picks the best
    /// class of target in reach (coil 70% > grounding rod always > living 20% > machine 40% > object), jumps to one of
    /// them at random, loses energy there and jumps on from it until it's weaker than the cutoff; a rod takes all of
    /// it. 5% of hops fork in two, each 10% weaker. Whatever it hits but a rod can't be hit again for a second, and one
    /// arc never hits the same thing twice. Bikes, explosive and stun arcs are cut (plan decision 4).
    /// </summary>
    public sealed class SupermatterArcResolver
    {
        public const float CoilChance = 0.7f;
        public const float LivingChance = 0.2f;
        public const float MachineChance = 0.4f;
        public const float ForkChance = 0.05f;
        public const float ForkLoss = 0.1f;

        /// <summary>/tg/ <c>TRAIT_BEING_SHOCKED</c>: a hit target sits out this long (s).</summary>
        public const float ShockedSeconds = 1f;

        /// <summary>A living body takes the arc and passes on two thirds (/tg/ "meatsacks are conductive").</summary>
        public const float LivingPassDivisor = 1.5f;

        /// <summary>/tg/ <c>SEVERE_POWER_PENALTY_THRESHOLD</c> (MeV): arcs above it hurt and coils take double.</summary>
        public const float SeverePower = 7000f;

        /// <summary>/tg/ <c>CRITICAL_POWER_PENALTY_THRESHOLD</c> (MeV): coils take four times.</summary>
        public const float CriticalPower = 9000f;

        public const int MinRange = 2;
        public const int MaxRange = 7;

        /// <summary>A guard: real arcs end far sooner, on the cutoff.</summary>
        private const int MaxDepth = 32;

        private static readonly ProfilerMarker ResolveMarker = new("SS3D.Supermatter.Arcs");

        private readonly Dictionary<object, float> _shockedUntil = new();
        private readonly List<SupermatterArcSegment> _segments = new();
        private readonly List<SupermatterArcTarget> _candidates = new();
        private readonly List<SupermatterArcTarget> _pool = new();
        private readonly Stack<HashSet<object>> _spareHitSets = new();
        private readonly List<object> _expired = new();

        /// <summary>Every bolt drawn since <see cref="ClearSegments"/>.</summary>
        public IReadOnlyList<SupermatterArcSegment> Segments => _segments;

        public void ClearSegments() => _segments.Clear();

        /// <summary>
        /// Fires one arc of <paramref name="joules"/> from <paramref name="source"/>. <paramref name="power"/> is the
        /// crystal's MeV, which sets the coil multiplier and, with <paramref name="hurts"/>
        /// (/tg/ <c>ZAP_MOB_DAMAGE | ZAP_OBJ_DAMAGE</c>), how hard it shocks. <paramref name="now"/> is the crystal's clock (s).
        /// </summary>
        public void Fire(
            ISupermatterArcWorld world,
            in SupermatterArcTarget source,
            float range,
            float joules,
            float cutoff,
            float power,
            bool hurts,
            float now,
            System.Random random)
        {
            using (ResolveMarker.Auto())
            {
                ForgetExpired(now);
                HashSet<object> hit = RentHitSet();
                Zap(world, source, Mathf.RoundToInt(range), joules, cutoff, power, hurts, now, random, hit, 0);
                ReturnHitSet(hit);
            }
        }

        /// <summary>/tg/: 2 at 7000–9000 MeV and 4 above, so coils drain more of a strong arc.</summary>
        public static float CoilMultiplier(float power)
        {
            if (power > CriticalPower)
                return 4f;

            return power > SeverePower ? 2f : 1f;
        }

        /// <summary>/tg/ shock damage: <c>power / 200 − 10</c> with <c>ZAP_MOB_DAMAGE</c>, else 5–10.</summary>
        public static float ShockDamage(float power, bool hurts, System.Random random) =>
            hurts ? Mathf.Max(0f, power / 200f - 10f) : random.Next(5, 11);

        private void Zap(
            ISupermatterArcWorld world,
            SupermatterArcTarget from,
            int range,
            float joules,
            float cutoff,
            float power,
            bool hurts,
            float now,
            System.Random random,
            HashSet<object> hit,
            int depth)
        {
            if (joules <= 0f || cutoff <= 0f || joules < cutoff || depth >= MaxDepth)
                return;

            if (!TryPick(world, from, range, now, random, hit, out SupermatterArcTarget target, out SupermatterArcTargetKind hitAs))
                return;

            hit.Add(target.Handle);
            // /tg/'s rods never take TRAIT_BEING_SHOCKED: they catch every arc that reaches them.
            if (hitAs != SupermatterArcTargetKind.Rod)
                _shockedUntil[target.Handle] = now + ShockedSeconds;
            _segments.Add(new SupermatterArcSegment(from.Point, target.Point));

            switch (hitAs)
            {
                case SupermatterArcTargetKind.Coil:
                case SupermatterArcTargetKind.Rod:
                    float multiplier = CoilMultiplier(power);
                    joules = world.ZapAct(target, joules * multiplier, hurts) / multiplier;
                    break;
                case SupermatterArcTargetKind.Living:
                    world.Shock(target, ShockDamage(power, hurts, random));
                    joules /= LivingPassDivisor;
                    break;
                default:
                    joules = world.ZapAct(target, joules, hurts);
                    break;
            }

            float pressure = Mathf.Max(1f, world.PressureKpa(target.Tile));
            int nextRange = Mathf.RoundToInt(Mathf.Clamp(joules / pressure * 10f, MinRange, MaxRange));
            if (random.NextDouble() < ForkChance)
            {
                joules -= joules * ForkLoss;
                HashSet<object> forkHit = RentHitSet();
                forkHit.UnionWith(hit);
                Zap(world, target, nextRange, joules, cutoff, power, hurts, now, random, forkHit, depth + 1);
                ReturnHitSet(forkHit);
            }

            Zap(world, target, nextRange, joules, cutoff, power, hurts, now, random, hit, depth + 1);
        }

        /// <summary>
        /// /tg/'s pick: each candidate rolls for the best class it can still win, from its own class down; the best
        /// class any candidate won decides the pool, and one of that pool is chosen.
        /// </summary>
        private bool TryPick(
            ISupermatterArcWorld world,
            in SupermatterArcTarget from,
            int range,
            float now,
            System.Random random,
            HashSet<object> hit,
            out SupermatterArcTarget target,
            out SupermatterArcTargetKind hitAs)
        {
            target = default;
            hitAs = SupermatterArcTargetKind.Object;

            _candidates.Clear();
            world.Gather(from, range, _candidates);

            _pool.Clear();
            int best = -1;
            foreach (SupermatterArcTarget candidate in _candidates)
            {
                if (candidate.Handle == null || hit.Contains(candidate.Handle) || IsShocked(candidate.Handle, now))
                    continue;

                for (int kind = (int)candidate.Kind; kind >= 0 && kind >= best; kind--)
                {
                    // Bodies and rods are rungs of their own: a coil that misses its roll skips them, and a body is
                    // never a machine or an object.
                    if (IsOwnRung(kind) && (int)candidate.Kind != kind)
                        continue;
                    if (candidate.Kind == SupermatterArcTargetKind.Living && kind < (int)SupermatterArcTargetKind.Living)
                        break;

                    if (!Rolls((SupermatterArcTargetKind)kind, random))
                        continue;

                    if (kind > best)
                    {
                        _pool.Clear();
                        best = kind;
                    }

                    _pool.Add(candidate);
                    break;
                }
            }

            if (_pool.Count == 0)
                return false;

            target = _pool[random.Next(_pool.Count)];
            hitAs = (SupermatterArcTargetKind)best;
            return true;
        }

        private static bool IsOwnRung(int kind) =>
            kind is (int)SupermatterArcTargetKind.Living or (int)SupermatterArcTargetKind.Rod;

        private static bool Rolls(SupermatterArcTargetKind kind, System.Random random) => kind switch
        {
            SupermatterArcTargetKind.Coil => random.NextDouble() < CoilChance,
            SupermatterArcTargetKind.Living => random.NextDouble() < LivingChance,
            SupermatterArcTargetKind.Machine => random.NextDouble() < MachineChance,
            _ => true,
        };

        private bool IsShocked(object handle, float now) => _shockedUntil.TryGetValue(handle, out float until) && until > now;

        private void ForgetExpired(float now)
        {
            if (_shockedUntil.Count == 0)
                return;

            _expired.Clear();
            foreach (KeyValuePair<object, float> entry in _shockedUntil)
            {
                if (entry.Value <= now)
                    _expired.Add(entry.Key);
            }

            foreach (object key in _expired)
                _shockedUntil.Remove(key);
        }

        private HashSet<object> RentHitSet() => _spareHitSets.Count > 0 ? _spareHitSets.Pop() : new HashSet<object>();

        private void ReturnHitSet(HashSet<object> set)
        {
            set.Clear();
            _spareHitSets.Push(set);
        }
    }
}
