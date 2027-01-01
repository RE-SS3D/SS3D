using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Networking;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Audio;
using SS3D.Systems.Entities;
using SS3D.Systems.Health;
using SS3D.Systems.Inputs;
using SS3D.Systems.Rounds;
using SS3D.Systems.StructuralDamage;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using AudioType = SS3D.Systems.Audio.AudioType;
using Object = UnityEngine.Object;

namespace SS3D.Tests
{
    // Guards: a stopped round and a session left for the main menu leave no state behind for the next one: no static
    // holds or calls into a destroyed object, no clock channel keeps a subscriber, no input callback is bound to a
    // destroyed controller (contributor-scale debt E4, TECH_DEBT §1.34; #215) · Not cheaper because: needs a real round
    // unload and a real Leave on a networked host, with everything a round spawns
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Session)]
    public class SessionScopeScenarios : ScenarioFixture
    {
        // What process-wide code had wired up in the first session, for the rejoin after the Leave test.
        private static HashSet<string> WiringBeforeLeave;

        // The round test runs first, then Leave; the rejoin test boots a second session after it.
        [UnityTest]
        [Order(1)]
        public IEnumerator StoppingTheRound_LeavesNoWorldStateBehind()
        {
            // A skeleton is a body no list of people has, so nothing took it away with them.
            Entity dusted = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(Body.transform.position + (Vector3.back * 1.5f), Quaternion.identity);
            yield return Hold(0.5f);
            Assert.IsTrue(dusted.TryServerDust(out string refusal), refusal);
            yield return Hold(2f);
            Assert.AreEqual(1, Object.FindObjectsByType<HumanSkeleton>(FindObjectsSortMode.None).Length, "A skeleton lies there");

            IReadOnlyList<ResetCount> before = SessionScope.LastRoundReset;
            yield return ServerHelpers.StopRound();
            RoundSubSystem rounds = SubSystems.Get<RoundSubSystem>();
            yield return WaitFor(() => rounds.CurrentStationLoadState == StationLoadState.NotLoaded,
                "the station unloads after the round stops", 30f);
            yield return WaitFor(() => !ReferenceEquals(SessionScope.LastRoundReset, before),
                "the round reset runs after the unload settles", 10f);

            List<string> failures = new();
            if (Object.FindObjectsByType<HumanSkeleton>(FindObjectsSortMode.None).Length > 0)
                failures.Add("The stopped round's skeleton is still there");

            List<string> leaks = Leaks(SessionScope.LastRoundReset);
            if (leaks.Count > 0)
                failures.Add("Round resets found state that should already have gone:\n  " + string.Join("\n  ", leaks));

            List<string> destroyed = SessionLeakProbe.StaticsReferencingDestroyedObjects();
            if (destroyed.Count > 0)
                failures.Add("Statics still reference the stopped round's objects:\n  " + string.Join("\n  ", destroyed));

            Assert.IsEmpty(failures, string.Join("\n", failures));
        }

        // #215: when a session ended (leaving to the main menu), the body's controllers had already lost ownership
        // by OnDisable and skipped unsubscribing, so every later click NRE'd in the destroyed controller.
        [UnityTest]
        [Order(2)]
        public IEnumerator LeavingToMainMenu_LeavesNoSessionStateBehind()
        {
            yield return WaitFor(() => Body.IsOwner, "the host owns the scenario body");
            Entity body = Body;
            InputActionAsset inputs = SubSystems.Get<InputSubSystem>().Inputs.asset;

            // A sound with no parent (a gib's burst) used to leave its pooled source as a root of the hub's
            // DontDestroyOnLoad scene, so the Leave below failed only when one had happened to play.
            Assert.IsNotNull(SubSystems.Get<AudioSubSystem>().PlayAudioSourceLocal(AudioType.Sfx, GibAudio.Burst,
                body.transform.position, null), "a parentless sound plays before Leave");

            WiringBeforeLeave = SessionLeakProbe.ProcessWiring();
            IReadOnlyList<ResetCount> before = SessionScope.LastSessionReset;
            SubSystems.Get<NetworkSessionSubSystem>().LeaveToMainMenu();
            yield return WaitFor(() => body == null && SceneManager.GetActiveScene().name == Scenes.Launcher,
                "the session ends, the body is destroyed and the main menu loads", 30f);
            yield return WaitFor(() => !ReferenceEquals(SessionScope.LastSessionReset, before),
                "the session reset runs after the session's scene is gone", 15f);

            List<string> failures = new();
            List<string> leaks = Leaks(SessionScope.LastSessionReset);
            if (leaks.Count > 0)
                failures.Add("Session resets found state that should already have gone:\n  " + string.Join("\n  ", leaks));

            List<string> stale = CallbacksOnDestroyedObjects(inputs);
            if (stale.Count > 0)
                failures.Add("Input callbacks still bound to destroyed objects:\n  " + string.Join("\n  ", stale));

            List<string> destroyed = SessionLeakProbe.StaticsReferencingDestroyedObjects();
            if (destroyed.Count > 0)
                failures.Add("Statics still reference the session's objects:\n  " + string.Join("\n  ", destroyed));

            List<string> held = SessionLeakProbe.PersistentComponentsReferencingDestroyedObjects();
            if (held.Count > 0)
                failures.Add("Process-wide components still reference the session's objects:\n  " + string.Join("\n  ", held));

            List<string> undeclared = SessionLeakProbe.UndeclaredPersistentRoots();
            if (undeclared.Count > 0)
                failures.Add("DontDestroyOnLoad roots nothing declared (SessionScope.KeepAcrossScenes):\n  " + string.Join("\n  ", undeclared));

            List<string> subscribed = SessionLeakProbe.ClockChannelsWithSubscribers();
            if (subscribed.Count > 0)
                failures.Add("Clock channels still have subscribers:\n  " + string.Join("\n  ", subscribed));

            Assert.IsEmpty(failures, string.Join("\n", failures));
        }

        // A reset that cleared what only startup sets up (an installer's handler, a process-wide service's subscription)
        // passes every leak check and breaks the second session instead: PipeFaultSync.PipeRuptured was one, in review.
        // The fixture's set-up hosts again after Leave, so this runs in a second session of the same process.
        [UnityTest]
        [Order(3)]
        public IEnumerator RejoiningAfterLeave_KeepsWhatTheProcessWiredUp()
        {
            Assume.That(WiringBeforeLeave, Is.Not.Null, "runs after the Leave test, in the same fixture run");
            yield return WaitFor(() => Body.IsOwner, "the host owns the second session's body");

            HashSet<string> now = SessionLeakProbe.ProcessWiring();
            Assert.IsNotEmpty(WiringBeforeLeave, "the first session had process-wide handlers to compare");
            // A handler subscribed once, before any session, that a Session reset wiped from every session alike.
            Assert.That(now, Does.Contain($"{typeof(PipeFaultSync).FullName}.{nameof(PipeFaultSync.PipeRuptured)} -> "
                + $"{nameof(StructuralDamageSubSystem)}.HandlePipeRuptured"), "pipe ruptures still reach structural damage");
            List<string> lost = WiringBeforeLeave.Where(handler => !now.Contains(handler)).OrderBy(handler => handler).ToList();
            Assert.IsEmpty(lost, "Process-wide handlers from the first session are gone in the second (a Session or Round "
                + "reset cleared what only startup puts back):\n  " + string.Join("\n  ", lost));
        }

        private static List<string> Leaks(IReadOnlyList<ResetCount> report)
        {
            List<string> leaks = new();
            foreach (ResetCount count in report)
            {
                if (count.IsLeak)
                    leaks.Add(count.ToString());
            }

            return leaks;
        }

        private static readonly string[] CallbackFields = { "m_OnStarted", "m_OnPerformed", "m_OnCanceled" };

        private static List<string> CallbacksOnDestroyedObjects(InputActionAsset asset)
        {
            List<string> stale = new();
            foreach (InputAction action in asset)
            {
                foreach (string fieldName in CallbackFields)
                {
                    // CallbackArray<T> is internal to the Input System; read it by reflection.
                    object callbacks = typeof(InputAction)
                        .GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic)
                        ?.GetValue(action);
                    Assert.IsNotNull(callbacks, $"InputAction.{fieldName} not found (Input System internals changed?)");
                    Type type = callbacks.GetType();
                    int length = (int)type.GetProperty("length").GetValue(callbacks);
                    PropertyInfo indexer = type.GetProperty("Item");
                    for (int i = 0; i < length; i++)
                    {
                        foreach (Delegate callback in ((Delegate)indexer.GetValue(callbacks, new object[] { i })).GetInvocationList())
                        {
                            if (callback.Target is Object target && target == null)
                            {
                                stale.Add($"{action.actionMap?.name}/{action.name} {fieldName}: "
                                    + $"{callback.Method.DeclaringType?.Name}.{callback.Method.Name}");
                            }
                        }
                    }
                }
            }

            return stale;
        }
    }
}
