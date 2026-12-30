using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Coimbra;
using Coimbra.Services.PlayerLoopEvents;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Audio;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    /// <summary>
    /// What runs on Firststation once it has settled and nobody touches it: each component's own Update, LateUpdate and
    /// FixedUpdate, and each subscription to the player loop or to a simulation clock. A station holds dozens of most things, so
    /// one that checks on itself every frame costs every server all round long.
    /// </summary>
    public partial class FirststationScenarios
    {
        private const int MostCopies = 30;

        /// <summary>How long the station may take after its load to come to rest.</summary>
        private const float MostSettleSeconds = 20f;

        private static readonly string[] FrameMethods = { "Update", "LateUpdate", "FixedUpdate" };

        /// <summary>What still runs at rest in more copies than <see cref="MostCopies"/>, each to be made to wait for a change. Don't add to it.</summary>
        private static readonly HashSet<string> StillRunning = new()
        {
            // Their fans turn most of the time.
            "VentController.Update",
            "ScrubberController.Update",

            // Only show something: off on a dedicated server, still running on a client.
            "PaperSurface.Update",
            "LiquidSurface.LateUpdate",

            "FireExtinguisher.Update",
            "Spillable.Update",

            // Read the air beside them a few times a second.
            "Firelock on the atmos clock",
            "FireAlarmController on the atmos clock",
            "AirAlarmController on the atmos clock",
            "EmergencyBeacon on the atmos clock",
        };

        // Guards: a component a station holds dozens of ran every frame though nothing happened to it (seats, lockers, furniture: 2026-12-29).
        // · Not cheaper because: StationUpdateBudgetTests reads the prefabs in EditMode; what puts itself to sleep, sits in a container or subscribes shows only in a running station.
        [UnityTest]
        public IEnumerator NothingTheStationHoldsDozensOf_RunsWhileNothingHappens()
        {
            string[] added;
            string[] asleep;
            float start = Time.time;
            do
            {
                yield return Hold(1f);
                Dictionary<string, int> running = CountRunning();
                string[] tooMany = running.Where(pair => pair.Value > MostCopies).OrderByDescending(pair => pair.Value)
                    .Select(pair => pair.Key).ToArray();
                added = tooMany.Except(StillRunning).Select(name => $"{name}: {running[name]} copies").ToArray();
                asleep = StillRunning.Except(tooMany).ToArray();
            }
            while ((added.Length > 0 || asleep.Length > 0) && Time.time - start < MostSettleSeconds);

            Assert.IsEmpty(added, "These run though nothing happens to them. Let them sleep until something changes (SleepingUpdate and its kin), "
                + "or turn off what only shows something on a dedicated server (DedicatedServer.TurnOff)");
            Assert.IsEmpty(asleep, "These sleep now: take them off StillRunning");
        }

        private static Dictionary<string, int> CountRunning()
        {
            Dictionary<string, int> running = new();
            foreach (MonoBehaviour behaviour in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                // The pooled voices aren't the station's: there are as many as the scenarios before this one made sounds at once.
                if (behaviour.enabled && IsOurs(behaviour.GetType()) && !IsPooledVoice(behaviour))
                {
                    foreach (string method in FrameMethods.Where(name => Has(behaviour.GetType(), name)))
                        Count(running, $"{behaviour.GetType().Name}.{method}");
                }
            }

            CountListeners(running, nameof(UpdateEvent), UpdateEvent.GetListeners);
            CountListeners(running, nameof(LateUpdateEvent), LateUpdateEvent.GetListeners);
            CountListeners(running, nameof(FixedUpdateEvent), FixedUpdateEvent.GetListeners);
            foreach (SimulationChannel channel in SimulationClock.All)
            {
                foreach (Action subscriber in Subscribers(channel))
                    Count(running, $"{subscriber.Method.DeclaringType?.Name} on the {channel.Name} clock");
            }

            return running;
        }

        /// <summary>A direct child of the sound system. Not any descendant: the station hangs under the same object.</summary>
        private static bool IsPooledVoice(MonoBehaviour behaviour) =>
            behaviour.transform.parent is { } parent && parent.TryGetComponent(out AudioSubSystem _);

        private static bool IsOurs(Type type) => type.Assembly.GetName().Name.StartsWith("SS3D", StringComparison.Ordinal);

        private static bool Has(Type type, string method)
        {
            for (Type at = type; at != null && at != typeof(MonoBehaviour); at = at.BaseType)
            {
                if (at.GetMethod(method, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly,
                        null, Type.EmptyTypes, null) != null)
                    return true;
            }

            return false;
        }

        private static void Count(Dictionary<string, int> running, string name)
        {
            running.TryGetValue(name, out int count);
            running[name] = count + 1;
        }

        /// <summary>Coimbra names a listener's target as Unity prints a component: "Chair(Clone) (SS3D.Systems.Furniture.SeatAnchor)".</summary>
        private static void CountListeners(Dictionary<string, int> running, string name, Func<List<DelegateListener>, int> listenersOf)
        {
            List<DelegateListener> listeners = new();
            listenersOf(listeners);
            foreach (DelegateListener listener in listeners)
            {
                Match type = Regex.Match(listener.Target ?? string.Empty, @"\((?:[\w]+\.)*(\w+)\)$");
                Count(running, $"{(type.Success ? type.Groups[1].Value : listener.ToString())} on {name}");
            }
        }

        private static IEnumerable<Action> Subscribers(SimulationChannel channel)
        {
            FieldInfo field = typeof(SimulationChannel).GetField("_subscribers", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, "SimulationChannel keeps its subscribers in _subscribers");
            return ((List<Action>)field.GetValue(channel)).ToArray();
        }
    }
}
