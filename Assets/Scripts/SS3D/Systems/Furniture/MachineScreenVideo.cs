#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Systems.Electricity;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Video;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Plays a machine's screen video on one material slot of its renderer, e.g. a station console's department
    /// screen (Eiko's console animations, <c>Art/Videos/Consoles</c>). Every machine showing the same clip shares one
    /// <see cref="VideoPlayer"/> and render texture, so a room full of consoles costs one video each. Presentation
    /// only: nothing is networked, each peer plays its own. The screen goes dark while the machine's
    /// <see cref="BasicPowerConsumer"/> is unpowered (its status is a SyncVar, so every peer agrees). Does nothing on a
    /// headless server.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MachineScreenVideo : MonoBehaviour
    {
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly Dictionary<VideoClip, SharedScreen> Screens = new();
        private static GameObject Host;

        [SerializeField]
        [Tooltip("The looping screen video (VP8 .webm, no audio).")]
        private VideoClip _clip;

        [SerializeField]
        private Renderer _renderer;

        [SerializeField]
        [Tooltip("Which of the renderer's material slots is the screen.")]
        private int _materialIndex;

        [SerializeField]
        [Tooltip("Leave empty to use the BasicPowerConsumer on this object; no consumer means always on.")]
        private BasicPowerConsumer _power;

        [SerializeField]
        [Tooltip("Template for the lit screen (URP Unlit); each clip gets a copy showing its video. An asset, so builds keep its shader.")]
        private Material _litTemplate;

        [SerializeField]
        [Tooltip("The screen with no power.")]
        private Material _offMaterial;

        private SharedScreen _screen;
        private bool? _shownLit;

        public VideoClip Clip => _clip;

        public int MaterialIndex => _materialIndex;

        public bool IsLit => _shownLit == true;

        private sealed class SharedScreen
        {
            public VideoPlayer Player;
            public RenderTexture Texture;
            public Material Lit;
            public int Users;
        }

        [SessionReset(StateScope.Domain)]
        private static int ResetStatics()
        {
            // Enter Play Mode runs without a domain reload, so last session's players would linger.
            Screens.Clear();
            Host = null;
            return 0;
        }

        private void OnEnable()
        {
            if (_clip == null || _renderer == null || _litTemplate == null || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                return;
            }

            if (_power == null)
            {
                TryGetComponent(out _power);
            }

            _screen = Acquire(_clip, _litTemplate);
            if (_power != null)
            {
                _power.OnPowerStatusUpdated += HandlePowerStatusUpdated;
            }

            Show(IsPowered());
        }

        private void OnDisable()
        {
            if (_power != null)
            {
                _power.OnPowerStatusUpdated -= HandlePowerStatusUpdated;
            }

            if (_screen != null)
            {
                Release(_clip, _screen);
                _screen = null;
            }

            _shownLit = null;
        }

        private void HandlePowerStatusUpdated(object sender, PowerStatus status) => Show(status == PowerStatus.Powered);

        // The event alone misses a consumer that was already powered when the machine spawned: the SyncVar never
        // changes, so it never fires. Reading the status each frame is one comparison; Show only touches materials
        // when the screen actually turns on or off.
        private void LateUpdate()
        {
            if (_screen != null)
            {
                Show(IsPowered());
            }
        }

        private bool IsPowered() => _power == null || _power.PowerStatus == PowerStatus.Powered;

        private void Show(bool lit)
        {
            if (_screen == null || _shownLit == lit)
            {
                return;
            }

            Material[] materials = _renderer.sharedMaterials;
            if (_materialIndex < 0 || _materialIndex >= materials.Length)
            {
                return;
            }

            materials[_materialIndex] = lit || _offMaterial == null ? _screen.Lit : _offMaterial;
            _renderer.sharedMaterials = materials;
            _shownLit = lit;
        }

        private static SharedScreen Acquire(VideoClip clip, Material litTemplate)
        {
            if (!Screens.TryGetValue(clip, out SharedScreen screen) || screen.Player == null)
            {
                screen = Create(clip, litTemplate);
                Screens[clip] = screen;
            }

            screen.Users++;
            if (!screen.Player.isPlaying)
            {
                screen.Player.Play();
            }

            return screen;
        }

        private static void Release(VideoClip clip, SharedScreen screen)
        {
            screen.Users--;
            if (screen.Users > 0)
            {
                return;
            }

            Screens.Remove(clip);
            if (screen.Player != null)
            {
                Destroy(screen.Player);
            }

            if (screen.Texture != null)
            {
                screen.Texture.Release();
                Destroy(screen.Texture);
            }

            if (screen.Lit != null)
            {
                Destroy(screen.Lit);
            }
        }

        private static SharedScreen Create(VideoClip clip, Material litTemplate)
        {
            if (Host == null)
            {
                Host = new GameObject("MachineScreenVideos") { hideFlags = HideFlags.HideAndDontSave };
                SessionScope.KeepAcrossScenes(Host, typeof(MachineScreenVideo));
            }

            RenderTexture texture = new((int)clip.width, (int)clip.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
            {
                name = clip.name + " (screen)",
                hideFlags = HideFlags.HideAndDontSave,
            };
            texture.Create();

            VideoPlayer player = Host.AddComponent<VideoPlayer>();
            player.playOnAwake = false;
            player.isLooping = true;
            player.waitForFirstFrame = false;
            player.skipOnDrop = true;
            player.audioOutputMode = VideoAudioOutputMode.None;
            player.renderMode = VideoRenderMode.RenderTexture;
            player.targetTexture = texture;
            player.clip = clip;

            // Unlit: a CRT gives off its own light, so the screen reads in a dark room.
            Material lit = new(litTemplate)
            {
                name = clip.name + " (screen)",
                hideFlags = HideFlags.HideAndDontSave,
            };
            lit.SetTexture(BaseMapId, texture);
            lit.SetColor(BaseColorId, Color.white);
            return new SharedScreen { Player = player, Texture = texture, Lit = lit };
        }
    }
}
