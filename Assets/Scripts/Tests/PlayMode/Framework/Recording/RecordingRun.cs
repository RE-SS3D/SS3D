#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FishNet;
using SS3D.Application;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Rounds;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SS3D.Tests.Recording
{
    /// <summary>
    /// Films a <see cref="Recording"/> in an editor of its own: presses Quickplay (host, no intro, round started), waits for the
    /// player's body, plays the recording and quits. <c>Tools/recording/record.py</c> launches that editor with
    /// <c>-executeMethod</c> <see cref="Start"/>, the map as <c>-map=</c>, and the variables below.
    /// </summary>
    [ProcessScoped("the Editor films one recording and quits")]
    public sealed class RecordingRun : MonoBehaviour
    {
        /// <summary>The <see cref="Recording"/> class to play. Only record.py sets it, so any other Play Mode is left alone.</summary>
        private const string RecordingVariable = "SS3D_RECORDING";
        /// <summary>Films only the scenarios whose name contains this; empty films all.</summary>
        private const string OnlyVariable = "SS3D_RECORDING_ONLY";
        private const string FolderVariable = "SS3D_RECORDING_DIR";
        private const string BootScenePath = "Assets/Content/Scenes/Boot.unity";
        private const float RoundTimeout = 240f;

        /// <summary>Enters Play Mode as the toolbar's Quickplay button does (<c>QuickplayTool</c>).</summary>
        public static void Start()
        {
            SessionState.SetBool(MultiplayerPlayModePlayer.QuickplaySessionKey, true);
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(BootScenePath);
            EditorApplication.isPlaying = true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void TakeOver()
        {
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable(RecordingVariable)) && MultiplayerPlayModePlayer.IsQuickplay)
            {
                GameObject host = new("Recording run");
                SessionScope.KeepAcrossScenes(host, typeof(RecordingRun));
                host.AddComponent<RecordingRun>().StartCoroutine(nameof(Play));
            }
        }

        private IEnumerator Play()
        {
            int failures = 0;
            Recording recording = null;
            Entity body = null;
            float start = Time.realtimeSinceStartup;
            while (!TryGetBody(out body))
            {
                if (Time.realtimeSinceStartup - start > RoundTimeout)
                {
                    Quit($"no body in a running round after {RoundTimeout} s", 1);
                    yield break;
                }

                yield return null;
            }

            try
            {
                string name = Environment.GetEnvironmentVariable(RecordingVariable);
                Type type = typeof(RecordingRun).Assembly.GetTypes().FirstOrDefault(candidate => candidate.Name == name && candidate.IsSubclassOf(typeof(Recording)))
                    ?? throw new ArgumentException($"no Recording named {name}");
                recording = (Recording)Activator.CreateInstance(type);
                recording.Open(Path.GetFullPath(Environment.GetEnvironmentVariable(FolderVariable)), body);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                Quit(exception.Message, 1);
                yield break;
            }

            string only = Environment.GetEnvironmentVariable(OnlyVariable) ?? string.Empty;
            foreach ((string name, Func<IEnumerator> film) in recording.Scenes(only))
            {
                Exception failure = null;
                IEnumerator scene = Guarded(film(), exception => failure = exception);
                while (scene.MoveNext())
                {
                    yield return scene.Current;
                }

                if (failure != null)
                {
                    failures++;
                    Debug.Log($"[Recording] FAILED {name}: {failure.Message.Trim()}");
                    Debug.LogException(failure);
                }
            }

            Quit(failures == 0 ? "done" : $"{failures} scenarios failed", failures == 0 ? 0 : 1);
        }

        /// <summary>
        /// Plays <paramref name="routine"/> and those it yields, handing over the first exception: Unity would log it and leave
        /// the run hanging.
        /// </summary>
        private static IEnumerator Guarded(IEnumerator routine, Action<Exception> failed)
        {
            Stack<IEnumerator> running = new();
            running.Push(routine);
            while (running.Count > 0)
            {
                object next;
                try
                {
                    if (!running.Peek().MoveNext())
                    {
                        running.Pop();
                        continue;
                    }

                    next = running.Peek().Current;
                }
                catch (Exception exception)
                {
                    failed(exception);
                    yield break;
                }

                if (next is IEnumerator inner)
                {
                    running.Push(inner);
                    continue;
                }

                yield return next;
            }
        }

        private static bool TryGetBody(out Entity body)
        {
            body = null;
            return SubSystems.TryGet(out RoundSubSystem rounds) && rounds.CurrentRoundState == RoundState.Ongoing
                && SubSystems.TryGet(out EntitySubSystem entities) && InstanceFinder.ClientManager != null
                && entities.TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out body)
                && body != null && body.NetworkObject.IsClientInitialized;
        }

        private static void Quit(string result, int code)
        {
            Debug.Log($"[Recording] finished: {result}");
            EditorApplication.Exit(code);
        }
    }
}
#endif
