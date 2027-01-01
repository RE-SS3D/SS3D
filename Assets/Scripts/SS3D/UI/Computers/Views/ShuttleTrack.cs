using System;
using SS3D.Systems.Cargo.Shuttle;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers.Views
{
    /// <summary>The cargo shuttle between CentCom and the cargo bay, where it is now, and the words for it. It flies by itself.</summary>
    internal sealed class ShuttleTrack : VisualElement
    {
        private const long FrameMs = 80;

        private readonly Func<(CargoShuttlePlace Place, float SecondsLeft)> _now;
        private readonly VisualElement _ship = ComputerParts.Box("pda-fly__ship");
        private readonly VisualElement _flame = ComputerParts.Box("pda-fly__flame");
        private readonly Label _centCom = ComputerParts.Text("CentCom", "pda-fly__stop");
        private readonly Label _bay = ComputerParts.Text("Cargo bay", "pda-fly__stop", "pda-fly__stop--bay");
        private bool _flares;

        /// <summary>The longest this trip was seen to have left: a loan's is longer than the usual minute.</summary>
        private float _trip;

        /// <param name="now">Where it is, and how long until it is at the other end.</param>
        public ShuttleTrack(Func<(CargoShuttlePlace Place, float SecondsLeft)> now)
        {
            _now = now;
            AddToClassList("pda-fly");
            VisualElement track = ComputerParts.Box("pda-fly__track");
            VisualElement way = ComputerParts.Box("pda-fly__way");
            _ship.Add(_flame);
            _ship.Add(ComputerParts.Icon("cargo-shuttle", "pda-fly__hull"));
            way.Add(_ship);
            track.Add(ComputerParts.Box("pda-fly__line"));
            track.Add(ComputerParts.Box("pda-fly__point"));
            track.Add(ComputerParts.Box("pda-fly__point", "pda-fly__point--bay"));
            track.Add(_centCom);
            track.Add(_bay);
            track.Add(way);
            Add(track);
            Add(ComputerParts.Clock(Words, "pda-fly__words"));
            Fly();
            schedule.Execute(Fly).Every(FrameMs);
        }

        private string Words()
        {
            (CargoShuttlePlace place, float left) = _now();
            return place switch
            {
                CargoShuttlePlace.CentCom => "At CentCom",
                CargoShuttlePlace.Station => "At the cargo bay",
                CargoShuttlePlace.ToStation => "Arrives in " + ComputerParts.Minutes(left),
                CargoShuttlePlace.ToCentCom => "At CentCom in " + ComputerParts.Minutes(left),
                _ => "Starting its engines",
            };
        }

        private void Fly()
        {
            (CargoShuttlePlace place, float left) = _now();
            _trip = place == CargoShuttlePlace.ToStation ? Mathf.Max(_trip, left, CargoShuttleClock.TransitSeconds) : CargoShuttleClock.TransitSeconds;
            float gone = 1f - Mathf.Clamp01(left / _trip);
            float at = place switch
            {
                CargoShuttlePlace.ToStation => gone,
                CargoShuttlePlace.Station or CargoShuttlePlace.LeavingStation => 1f,
                CargoShuttlePlace.ToCentCom => 1f - gone,
                _ => 0f,
            };
            _ship.style.left = Length.Percent(100f * at);
            _ship.EnableInClassList("is-back", place is CargoShuttlePlace.Station or CargoShuttlePlace.LeavingStation or CargoShuttlePlace.ToCentCom);
            _flares = !_flares;
            _flame.EnableInClassList("is-lit", place is not (CargoShuttlePlace.CentCom or CargoShuttlePlace.Station));
            _flame.EnableInClassList("is-long", _flares);
            _centCom.EnableInClassList("is-here", place == CargoShuttlePlace.CentCom);
            _bay.EnableInClassList("is-here", place == CargoShuttlePlace.Station);
        }
    }
}
