namespace SS3D.Systems.Cargo.Shuttle
{
    /// <summary>Where the cargo shuttle is, or what it is doing (/tg/ <c>docking_port/mobile</c> modes).</summary>
    public enum CargoShuttlePlace : byte
    {
        /// <summary>At CentCom, where it starts: it can be called.</summary>
        CentCom = 0,

        /// <summary>Called; its engines light up.</summary>
        LeavingCentCom = 1,

        ToStation = 2,

        /// <summary>At the cargo dock: it can be loaded, unloaded and sent away.</summary>
        Station = 3,

        /// <summary>Sent away; its engines light up and its hatch is still open.</summary>
        LeavingStation = 4,

        ToCentCom = 5,
    }

    /// <summary>
    /// The cargo shuttle's timetable (cargo.md §2): each trip is /tg/'s <c>ignitionTime</c> at the dock and then its <c>callTime</c>.
    /// Pure C#.
    /// </summary>
    public sealed class CargoShuttleClock
    {
        public const float IgnitionSeconds = 5.5f;
        public const float TransitSeconds = 60f;

        public CargoShuttlePlace Place { get; private set; }

        /// <summary>Until the next place; 0 while it stands somewhere.</summary>
        public float SecondsLeft { get; private set; }

        /// <summary>How long the flight it is on takes from end to end: /tg/'s minute, or as long as CentCom borrowed it for.</summary>
        public float TripSeconds { get; private set; } = TransitSeconds;

        /// <summary>Until it is at the other end.</summary>
        public float SecondsToArrival => SecondsLeft + (Place is CargoShuttlePlace.LeavingCentCom or CargoShuttlePlace.LeavingStation ? TransitSeconds : 0f);

        public bool IsStanding => Place is CargoShuttlePlace.CentCom or CargoShuttlePlace.Station;

        /// <summary>Calls it from CentCom, or sends it back there. False while it is on its way.</summary>
        public bool Send()
        {
            if (!IsStanding)
            {
                return false;
            }

            Start(Place + 1);
            return true;
        }

        /// <summary>CentCom borrowed it: it leaves for the station at once and takes <paramref name="tripSeconds"/>. False when it isn't there.</summary>
        public bool Lend(float tripSeconds)
        {
            if (Place != CargoShuttlePlace.CentCom)
            {
                return false;
            }

            Start(CargoShuttlePlace.ToStation);
            SecondsLeft = tripSeconds;
            TripSeconds = tripSeconds;
            return true;
        }

        /// <summary>True when that brought it to the next place.</summary>
        public bool Tick(float seconds)
        {
            if (IsStanding)
            {
                return false;
            }

            SecondsLeft -= seconds;
            if (SecondsLeft > 0f)
            {
                return false;
            }

            Start(Place == CargoShuttlePlace.ToCentCom ? CargoShuttlePlace.CentCom : Place + 1);
            return true;
        }

        public void Reset() => Start(CargoShuttlePlace.CentCom);

        private void Start(CargoShuttlePlace place)
        {
            Place = place;
            TripSeconds = TransitSeconds;
            SecondsLeft = place switch
            {
                CargoShuttlePlace.LeavingCentCom or CargoShuttlePlace.LeavingStation => IgnitionSeconds,
                CargoShuttlePlace.ToStation or CargoShuttlePlace.ToCentCom => TransitSeconds,
                _ => 0f,
            };
        }
    }
}
