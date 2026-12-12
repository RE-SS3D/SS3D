namespace SS3D.Systems.Npc
{
    /// <summary>
    /// <c>AssetDatabases.Sounds</c> clip ids for creatures, and the named sets an <see cref="NpcProfile"/>'s sound fields
    /// may give instead of one clip id (npcs.md §8). SS14 CC0 imports under <c>Art/Sound/Entities/Fauna/SS14/</c>.
    /// </summary>
    public static class NpcAudioTrackIds
    {
        /// <summary>SS14 <c>Animals/dog_bark1–3.ogg</c>.</summary>
        public const string DogBark1 = "a2173ea454db21a5283c7cf0029cc435";
        public const string DogBark2 = "24887720cd5e04dc5a0feacf9d32e99c";
        public const string DogBark3 = "03795177b02f1bdb0861116303b79ae0";

        /// <summary>SS14 <c>Animals/small_dog_bark_happy.ogg</c>: a pat's reply.</summary>
        public const string SmallDogBarkHappy = "2c1ced5d8d05dc7e7bdf4d9560d71ec1";

        /// <summary>SS14 <c>Animals/mouse_squeak.ogg</c>: a rat stepped over, hurt or killed.</summary>
        public const string MouseSqueak = "3245fd75e41847508d23b58525ef4719";

        /// <summary>Set names for the profile fields.</summary>
        public const string IanBark = "npc.ian.bark";
        public const string IanBarkHappy = "npc.ian.bark_happy";
        public const string RatSqueak = "npc.rat.squeak";

        private static readonly string[] IanBarks = { DogBark1, DogBark2, DogBark3 };
        private static readonly string[] IanBarksHappy = { SmallDogBarkHappy };
        private static readonly string[] RatSqueaks = { MouseSqueak };

        /// <summary>
        /// The clip to play for a profile's sound field: one of a named set's at random (<paramref name="roll"/> in [0, 1)),
        /// or the field itself when it is a clip id. Empty: silent.
        /// </summary>
        public static string Pick(string idOrSet, double roll)
        {
            string[] set = idOrSet switch
            {
                IanBark => IanBarks,
                IanBarkHappy => IanBarksHappy,
                RatSqueak => RatSqueaks,
                _ => null,
            };

            if (set == null)
            {
                return idOrSet;
            }

            return set[System.Math.Min(set.Length - 1, (int)(roll * set.Length))];
        }
    }
}
