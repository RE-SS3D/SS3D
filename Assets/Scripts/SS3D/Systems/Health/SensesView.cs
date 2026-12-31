using SS3D.Core;
using SS3D.Rendering.URP;
using SS3D.Systems.Audio;
using SS3D.Systems.ScreenEffects;
using SS3D.Systems.Settings;
using SS3D.UI.Shell;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// What the local player sees and hears of a flash and a bang (health.md, "Senses"), each frame off the network clock: the
    /// whole screen whites out, HUD and open panels too, then clears through a blur; it goes quiet and the ears ring. One slow
    /// fade and never a flicker, whatever happens around them. Lives beside the screen effects while there is something to show,
    /// and also has shock dull the hearing (audio.md §4).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SensesView : MonoBehaviour
    {
        /// <summary>The white comes up this slowly: a flash, but no hard cut.</summary>
        private const float RiseSeconds = 0.2f;

        /// <summary>The white lets go sooner than the blur, so shapes come back before edges do.</summary>
        private const float VeilPower = 1.5f;

        /// <summary>
        /// Black hides less than white at the same strength (the interface blends in linear light), so it stays stronger for longer:
        /// Dark flashes are easier on the eyes, not shorter.
        /// </summary>
        private const float DarkPower = 2.2f;

        /// <summary>Shock at its worst takes this much of the hearing: the highs go, words stay clear.</summary>
        private const float ShockLoss = 0.45f;

        private const string SheetClass = "screen-flash";

        private ScreenEffectsSubSystem _effects;
        private HealthSnapshot _snapshot;
        private float _ownBlur;
        private float _blinded;

        /// <summary>The sheet of white, over every panel of the round and under the Escape menu, so there is always a way out.</summary>
        private VisualElement _sheet;

        /// <summary>How much of the screen's picture the white covers now, 0 to 1 (scenarios).</summary>
        public float Covered { get; private set; }

        /// <summary>The player asked for flashes that go dark, not white (/tg/ <c>darkened_flash</c>).</summary>
        public static bool WantsDarkFlashes =>
            SubSystems.TryGet(out PlayerSettingsSubSystem settings) && settings.Settings.Display.DarkFlashes;

        /// <summary>The local player's body is now like this; <paramref name="ownBlur"/> is the blur it has anyway.</summary>
        public static void Follow(ScreenEffectsSubSystem effects, in HealthSnapshot snapshot, float ownBlur)
        {
            if (!effects.TryGetComponent(out SensesView view))
            {
                if (!HasAnything(snapshot))
                {
                    return;
                }

                view = effects.gameObject.AddComponent<SensesView>();
                view._effects = effects;
            }

            view._snapshot = snapshot;
            view._ownBlur = ownBlur;
            view.enabled |= HasAnything(snapshot);
        }

        /// <summary>The local player has no living body now: they see and hear as themselves again, at once.</summary>
        public static void Stop(ScreenEffectsSubSystem effects)
        {
            if (effects.TryGetComponent(out SensesView view))
            {
                view.enabled = false;
            }
        }

        private void Update()
        {
            float flash = Senses.FlashLevel(_snapshot);
            _blinded = _effects.IsGameplayFeedbackSuppressed ? 0f
                : flash > _blinded ? Mathf.MoveTowards(_blinded, flash, Time.deltaTime / RiseSeconds) : flash;
            // Someone out cold sees nothing: the white leaves as their black comes up.
            Cover(Mathf.Pow(_blinded, VeilPower) * (1f - Mathf.Clamp01(UiBackdropBlurContext.BlackoutIntensity)));
            Blur(Mathf.Max(_ownBlur, _blinded));

            float deafness = Senses.DeafnessLevel(_snapshot);
            Ring(_snapshot.IsConscious ? deafness : 0f);
            LocalHearing.Follow(Mathf.Max(deafness, HealthPersonalAudioMapper.ComputeMuffle(_snapshot) * ShockLoss), Time.deltaTime);

            if (_blinded <= 0f && !HasAnything(_snapshot) && LocalHearing.Factor >= 1f)
            {
                enabled = false;
            }
        }

        private void OnDisable()
        {
            _blinded = 0f;
            _snapshot = HealthSnapshot.Default;
            Cover(0f);
            LocalHearing.Clear();
            Ring(0f);
            Blur(_ownBlur);
            _ownBlur = 0f;
        }

        private void OnDestroy() => _sheet?.RemoveFromHierarchy();

        /// <summary>Lays the white over the screen. It never takes a click.</summary>
        private void Cover(float strength)
        {
            Covered = strength;
            if (_sheet == null)
            {
                if (strength <= 0f || !SubSystems.TryGet(out UiShellSubSystem shell) || !shell.TryGetLayer(UiLayer.Diegetic, out VisualElement layer))
                {
                    return;
                }

                _sheet = new VisualElement { name = SheetClass, pickingMode = PickingMode.Ignore };
                _sheet.AddToClassList(SheetClass);
                _sheet.StretchToParentSize();
                layer.Add(_sheet);
            }

            // A page opened since lies in the same layer.
            if (strength > 0f && _sheet.parent.IndexOf(_sheet) != _sheet.parent.childCount - 1)
            {
                _sheet.BringToFront();
            }

            bool dark = WantsDarkFlashes;
            _sheet.EnableInClassList(SheetClass + "--dark", dark);
            _sheet.style.display = strength > 0f ? DisplayStyle.Flex : DisplayStyle.None;
            _sheet.style.opacity = dark ? 1f - Mathf.Pow(1f - strength, DarkPower) : strength;
        }

        private void Blur(float strength)
        {
            // The debug menu owns the effects while it overrides them.
            if (_effects != null && !_effects.IsDebugOverrideActive)
            {
                _effects.SetEffect(ScreenEffectType.Concussion, strength);
            }
        }

        private static void Ring(float level)
        {
            if (SubSystems.TryGet(out PersonalAudioSubSystem audio))
            {
                audio.SetRinging(level);
            }
        }

        private static bool HasAnything(in HealthSnapshot snapshot) =>
            Senses.FlashLevel(snapshot) > 0f || Senses.DeafnessLevel(snapshot) > 0f || HealthPersonalAudioMapper.ComputeMuffle(snapshot) > 0f;
    }
}
