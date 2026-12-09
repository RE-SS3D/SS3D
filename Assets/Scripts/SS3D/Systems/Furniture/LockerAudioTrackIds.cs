namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// <c>AssetDatabases.Sounds</c> clip ids for lockers: /tg/station's older closet sounds, the owner's Sound Bible picks
    /// (current /tg/ plays <c>closet_open</c>, <c>closet_close</c> and <c>closet_lock</c>, which our /tg/ clip set lacks).
    /// </summary>
    public static class LockerAudioTrackIds
    {
        /// <summary>/tg/station <c>sound/machines/click.ogg</c>: the door opening or closing.</summary>
        public const string Door = "d33a6569f4704e6c8a05c4f7162a315f";

        /// <summary>/tg/station <c>sound/machines/locktoggle.ogg</c>: the lock engaging or releasing.</summary>
        public const string LockToggle = "e15d0f2196f94cbc80832193ac4f2cb0";

        /// <summary>/tg/ plays both at volume 50; SS3D's door and switch clicks sit about there.</summary>
        public const float Volume = 0.5f;
    }
}
