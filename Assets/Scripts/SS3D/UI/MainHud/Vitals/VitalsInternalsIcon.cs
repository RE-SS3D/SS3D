#pragma warning disable SS3D0014 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt N1)
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MainHud.Vitals
{
    /// <summary>
    /// The internals icon (main-hud.md §5): the owner's render of /tg/'s internal0–2 for the state, with /tg/'s word in the
    /// corner (OFF black, ON white, ON on red with an empty tank). Its click turns internals on or off.
    /// </summary>
    public sealed class VitalsInternalsIcon : VitalsChip
    {
        private const float GlowPad = 6f;

        /// <summary>The render's box: the face less 2 px each side.</summary>
        private static readonly Vector2 ArtSize = new(60f, 60f);

        private static readonly string[] StateNames = { "off", "on", "empty" };

        private readonly VisualElement _glow;
        private readonly VisualElement[] _arts = new VisualElement[StateNames.Length];
        private readonly Label _word;
        private VitalsInternals _state;
        private int _glowFor = -1;

        public VitalsInternalsIcon()
            : base("internals", VitalsRules.InternalsName(VitalsInternals.Off))
        {
            _glow = Part(Face, "vitals__glow", "vitals-internals__glow");
            for (int i = 0; i < StateNames.Length; i++)
            {
                _arts[i] = Part(Face, "vitals-internals__art", $"vitals-internals__art--{StateNames[i]}");
            }

            _word = new Label { pickingMode = PickingMode.Ignore };
            _word.AddToClassList("vitals-internals__word");
            Face.Add(_word);

            _state = VitalsInternals.Off;
            AddToClassList(StateClass(_state));
            _word.text = VitalsRules.InternalsWord(_state);
        }

        public void SetState(VitalsInternals state)
        {
            if (_state == state)
            {
                return;
            }

            RemoveFromClassList(StateClass(_state));
            _state = state;
            AddToClassList(StateClass(state));
            _word.text = VitalsRules.InternalsWord(state);
            SetName(VitalsRules.InternalsName(state));
        }

        public override void Tick(float now)
        {
            int state = (int)_state;
            if (_glowFor == state)
            {
                return;
            }

            Texture2D art = VitalsTextures.Source(_arts[state]);
            if (art == null)
            {
                return;
            }

            _glowFor = state;
            Texture2D glow = VitalsTextures.Glow(art, ArtSize, GlowPad);
            _glow.style.display = glow != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (glow != null)
            {
                _glow.style.backgroundImage = Background.FromTexture2D(glow);
                _glow.style.unityBackgroundImageTintColor = Color.white;
            }
        }

        private static string StateClass(VitalsInternals state) => $"vitals-internals--{StateNames[(int)state]}";
    }
}
