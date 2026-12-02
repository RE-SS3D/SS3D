using FishNet;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:oneshots: the server starts a run of one-shots on a remote body, and that client checks its
    /// Animator played each one as sent, in order, not the one before it again.
    /// </summary>
    public static class OneShotAutomation
    {
        /// <summary>The flinch strengths the server sends, in order; a stagger always flinches at 3.</summary>
        private static readonly byte[] Sent = { 1, 3, 2 };

        /// <summary>The aim pitch a watching client sends, so the server starts only once it watches (degrees).</summary>
        private const float WatchingPitch = -37f;

        private static readonly List<string> Played = new();
        private static AnimationOrchestrator _watched;
        private static HumanoidBodyStateMachine _watchedBody;

        public static bool Handles(string opcode) => opcode is "watch_oneshots" or "oneshots_to_client" or "assert_oneshots";

        public static IEnumerator Run(string opcode, float timeoutSeconds) => opcode switch
        {
            "watch_oneshots" => WatchOwnBody(),
            "oneshots_to_client" => SendToRemoteBody(timeoutSeconds),
            "assert_oneshots" => AssertPlayedAsSent(timeoutSeconds),
            _ => throw new InvalidOperationException($"OneShotAutomation has no step {opcode}"),
        };

        /// <summary>Client: records every one-shot the owned body's Animator starts, and tells the server it is watching.</summary>
        private static IEnumerator WatchOwnBody()
        {
            if (!SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity own))
            {
                throw new InvalidOperationException("watch_oneshots: no owned body");
            }

            Played.Clear();
            _watched = own.GetComponent<AnimationOrchestrator>();
            _watchedBody = own.GetComponent<HumanoidBodyStateMachine>();
            _watched.OnTriggerFired += Record;
            _watchedBody.SubmitAim(own.transform.eulerAngles.y, WatchingPitch);
            yield break;
        }

        /// <summary>The variant is the snapshot's as the trigger fires: the one the orchestrator just played.</summary>
        private static void Record(AnimationTriggerId trigger) => Played.Add($"{trigger}:{_watchedBody.Snapshot.AttackVariant}");

        /// <summary>
        /// Server: a flinch, a stagger and a flinch on the first remote body that watches (<see cref="WatchOwnBody"/>), each once
        /// the last has settled. Each differs from
        /// the one before, so a client that replays the previous one-shot shows it.
        /// </summary>
        private static IEnumerator SendToRemoteBody(float timeoutSeconds)
        {
            HumanoidBodyStateMachine body = null;
            float start = Time.time;
            while (body == null)
            {
                foreach (Entity player in SubSystems.Get<EntitySubSystem>().SpawnedPlayers)
                {
                    HumanoidBodyStateMachine remote = player != null && !player.IsOwner ? player.GetComponent<HumanoidBodyStateMachine>() : null;
                    if (remote != null && Mathf.Abs(remote.AimPitch - WatchingPitch) < 0.5f)
                    {
                        body = remote;
                    }
                }

                if (body == null && Time.time - start > timeoutSeconds)
                {
                    throw new TimeoutException("oneshots_to_client: no remote body is watching its one-shots");
                }

                yield return null;
            }

            foreach (byte strength in Sent)
            {
                if (strength == 3)
                {
                    body.ApplyStagger(0.4f);
                }
                else
                {
                    body.ApplyFlinch(strength);
                }

                yield return new WaitForSeconds(1.5f);
            }
        }

        /// <summary>Client: the owned body played one flinch per one sent, at the strength sent.</summary>
        private static IEnumerator AssertPlayedAsSent(float timeoutSeconds)
        {
            float start = Time.time;
            while (Flinches().Count < Sent.Length && Time.time - start < timeoutSeconds)
            {
                yield return null;
            }

            yield return new WaitForSeconds(1f);
            if (_watched != null)
            {
                _watched.OnTriggerFired -= Record;
            }

            List<string> expected = new();
            foreach (byte strength in Sent)
            {
                expected.Add($"{AnimationTriggerId.Flinch}:{strength}");
            }

            string played = string.Join(", ", Played);
            TestSignal.Emit(_watched, "OneShotsPlayed", played);
            if (string.Join(", ", Flinches()) != string.Join(", ", expected))
            {
                throw new InvalidOperationException($"assert_oneshots: played [{played}], expected [{string.Join(", ", expected)}]");
            }
        }

        private static List<string> Flinches() => Played.FindAll(p => p.StartsWith(AnimationTriggerId.Flinch.ToString(), StringComparison.Ordinal));
    }
}
