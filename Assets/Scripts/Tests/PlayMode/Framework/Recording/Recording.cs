#if UNITY_EDITOR
using Coimbra;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FishNet;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Systems.Audio;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.PlayerControl;
using SS3D.Systems.Roles;
using SS3D.Systems.Settings;
using SS3D.Systems.Vision;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.Recording
{
    /// <summary>
    /// A recording of one feature: <see cref="Script"/> lists its scenarios with <see cref="Scene"/>, and each is really played
    /// on a hosted round and filmed once per angle by <see cref="GameRecorder"/>. <see cref="RecordingRun"/> runs it; the
    /// record-validation skill (<c>.claude/skills/record-validation/</c>) says how to write one.
    /// </summary>
    public abstract class Recording
    {
        // The same dice for every take, so two angles, or a before and an after, play the same swings and sounds.
        private const int Seed = 20561;
        private const float LeadInSeconds = 0.5f;
        private const float TailSeconds = 0.7f;
        private const int FramesPerSecond = 60;
        private const float WelcomeSeconds = 14f;
        private const float ClearRadius = 1.5f;

        private readonly List<(string Name, Func<IEnumerator> Film)> _scenes = new();
        private readonly List<GameObject> _props = new();
        /// <summary>What the close angles look at while the body stands over someone (<see cref="StandOver"/>).</summary>
        private Transform _between;
        private readonly List<Beat> _beats = new();
        private readonly ScenarioConsole _console = new();
        private Vector3 _mark;
        private GameRecorder _recorder;
        private ListenerTap _tap;
        private ShotCamera _camera;
        private string _folder;
        private string _ckey;
        private int _takes;

        /// <summary>The filmed body: the host's own.</summary>
        protected Entity Body { get; private set; }

        /// <summary>Its keyboard and mouse.</summary>
        protected ScriptedPlayer Player { get; private set; }

        /// <summary>The way every scene faces, which each <see cref="Shot"/> is measured from.</summary>
        protected virtual Vector3 Forward => Vector3.right;

        /// <summary>The angles a scenario is filmed from unless it names its own.</summary>
        protected virtual Shot[] Shots => new[] { Shot.Side, Shot.Front, Shot.GameView };

        /// <summary>What the close angles stay on and the studio's light hangs over: the body, unless a scene names a still point for one that jumps, falls or is hidden.</summary>
        protected virtual Transform Subject => _between != null ? _between : Body.transform;

        /// <summary>A light of the studio's own over the body. Off for a feature that is about light.</summary>
        protected virtual bool StudioLight => true;

        /// <summary>Lists the scenarios, one <see cref="Scene"/> each.</summary>
        protected abstract void Script();

        /// <summary>
        /// One scenario. The body starts each take on <paramref name="mark"/>, unhurt and empty-handed; <paramref name="stage"/>
        /// sets the scene off camera (may be null), and <paramref name="act"/> plays it, with <see cref="Say"/> for each moment.
        /// </summary>
        protected void Scene(string name, Vector3 mark, Func<IEnumerator> stage, Func<IEnumerator> act, params Shot[] shots) =>
            _scenes.Add((name, () => Film(name, mark, stage, act, shots.Length > 0 ? shots : Shots)));

        /// <summary>
        /// Puts <paramref name="text"/> under the picture from now until the next call. <paramref name="replay"/>: this moment is one
        /// that <c>record.py --slow</c> shows again slowed down.
        /// </summary>
        protected void Say(string text, bool replay = false) =>
            _beats.Add(new Beat { at = (float)_recorder.Seconds, text = text, replay = replay });

        /// <summary>Waits <paramref name="seconds"/> of game time.</summary>
        protected static IEnumerator Hold(float seconds) => TestHelpers.Hold(seconds);

        /// <summary>Waits until <paramref name="condition"/> holds; the scenario fails after <paramref name="timeout"/> seconds.</summary>
        protected static IEnumerator WaitFor(Func<bool> condition, string what, float timeout = 5f) =>
            TestHelpers.WaitFor(condition, what, timeout);

        /// <summary>Selects Harm or Help, as the intent key does.</summary>
        protected IEnumerator SetIntent(IntentType intent)
        {
            InteractionController controller = Body.GetComponent<InteractionController>();
            if (controller.CurrentIntent != intent)
            {
                controller.RequestToggleIntent();
                yield return WaitFor(() => controller.CurrentIntent == intent, $"the {intent} intent");
            }
        }

        /// <summary>Selects the right hand, so a take does not depend on what the scene before it held.</summary>
        protected Hand UseRightHand()
        {
            Hands hands = Body.GetComponent<Hands>();
            Hand right = TwoHandedWeaponRules.FindHand(hands, HandSide.Right);
            hands.ServerSelectHand(right);
            return right;
        }

        /// <summary>Puts a new item (<c>SS3D.Data.Generated.Items</c>) in the right hand and selects that hand.</summary>
        protected Item Give(string itemId)
        {
            Hand right = UseRightHand();
            Item item = SubSystems.Get<ItemSubSystem>().SpawnItem(itemId, Body.transform.position, Quaternion.identity);
            return right.Container.AddItem(item) ? item : throw new InvalidOperationException($"{item.name} did not go in the hand");
        }

        /// <summary>Stands another person <paramref name="ahead"/> metres in front of the mark, facing it. Gone after the take.</summary>
        protected Entity Person(float ahead)
        {
            Entity person = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(_mark + (Forward * ahead), Quaternion.LookRotation(-Forward));
            _props.Add(person.gameObject);
            return person;
        }

        /// <summary>
        /// Puts the body beside someone who lies there, on their far side, where the game's camera sees them and not its back. The close
        /// angles look low between the two for the rest of the take, so neither is behind the hotbar.
        /// </summary>
        protected void StandOver(Entity lying)
        {
            TestHelpers.StandBeside(Body, lying, -0.8f);
            _between = new GameObject("Between them").transform;
            _between.position = Vector3.Lerp(Body.transform.position, lying.GetComponent<HumanoidRigReferences>().Chest.position, 0.6f);
            _between.position = new Vector3(_between.position.x, Body.transform.position.y - 0.45f, _between.position.z);
        }

        /// <summary>Lays an item on the floor <paramref name="ahead"/> metres in front of the mark. Gone after the take.</summary>
        protected Item OnFloor(string itemId, float ahead)
        {
            Item item = SubSystems.Get<ItemSubSystem>().SpawnItemAtRest(itemId, _mark + (Forward * ahead), 0f);
            _props.Add(item.gameObject);
            return item;
        }

        /// <summary>Sets up the studio: camera, sound and input, on the round's own player.</summary>
        internal void Open(string folder, Entity body)
        {
            Directory.CreateDirectory(folder);
            _folder = folder;
            Body = body;
            _ckey = SubSystems.Get<PlayerSubSystem>().GetPlayer(InstanceFinder.ClientManager.Connection).Ckey;
            // The same clothes in every recording; the round draws the job.
            SubSystems.Get<RoleSubSystem>().ServerDressAs(body, "Assistant");
            PlayModeWindow.SetCustomRenderingResolution(GameRecorder.Width, GameRecorder.Height, "SS3D recording");
            EditorUtility.audioMasterMute = false;
            // Every other editor panel redraws each frame too, at the film's cost.
            EditorWindow.GetWindow(typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView", true)).maximized = true;

            AudioListener listener = UnityEngine.Object.FindFirstObjectByType<AudioListener>();
            _tap = listener.gameObject.AddComponent<ListenerTap>();
            _camera = Camera.main.gameObject.AddComponent<ShotCamera>();
            GameObject studio = new("Recording studio");
            Player = studio.AddComponent<ScriptedPlayer>();
            _recorder = studio.AddComponent<GameRecorder>();
            studio.AddComponent<StudioSettings>();
        }

        /// <summary>The clapper, then every scenario whose name contains <paramref name="only"/>, or one of the names in it ("a|b").</summary>
        internal IEnumerable<(string Name, Func<IEnumerator> Film)> Scenes(string only)
        {
            Script();
            return _scenes.Where(scene => only.Split('|').Any(name => scene.Name.IndexOf(name.Trim(), StringComparison.OrdinalIgnoreCase) >= 0))
                .Prepend(("clapper", Clap));
        }

        private IEnumerator Film(string scenario, Vector3 mark, Func<IEnumerator> stage, Func<IEnumerator> act, Shot[] shots)
        {
            _mark = mark;
            foreach (Shot shot in shots)
            {
                yield return ClearStage();
                if (stage != null)
                {
                    yield return stage();
                }

                _camera.Film(shot, Subject, Forward, StudioLight);
                SubSystems.Get<VisionSubSystem>().SetSuppressed(!shot.IsGameView);
                yield return Hold(0.8f);
                UnityEngine.Random.InitState(Seed);
                yield return Roll(scenario, shot.Name, act);
            }

            yield return ClearStage();
        }

        private IEnumerator ClearStage()
        {
            Player.LetGo();
            foreach (GameObject prop in _props.Where(prop => prop != null))
            {
                if (prop.TryGetComponent(out Item item))
                {
                    ItemLifecycle.ServerDelete(item);
                }
                else
                {
                    InstanceFinder.ServerManager.Despawn(prop);
                }
            }

            _props.Clear();
            if (_between != null)
            {
                _between.gameObject.Dispose(true);
                _between = null;
            }

            // The map's own clutter underfoot.
            foreach (Item item in SceneRegistry<Item>.All.Where(IsOnTheMark).ToList())
            {
                ItemLifecycle.ServerDelete(item);
            }

            foreach (Hand hand in Body.GetComponent<Hands>().PlayerHands)
            {
                Item held = hand.ItemInHand;
                if (held != null)
                {
                    // Let go first, as a player would, so the body knows its hand is empty.
                    ItemLifecycle.ServerReleaseInPlace(held, ignoreConditions: true);
                    ItemLifecycle.ServerDelete(held);
                }
            }

            yield return _console.Expect($"heal {_ckey}", "Player fully healed");
            CharacterController mover = Body.GetComponent<CharacterController>();
            mover.enabled = false;
            Body.transform.SetPositionAndRotation(_mark, Quaternion.LookRotation(Forward));
            mover.enabled = true;
            yield return Hold(0.4f);
        }

        private bool IsOnTheMark(Item item)
        {
            Vector3 offset = item.transform.position - _mark;
            return Mathf.Abs(offset.y) < 0.4f && new Vector2(offset.x, offset.z).magnitude < ClearRadius && item.Container == null;
        }

        private IEnumerator Roll(string scenario, string angle, Func<IEnumerator> act)
        {
            string name = $"{_takes++:000}-{Slug(scenario)}-{Slug(angle)}";
            _beats.Clear();
            _recorder.Begin(Path.Combine(_folder, name), _tap, FramesPerSecond);
            yield return Hold(LeadInSeconds);
            yield return act();
            Player.LetGo();
            yield return Hold(TailSeconds);
            GameRecorder.Report report = default;
            yield return _recorder.End(done => report = done);
            Sidecar sidecar = new() { file = name, scenario = scenario, angle = angle, film = report, beats = _beats.ToArray() };
            File.WriteAllText(Path.Combine(_folder, name + ".json"), JsonUtility.ToJson(sidecar, true));
            Debug.Log($"[Recording] {name}: {report.seconds:F1}s, {report.drawnFrames}/{report.frames} frames drawn");
        }

        /// <summary>
        /// A flash and a beep in the same frame, three times. record.py measures how far apart they land in the files, which is
        /// how far apart picture and sound are in every take.
        /// </summary>
        private IEnumerator Clap()
        {
            const int rate = 48000;
            AudioClip beep = AudioClip.Create("Clapper", rate / 10, 1, rate, false);
            beep.SetData(Enumerable.Range(0, rate / 10).Select(i => 0.8f * Mathf.Sin(i * 2f * Mathf.PI * 1000f / rate)).ToArray(), 0);
            AudioSource source = Player.gameObject.AddComponent<AudioSource>();
            source.outputAudioMixerGroup = MainAudioMixer.FindGroup(MainAudioMixer.SfxGroup);
            Clapper flash = Player.gameObject.AddComponent<Clapper>();
            yield return WaitFor(() => Screen.width == GameRecorder.Width && Screen.height == GameRecorder.Height, "the Game view takes the film's size");
            // The round's welcome covers the top of the screen until then.
            yield return Hold(WelcomeSeconds);
            yield return Roll("clapper", "sync", Claps);
            UnityEngine.Object.Destroy(flash);
            UnityEngine.Object.Destroy(source);

            IEnumerator Claps()
            {
                for (int clap = 0; clap < 3; clap++)
                {
                    flash.IsLit = true;
                    source.PlayOneShot(beep);
                    yield return Hold(0.1f);
                    flash.IsLit = false;
                    yield return Hold(0.6f);
                }
            }
        }

        private static string Slug(string text) =>
            new string(text.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray()).Trim('-');

        /// <summary>One take's facts for record.py. Field names are its JSON keys.</summary>
        [Serializable]
        private sealed class Sidecar
        {
            public string file;
            public string scenario;
            public string angle;
            public GameRecorder.Report film;
            public Beat[] beats;
        }

        [Serializable]
        private struct Beat
        {
            public float at;
            public string text;
            public bool replay;
        }

        private sealed class Clapper : MonoBehaviour
        {
            public bool IsLit { get; set; }

            private void OnGUI()
            {
                if (IsLit)
                {
                    GUI.depth = -1000;
                    GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
                }
            }
        }

        /// <summary>
        /// Held every frame, as the game applies its player's own again on focus and on connecting. The volumes of a fresh install,
        /// never muted (the game mutes itself while its window lacks focus, which a recording's usually does), and frames not
        /// tied to the display, enough that each film slot gets its own.
        /// </summary>
        private sealed class StudioSettings : MonoBehaviour
        {
            private readonly PlayerAudioSettings _defaults = new();

            private void LateUpdate()
            {
                QualitySettings.vSyncCount = 0;
                UnityEngine.Application.targetFrameRate = FramesPerSecond * 4;
                AudioListener.volume = 1f;
                Set(MainAudioMixer.MasterVolume, _defaults.Master);
                Set(MainAudioMixer.SfxVolume, _defaults.Sfx);
                Set(MainAudioMixer.AmbienceVolume, _defaults.Ambience);
                Set(MainAudioMixer.PersonalVolume, _defaults.Personal);
                Set(MainAudioMixer.MusicVolume, _defaults.Music);
            }

            private static void Set(string parameter, float level) =>
                MainAudioMixer.Mixer.SetFloat(parameter, PlayerAudioMix.ToDecibels(level));
        }
    }
}
#endif
