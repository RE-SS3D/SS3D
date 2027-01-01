using Coimbra;
using SS3D.Core;
using SS3D.Rendering.URP;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SS3D.Systems.ScreenEffects
{
    /// <summary>
    /// The rush of a medipen on the view of the player it went into (chemistry §9), on their own client: colours split, the edges
    /// blur and darken for <see cref="InjectionRush.Seconds"/>. Its volume lies over the screen effects' own, so it mixes with
    /// whatever they show and lets go of it again. Lives beside them from the first injection on, asleep between two.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class InjectionRushView : MonoBehaviour
    {
        /// <summary>Above the screen effects' volume (100).</summary>
        private const float Priority = 101f;

        private const float VignetteIntensity = 0.5f;
        private const float VignetteSmoothness = 0.45f;

        private ScreenEffectsSubSystem _effects;
        private Volume _volume;
        private VolumeProfile _profile;
        private float _elapsed;

        /// <summary>How hard it shows now, 0 to 1 (scenarios).</summary>
        public float Shown => _volume != null ? _volume.weight : 0f;

        /// <summary>The local player was injected just now; a rush still showing starts over.</summary>
        public static void Play()
        {
            if (!SubSystems.TryGet(out ScreenEffectsSubSystem effects) || effects.IsGameplayFeedbackSuppressed)
            {
                return;
            }

            if (!effects.TryGetComponent(out InjectionRushView view))
            {
                view = effects.gameObject.AddComponent<InjectionRushView>();
                view.Build(effects);
            }

            view._elapsed = 0f;
            view.enabled = true;
        }

        private void Build(ScreenEffectsSubSystem effects)
        {
            _effects = effects;
            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            Vignette vignette = _profile.Add<Vignette>();
            vignette.color.Override(new Color(0.03f, 0.01f, 0.01f));
            vignette.intensity.Override(VignetteIntensity);
            vignette.smoothness.Override(VignetteSmoothness);
            _profile.Add<ChromaticAberration>().intensity.Override(1f);
            _profile.Add<EdgeBlurVolume>().Intensity.Override(1f);

            GameObject host = new("InjectionRushVolume");
            host.transform.SetParent(transform, false);
            _volume = host.AddComponent<Volume>();
            _volume.isGlobal = true;
            _volume.priority = Priority;
            _volume.weight = 0f;
            _volume.sharedProfile = _profile;
        }

        private void Update()
        {
            _elapsed += Time.deltaTime;
            if (_elapsed >= InjectionRush.Seconds || _effects.IsGameplayFeedbackSuppressed)
            {
                enabled = false;
                return;
            }

            _volume.weight = InjectionRush.Strength(_elapsed);
        }

        private void OnDisable()
        {
            if (_volume != null)
            {
                _volume.weight = 0f;
            }
        }

        private void OnDestroy()
        {
            if (_profile != null)
            {
                _profile.Dispose(true);
            }
        }
    }
}
