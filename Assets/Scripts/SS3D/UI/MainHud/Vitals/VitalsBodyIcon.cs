#pragma warning disable SS3D0014 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt N1)
using SS3D.Systems.Health;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MainHud.Vitals
{
    /// <summary>
    /// The body icon (main-hud.md §5): the health scanner's part layers at 31 × 62 in /tg/'s doll colours
    /// (<see cref="VitalsRules.Part"/>). The worst damage and a lost part blink, a disabled part is a red and grey
    /// checker, and a wounded part's outline (four copies of it 1 px off each way, under it) pulses red over 3 s.
    /// </summary>
    public sealed class VitalsBodyIcon : VitalsChip
    {
        private const float BlinkSeconds = 0.5f;
        private const float WoundSeconds = 3f;
        private const float WoundPeak = 0.78f;
        private const float GlowPad = 6f;

        private static readonly Vector2 DollSize = new(31f, 62f);

        private static readonly Vector2[] RimOffsets = { new(-1f, 0f), new(1f, 0f), new(0f, -1f), new(0f, 1f) };

        /// <summary>Each zone's Harm layers, by <see cref="BodyZone"/>; the body's left arm is on the picture's right.</summary>
        private static readonly string[][] ZoneLayers =
        {
            new[] { "head" }, new[] { "chest" }, new[] { "arm-l1", "arm-l2" }, new[] { "arm-r1", "arm-r2" },
            new[] { "leg-l1", "leg-l2" }, new[] { "leg-r1", "leg-r2" }, new[] { "pelvis" },
        };

        /// <summary>The bible's layer order, bottom to top.</summary>
        private static readonly BodyZone[] DrawOrder =
        {
            BodyZone.Head, BodyZone.Chest, BodyZone.Groin, BodyZone.LeftArm, BodyZone.RightArm, BodyZone.LeftLeg,
            BodyZone.RightLeg,
        };

        private readonly VisualElement _glow;
        private readonly VisualElement[][] _layers = new VisualElement[HealthConstants.ZoneCount][];
        private readonly VisualElement[][] _rims = new VisualElement[HealthConstants.ZoneCount][];
        private readonly Texture2D[][] _masks = new Texture2D[HealthConstants.ZoneCount][];
        private readonly VitalsPart[] _parts = new VitalsPart[HealthConstants.ZoneCount];
        private bool _glowTried;
        private bool _blinkOn;
        private bool _anyWounded;

        public VitalsBodyIcon()
            : base("body", "Check yourself")
        {
            VisualElement doll = Part(Face, "vitals-doll");
            _glow = Part(doll, "vitals__glow", "vitals-doll__glow");

            foreach (BodyZone zone in DrawOrder)
            {
                string[] names = ZoneLayers[(int)zone];
                var layers = new VisualElement[names.Length];
                var rims = new VisualElement[names.Length];
                for (int i = 0; i < names.Length; i++)
                {
                    string layerClass = $"vitals-doll__part--{names[i]}";
                    rims[i] = Part(doll, "vitals-doll__rims");
                    foreach (Vector2 offset in RimOffsets)
                    {
                        VisualElement rim = Part(rims[i], "vitals-doll__rim", layerClass);
                        rim.style.translate = new Translate(offset.x, offset.y);
                    }

                    layers[i] = Part(doll, "vitals-doll__part", layerClass);
                }

                _layers[(int)zone] = layers;
                _rims[(int)zone] = rims;
                _masks[(int)zone] = new Texture2D[names.Length];
            }

            for (int i = 0; i < _parts.Length; i++)
            {
                _parts[i] = new VitalsPart { Color = VitalsRules.Levels[0] };
            }

            Apply();
        }

        /// <summary>Every part, indexed by <see cref="BodyZone"/>.</summary>
        public void SetParts(VitalsPart[] parts)
        {
            for (int i = 0; i < _parts.Length && i < parts.Length; i++)
            {
                _parts[i] = parts[i];
            }

            Apply();
        }

        public override void Tick(float now)
        {
            if (!_glowTried)
            {
                BuildGlow();
            }

            bool blinkOn = Mathf.FloorToInt(now / BlinkSeconds) % 2 == 1;
            if (blinkOn != _blinkOn)
            {
                _blinkOn = blinkOn;
                Apply();
            }

            if (!_anyWounded)
            {
                return;
            }

            // /tg/'s wound outline: 0 to 0.78 and back over 3 s, eased each way.
            float phase = now % WoundSeconds / WoundSeconds;
            float rise = phase < 0.5f ? phase * 2f : (1f - phase) * 2f;
            float opacity = WoundPeak * Mathf.SmoothStep(0f, 1f, rise);
            for (int zone = 0; zone < _parts.Length; zone++)
            {
                if (_parts[zone].Wounded)
                {
                    foreach (VisualElement rims in _rims[zone])
                    {
                        rims.style.opacity = opacity;
                    }
                }
            }
        }

        private void Apply()
        {
            _anyWounded = false;
            for (int zone = 0; zone < _parts.Length; zone++)
            {
                VitalsPart part = _parts[zone];
                Color tint = part.Blinks && _blinkOn ? part.Blink : part.Color;
                VisualElement[] layers = _layers[zone];
                for (int i = 0; i < layers.Length; i++)
                {
                    Texture2D checker = part.Disabled ? Checker(zone, i) : null;
                    if (checker != null)
                    {
                        layers[i].style.backgroundImage = Background.FromTexture2D(checker);
                        layers[i].style.unityBackgroundImageTintColor = Color.white;
                    }
                    else
                    {
                        layers[i].style.backgroundImage = StyleKeyword.Null;
                        layers[i].style.unityBackgroundImageTintColor = part.Disabled ? VitalsRules.DisabledRed : tint;
                    }

                    _rims[zone][i].style.display = part.Wounded ? DisplayStyle.Flex : DisplayStyle.None;
                }

                _anyWounded |= part.Wounded;
            }
        }

        /// <summary>
        /// The part's checker, from its own Harm mask, read before the checker first replaces it. A plain red tint stands in
        /// until the style has resolved, or if the mask is not readable.
        /// </summary>
        private Texture2D Checker(int zone, int layer)
        {
            Texture2D mask = _masks[zone][layer];
            if (mask == null)
            {
                mask = VitalsTextures.Source(_layers[zone][layer]);
                _masks[zone][layer] = mask;
            }

            return VitalsTextures.Checker(mask, DollSize, VitalsRules.DisabledRed, VitalsRules.Grey);
        }

        private void BuildGlow()
        {
            Texture2D silhouette = VitalsTextures.Source(_glow);
            if (silhouette == null)
            {
                return;
            }

            _glowTried = true;
            Texture2D glow = VitalsTextures.Glow(silhouette, DollSize, GlowPad);
            if (glow == null)
            {
                _glow.style.display = DisplayStyle.None;
                return;
            }

            _glow.style.backgroundImage = Background.FromTexture2D(glow);
            _glow.style.unityBackgroundImageTintColor = Color.white;
        }
    }
}
