using System;
using System.Collections;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Health;
using SS3D.Systems.Npc;
using SS3D.Utils;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:carp (npc-foundation-carp plan): a remote client sees the server's space carp swim, bite,
    /// flinch and die on its model, and one that rejoins finds the corpse already lying on the floor.
    /// </summary>
    public sealed class CarpAutomation : IRemoteProofSteps
    {
        /// <summary>A bite's clip is over by now, so a hit shows as a flinch (seconds).</summary>
        private const float AfterBiteSeconds = 1.1f;

        /// <summary>A replayed death clip takes 1.4 s; a corpse must already lie still this soon after it appears (seconds).</summary>
        private const float CorpseSettleSeconds = 0.5f;

        public bool Handles(string opcode) => opcode is "carp_attacks" or "assert_carp_seen" or "assert_carp_corpse";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds) => opcode switch
        {
            "carp_attacks" => Attacks(timeoutSeconds),
            "assert_carp_seen" => AssertSeen(timeoutSeconds),
            "assert_carp_corpse" => AssertCorpse(timeoutSeconds),
            _ => throw new InvalidOperationException($"CarpAutomation has no step {opcode}"),
        };

        /// <summary>Server: a carp goes for a remote body, bites twice, is hurt once and then killed.</summary>
        private static IEnumerator Attacks(float timeoutSeconds)
        {
            NpcSubSystem npcs = SubSystems.Get<NpcSubSystem>();
            NpcActor prefab = null;
            if (NpcCatalog.Instance == null || !NpcCatalog.Instance.TryGet("carp", out prefab))
                throw new InvalidOperationException("carp_attacks: the catalog has no carp");

            Vector3 spot = SpotNear(npcs.Navigator, prefab.Profile, RemoteBody().transform.position);
            NpcActor carp = npcs.ServerSpawn(prefab, spot, Quaternion.identity);
            int bites = 0;
            carp.BiteStarted += () => bites++;

            yield return Wait(() => bites >= 2, timeoutSeconds, "carp_attacks two bites");
            yield return new WaitForSeconds(AfterBiteSeconds);
            Hit(carp, 10f);
            yield return new WaitForSeconds(AfterBiteSeconds);
            Hit(carp, carp.Profile.MaxHealth);
            TestSignal.Emit(nameof(CarpAutomation), "CarpKilled", $"bites={bites}");
        }

        private static void Hit(NpcActor carp, float brute) =>
            carp.Health.ServerApplyHit(new CreatureHit(brute, 0f, 0f, 0f, carp.transform.position + carp.transform.forward));

        /// <summary>An open tile a few metres from the body with a clear line to it, so the carp notices and has to swim.</summary>
        private static Vector3 SpotNear(NpcNavigator navigator, NpcProfile profile, Vector3 body)
        {
            for (int distance = 4; distance >= 2; distance--)
            {
                for (int angle = 0; angle < 360; angle += 45)
                {
                    Vector3 spot = navigator.ToWorld(navigator.ToCell(body + (Quaternion.Euler(0f, angle, 0f) * Vector3.forward * distance)));
                    spot.y = profile.HoverHeight;
                    if (navigator.IsPassableNow(profile.NavMode, navigator.ToCell(spot)) && LineOfSight.HasLineOfSightInto(spot,
                        new Vector3(body.x, spot.y, body.z), LayerMask.GetMask("Default", "Walls")))
                    {
                        return spot;
                    }
                }
            }

            throw new InvalidOperationException($"carp_attacks: no open tile near {body}");
        }

        private static Entity RemoteBody()
        {
            foreach (Entity body in SubSystems.Get<EntitySubSystem>().SpawnedPlayers)
            {
                if (body != null && !body.IsOwner)
                    return body;
            }

            throw new InvalidOperationException("carp_attacks: no remote body");
        }

        /// <summary>Client: everything the carp does, as its own copy draws it.</summary>
        private static IEnumerator AssertSeen(float timeoutSeconds)
        {
            yield return Wait(() => Carp() != null, timeoutSeconds, "assert_carp_seen a carp");
            NpcActor carp = Carp();
            Animator animator = carp.GetComponentInChildren<Animator>();
            Vector3 start = carp.transform.position;
            bool swam = false, bit = false, flinched = false, died = false, told = false;
            void Bitten(string biter) => told |= biter == carp.DisplayName;
            NpcActor.LocalPlayerBitten += Bitten;
            yield return Wait(() =>
            {
                AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
                swam |= state.IsName("Swim") && animator.GetFloat("Speed") > 1f && (carp.transform.position - start).magnitude > 0.5f;
                bit |= state.IsName("Attack");
                flinched |= state.IsName("Hit");
                died |= state.IsName("Death") && state.normalizedTime < 0.9f;
                return swam && bit && flinched && died && told;
            }, timeoutSeconds, "assert_carp_seen", () => $"swam={swam} bit={bit} flinched={flinched} died={died} told={told}");
            NpcActor.LocalPlayerBitten -= Bitten;
            TestSignal.Emit(nameof(CarpAutomation), "CarpSeen");
        }

        /// <summary>Client: a corpse from before it joined lies dead and still at once; its death doesn't play again.</summary>
        private static IEnumerator AssertCorpse(float timeoutSeconds)
        {
            yield return Wait(() => Carp() != null, timeoutSeconds, "assert_carp_corpse a carp");
            NpcActor carp = Carp();
            Animator animator = carp.GetComponentInChildren<Animator>();
            yield return Wait(() => carp.IsDead && animator.GetCurrentAnimatorStateInfo(0) is var state && state.IsName("Death")
                && state.normalizedTime >= 1f, CorpseSettleSeconds, "assert_carp_corpse lying still");
            TestSignal.Emit(nameof(CarpAutomation), "CarpCorpseSeen", $"y={carp.transform.position.y:F2}");
        }

        private static NpcActor Carp() => SceneRegistry<NpcActor>.All.Count > 0 ? SceneRegistry<NpcActor>.All[0] : null;

        private static IEnumerator Wait(Func<bool> condition, float timeoutSeconds, string label, Func<string> detail = null)
        {
            float startTime = Time.time;
            while (!condition())
            {
                if (Time.time - startTime > timeoutSeconds)
                    throw new TimeoutException($"Timed out after {timeoutSeconds}s waiting for {label} {detail?.Invoke()}");
                yield return null;
            }
        }
    }
}
