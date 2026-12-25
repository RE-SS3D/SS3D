using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FishNet;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Screens;
using SS3D.Systems.Shuttles;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// The client's side of mppm:shuttle-grid (<see cref="ShuttleGridAutomation"/>): stands or walks with real key presses on
    /// the moving platform, the camera turning with it, and writes what it saw.
    /// </summary>
    internal static class ShuttleGridRide
    {
        /// <summary>A correction under this is noise, not one a player could see (metres).</summary>
        private const float VisibleCorrection = 0.01f;

        /// <summary>Walk, run, stop, walk back, stop: mppm:server-walking's honest path.</summary>
        private static readonly (Key Key, bool Run, float Seconds)[] WalkPath =
        {
            (Key.W, false, 1.2f), (Key.W, true, 0.6f), (Key.None, false, 1f), (Key.S, false, 1.6f), (Key.None, false, 1f),
        };

        /// <summary>Runs off the front and floats away.</summary>
        private static readonly (Key Key, bool Run, float Seconds)[] LeavePath = { (Key.W, true, 2f), (Key.None, false, 6f) };

        public static IEnumerator Ride(string phase, string label, float timeoutSeconds)
        {
            yield return ShuttleGridAutomation.Wait(() => File.Exists(ShuttleGridAutomation.GoFile(phase, label)), timeoutSeconds, $"the host's word to {phase} {label}");
            ShuttleGrid grid = SceneRegistry<ShuttleGrid>.All.First();
            SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity own);
            Entity host = SubSystems.Get<EntitySubSystem>().SpawnedPlayers.First(body => body != null && body != own);
            if (phase == "haul")
            {
                yield return ShuttleGridHaul.Watch(grid, label);
                yield break;
            }

            (Key, bool, float)[] path = phase switch
            {
                "parked" or "walk" => WalkPath,
                "leave" or "stepoff" => LeavePath,
                _ => new (Key, bool, float)[] { (Key.None, false, ShuttleGridAutomation.SecondsOf(phase)) },
            };

            CameraFollow follow = SubSystems.Get<CameraSubSystem>().PlayerCamera.GetComponent<CameraFollow>();
            follow.enabled = false;
            ShuttleGridAutomation.DrawNothing();
            List<float> corrections = new();
            Vector3 before = own.transform.position;
            ShuttleGridWatch watch = new(grid, own, host);
            ShuttleGridBystander bystander = phase == "bystand" ? new ShuttleGridBystander(grid, own, label) : null;
            GridRider rider = GridRider.Of(own.gameObject);
            void Before(uint client, uint server) => before = own.transform.position;
            void After(uint client, uint server)
            {
                corrections.Add(Vector3.Distance(before, own.transform.position));
                watch.Note(FormattableString.Invariant($"corrected {corrections[^1]:F3} grid={rider.GridId} deck={grid.Shown.PointToLocal(own.transform.position):F3}"));
            }

            InstanceFinder.PredictionManager.OnPreReconcile += Before;
            InstanceFinder.PredictionManager.OnPostReconcile += After;
            try
            {
                yield return Press(path, own.GetComponent<HumanoidController>(), grid, follow.transform, watch, bystander);
            }
            finally
            {
                InstanceFinder.PredictionManager.OnPreReconcile -= Before;
                InstanceFinder.PredictionManager.OnPostReconcile -= After;
                follow.enabled = true;
            }

            string result = watch.Report() + FormattableString.Invariant(
                $" reconciles={corrections.Count} visible={corrections.Count(c => c >= VisibleCorrection)} worst={corrections.DefaultIfEmpty(0f).Max():F4}");
            Debug.Log($"[shuttle-grid] {phase} {label}: {result}");
            ShuttleGridAutomation.WriteTrace(phase, label, "client", watch);
            bystander?.Write();
            ShuttleGridAutomation.Write(ShuttleGridAutomation.RideFile(phase, label), result + "\n"
                + FormattableString.Invariant($"rider ended at {grid.Shown.PointToLocal(own.transform.position)} on the deck, grid {rider.GridId}, strayed {watch.Strayed}"));
        }

        private static IEnumerator Press((Key Key, bool Run, float Seconds)[] path, HumanoidController controller, ShuttleGrid grid, Transform camera, ShuttleGridWatch watch, ShuttleGridBystander bystander)
        {
            InputSettings.BackgroundBehavior background = InputSystem.settings.backgroundBehavior;
            InputSettings.EditorInputBehaviorInPlayMode editor = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                foreach ((Key key, bool run, float seconds) in path)
                {
                    if (key != Key.None && run != controller.IsRunning)
                    {
                        // Caps Lock toggles the run: a press, then a release.
                        Queue(keyboard, key, Key.CapsLock);
                        yield return Frame(grid, camera, watch);
                    }

                    Queue(keyboard, key);
                    float until = Time.time + seconds;
                    while (Time.time < until)
                    {
                        yield return Frame(grid, camera, watch);
                        bystander?.Frame();
                    }
                }

                if (controller.IsRunning)
                {
                    Queue(keyboard, Key.CapsLock);
                    yield return Frame(grid, camera, watch);
                }
            }
            finally
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.RemoveDevice(keyboard);
                InputSystem.settings.backgroundBehavior = background;
                InputSystem.settings.editorInputBehaviorInPlayMode = editor;
            }
        }

        private static IEnumerator Frame(ShuttleGrid grid, Transform camera, ShuttleGridWatch watch)
        {
            yield return new WaitForEndOfFrame();
            watch.Frame();
            // The camera turns with the deck, so W keeps to it.
            camera.SetPositionAndRotation(grid.Shown.PointToWorld(new Vector3(0f, 8f, -8f)), grid.Shown.Rotation * Quaternion.Euler(45f, 0f, 0f));
        }

        private static void Queue(Keyboard keyboard, params Key[] keys) =>
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys.Where(key => key != Key.None).ToArray()));
    }
}
