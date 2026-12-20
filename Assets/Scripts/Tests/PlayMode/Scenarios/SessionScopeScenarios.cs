using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Networking;
using SS3D.Systems.Audio;
using SS3D.Systems.Entities;
using SS3D.Systems.Health;
using SS3D.Systems.Inputs;
using SS3D.Systems.Rounds;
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
        // The round test runs first: the Leave test ends the session, and the boot after it is the fixture's last.
        [UnityTest]
        [Order(1)]
        public IEnumerator StoppingTheRound_LeavesNoWorldStateBehind()
        {
            IReadOnlyList<ResetCount> before = SessionScope.LastRoundReset;
            yield return ServerHelpers.StopRound();
            RoundSubSystem rounds = SubSystems.Get<RoundSubSystem>();
            yield return WaitFor(() => rounds.CurrentStationLoadState == StationLoadState.NotLoaded,
                "the station unloads after the round stops", 30f);
            yield return WaitFor(() => !ReferenceEquals(SessionScope.LastRoundReset, before),
                "the round reset runs after the unload settles", 10f);

            List<string> failures = new();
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
