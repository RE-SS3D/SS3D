using Coimbra.Services;
using Coimbra.Services.PlayerLoopEvents;
using SS3D.Application;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Networking;
using SS3D.SceneManagement;
using SS3D.Systems.Abilities;
using SS3D.Systems.Area;
using SS3D.Systems.Audio;
using SS3D.Systems.BugReports;
using SS3D.Systems.Comms;
using SS3D.Systems.Furniture;
using SS3D.Systems.Hallucinations;
using SS3D.Systems.Inputs;
using SS3D.Systems.Director;
using SS3D.Systems.Npc;
using SS3D.Systems.PlayerControl;
using SS3D.Systems.Session;
using SS3D.Systems.Rounds;
using SS3D.Systems.ScreenEffects;
using SS3D.Systems.Settings;
using SS3D.Systems.StationAi;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Testing;
using SS3D.Systems.Tile.FloorVisuals;
using SS3D.Systems.Vision;
using SS3D.Systems.Votes;
using SS3D.Systems.WorldReadiness;
using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SS3D.Systems.Bootstrap
{
    /// <summary>
    /// Single cold-start owner for process-wide Systems-layer services. Replaces scattered
    /// <c>RuntimeInitializeOnLoadMethod</c> self-bootstraps for those types and the five Boot.unity
    /// Persistent Systems. UI hosts (UiShell / MainHud / StoragePanel) still self-bootstrap until
    /// UiShell consolidation. <c>CommandLineArgsSubSystem</c> and the main menu are created here via
    /// assembly-qualified type names, because SS3D.Systems does not reference their assemblies.
    /// </summary>
    public static class SystemsBootstrap
    {
        private const string CommandLineArgsTypeName =
            "SS3D.CommandLine.CommandLineArgsSubSystem, SS3D.CommandLine";

        /// <summary>Client main menu; by type name because SS3D.Systems does not reference SS3D.Launcher.</summary>
        private const string MainMenuTypeName =
            "SS3D.Launcher.MainMenuSubSystem, SS3D.Launcher";

        /// <summary>Scene the Unity Test Runner enters Play Mode in (InitTestScene&lt;guid&gt;).</summary>
        private const string TestRunnerScenePrefix = "InitTestScene";

        [SessionReset(StateScope.Domain)]
        private static int ResetStatics()
        {
            // Enter Play Mode runs without a domain reload, so a handler from an aborted run survives.
            SceneManager.sceneLoaded -= StartAfterTestRunnerScene;
            return 0;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AfterSceneLoad()
        {
            // PlayMode tests start in the Test Runner's scene and load Boot themselves. Cold-starting
            // here would load Intro over the runner's scene and the run would never start a test.
            if (SceneManager.GetActiveScene().name.StartsWith(TestRunnerScenePrefix, StringComparison.Ordinal))
            {
                SceneManager.sceneLoaded += StartAfterTestRunnerScene;
                return;
            }

            // Standalone tool scenes run without a session; cold-starting would load Intro over them.
            if (StandaloneSceneMarker.IsLoaded)
            {
                return;
            }

            EnsureProcessWideServices();
        }

        private static void StartAfterTestRunnerScene(UnityEngine.SceneManagement.Scene scene, LoadSceneMode mode)
        {
            if (scene.name.StartsWith(TestRunnerScenePrefix, StringComparison.Ordinal))
            {
                return;
            }

            SceneManager.sceneLoaded -= StartAfterTestRunnerScene;
            EnsureProcessWideServices();
        }

        public static void EnsureProcessWideServices()
        {
            // SS3D0008 bans these events, as a release build never fires them. Elsewhere they cost about 1 MB of garbage a
            // second with nobody listening.
            if (ServiceLocator.TryGet(out IPlayerLoopService playerLoop))
            {
                playerLoop.CurrentInjectedTimings = PlayerLoopInjectedTimings.None;
            }

            // Listeners for ApplicationPreInitializing / ApplicationInitializing must Awake before
            // ApplicationInitializerSubSystem.OnStart. Create ApplicationInitializer last in this batch.
            EnsureSubSystem<NetworkSessionSubSystem>();
            EnsureSubSystemType(CommandLineArgsTypeName);
            // Saved player settings are applied before the intro and lobby (2026-10_player-settings).
            EnsureSubSystem<PlayerSettingsSubSystem>();
            EnsureSubSystem<SceneSubSystem>();
            EnsureSubSystem<InputSubSystem>();
            // Binds Ability 1–9 in OnStart, so it comes after InputSubSystem (main-hud.md §8a).
            EnsureSubSystem<AbilitySubSystem>();
            EnsureSubSystem<WorldReadinessSubSystem>();
            EnsureSubSystem<ScreenEffectsSubSystem>();
            EnsureSubSystem<AmbienceSubSystem>();
            EnsureSubSystem<AmbientLoopSubSystem>();
            EnsureSubSystem<PersonalAudioSubSystem>();
            EnsureSubSystem<HallucinationSubSystem>();
            EnsureSubSystem<AutomationSubSystem>();
            if (MultiplayerPlayModePlayer.IsQuickplay)
            {
                EnsureSubSystem<QuickplaySubSystem>();
            }

            EnsureSubSystem<VisionSubSystem>();
            EnsureSubSystem<ServerStatusPublisher>();
            EnsureSubSystem<ClientSessionSubSystem>();
            EnsureSubSystem<StructuralDamageSubSystem>();
            EnsureSubSystem<HazardSubSystem>();
            // Server-run creatures; inert until a server runs (npcs.md).
            EnsureSubSystem<NpcSubSystem>();
            // Inert until a server turns it on and has a key (station-ai.md).
            EnsureSubSystem<StationAiSubSystem>();
            // Chooses station events; inert until a round runs (event-director.md).
            EnsureSubSystem<DirectorSubSystem>();
            EnsureSubSystem<VoteSubSystem>();
            if (BugReportSubSystem.IsSupported)
            {
                EnsureSubSystem<BugReportSubSystem>();
            }

            AirLockProximityService.EnsureExists();
            FloorDecalView.EnsureInstance();
            AreaFloorStripeView.EnsureInstance();
            if (Debug.isDebugBuild)
            {
                LocalSpeechDebugTrigger.Bootstrap();
                ScreenEffectsDebugMenuView.Bootstrap();
            }

#if !UNITY_SERVER
            // Menu music outlives scenes: it plays on from the main menu into the lobby (lobby effort Decision 15).
            EnsureSubSystem<MenuMusicSubSystem>();
            EnsureSubSystem<SS3D.Systems.Comms.Voice.VoiceTypingSubSystem>();
            EnsureSubSystem<SS3D.Systems.Comms.StationVoice.StationVoiceSubSystem>();
            // The round's sky and the starlight on what is open to space (rendering-lighting.md §9).
            EnsureSubSystem<SS3D.Systems.SpaceSky.SpaceSkySubSystem>();
            EnsureSubSystemType(MainMenuTypeName);
#endif
            EnsureSubSystem<ApplicationInitializerSubSystem>();
        }

        [System.Diagnostics.CodeAnalysis.SuppressMessage("SS3D", "SS3D0003:Don't search the scene for objects", Justification = "Bootstrap lookup, before any registry is filled (TECH_DEBT 1.12).")]
        public static T EnsureSubSystem<T>() where T : SubSystem
        {
            if (SubSystems.TryGet(out T existing))
            {
                return existing;
            }

            T found = UnityEngine.Object.FindObjectOfType<T>(true);
            if (found != null)
            {
                return found;
            }

            GameObject host = new(typeof(T).Name);
            SessionScope.KeepAcrossScenes(host, typeof(T));
            return host.AddComponent<T>();
        }

        [System.Diagnostics.CodeAnalysis.SuppressMessage("SS3D", "SS3D0003:Don't search the scene for objects", Justification = "Bootstrap lookup, before any registry is filled (TECH_DEBT 1.12).")]
        private static void EnsureSubSystemType(string assemblyQualifiedName)
        {
            Type type = Type.GetType(assemblyQualifiedName);
            if (type == null || !typeof(SubSystem).IsAssignableFrom(type))
            {
                Debug.LogError($"SystemsBootstrap: could not resolve SubSystem type '{assemblyQualifiedName}'");
                return;
            }

            UnityEngine.Object existing = UnityEngine.Object.FindObjectOfType(type, true);
            if (existing != null)
            {
                return;
            }

            GameObject host = new(type.Name);
            SessionScope.KeepAcrossScenes(host, type);
            host.AddComponent(type);
        }
    }
}
