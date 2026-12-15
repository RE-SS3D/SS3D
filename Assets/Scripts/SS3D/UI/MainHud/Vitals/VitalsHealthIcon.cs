using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MainHud.Vitals
{
    /// <summary>
    /// The health icon (main-hud.md §5): the band's trace and sweep (<see cref="VitalsHealthGraphic"/>), 100% under the
    /// line when full, and in crit and death /tg/'s word on a plate over the bar, CRIT. flashing blue then yellow.
    /// </summary>
    public sealed class VitalsHealthIcon : VitalsChip
    {
        /// <summary>CRIT.'s plate changes colour every this many seconds (the bible's 0.8 s step-end flash).</summary>
        private const float FlashSeconds = 0.4f;

        private const string FlashClass = "vitals-health__tag--flash";

        private static readonly string[] BandClasses =
        {
            "vitals-health--full", "vitals-health--fine", "vitals-health--sore", "vitals-health--hurt",
            "vitals-health--bad", "vitals-health--worst", "vitals-health--crit", "vitals-health--dead",
        };

        private readonly VitalsHealthGraphic _graphic;
        private readonly VisualElement _tagHost;
        private readonly Label _tag;
        private VitalsHealthBand _band;
        private bool _flash;

        public VitalsHealthIcon()
            : base("health", "Health")
        {
            _graphic = new VitalsHealthGraphic();
            Face.Add(_graphic);

            _tagHost = Part(Face, "vitals-health__tag-host");
            _tag = new Label { pickingMode = PickingMode.Ignore };
            _tag.AddToClassList("vitals-health__tag");
            _tagHost.Add(_tag);
            _tag.RegisterCallback<GeometryChangedEvent>(_ => PlaceTagGlow());
            _tagHost.RegisterCallback<GeometryChangedEvent>(_ => PlaceTagGlow());

            Label mark = new("100%") { pickingMode = PickingMode.Ignore };
            mark.AddToClassList("vitals-health__mark");
            Face.Add(mark);

            _band = VitalsHealthBand.Full;
            AddToClassList(BandClasses[(int)_band]);
            _graphic.SetBand(_band);
        }

        public void SetBand(VitalsHealthBand band)
        {
            if (_band == band)
            {
                return;
            }

            RemoveFromClassList(BandClasses[(int)_band]);
            _band = band;
            AddToClassList(BandClasses[(int)band]);
            _tag.text = band switch
            {
                VitalsHealthBand.Crit => "CRIT.",
                VitalsHealthBand.Dead => "DEAD",
                _ => string.Empty,
            };
            _graphic.SetBand(band);
        }

        public override void Tick(float now)
        {
            _graphic.SetTime(now);
            bool flash = _band == VitalsHealthBand.Crit && Mathf.FloorToInt(now / FlashSeconds) % 2 == 1;
            if (flash != _flash)
            {
                _flash = flash;
                _tag.EnableInClassList(FlashClass, flash);
            }
        }

        private void PlaceTagGlow()
        {
            Rect host = _tagHost.layout;
            Rect tag = _tag.layout;
            _graphic.SetTagRect(new Rect(host.x + tag.x, host.y + tag.y, tag.width, tag.height));
        }
    }
}
