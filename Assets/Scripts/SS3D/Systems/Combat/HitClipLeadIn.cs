using System.Collections.Generic;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// Where in a hit's clip its blow is. The clips open with near silence, a /tg/ punch with 0.13 to 0.28 s of it, longer than
    /// the punch's own windup, so played from the top they sounded late (the owner, 2026-12-25). Played from here, a hit is heard
    /// as it lands. Measured from the files (<c>HitClipLeadInTests</c>): a replaced clip needs its own.
    /// </summary>
    public static class HitClipLeadIn
    {
        private static readonly Dictionary<string, float> Seconds = new()
        {
            ["3ba59cff250d426eb1550e776ff186b7"] = 0.282f, // Punch1.ogg
            ["9abd1d6a4224464f96aad6a22f097b41"] = 0.161f, // Punch2.ogg
            ["301ac44d34ea40ed97a4cfc64326f50e"] = 0.220f, // Punch3.ogg
            ["dffa86b077114c2b8375381fbf50f02a"] = 0.127f, // Punch4.ogg
            ["9bf1997d46a044feb11c0809399c7f47"] = 0.035f, // GenHit1.ogg
            ["d3cd4d8280ed403989a2074b20f715c4"] = 0.030f, // GenHit2.ogg
            ["8ef693426e8e475e857d4aa85589e6f7"] = 0.014f, // BladeSlice.ogg
            ["d706a7c5d56d4b99a94ed33d1182c5a7"] = 0.035f, // EGloves.ogg
            ["d51c22cac1214820a6ccfe7c58a858c6"] = 0.150f, // Welder.ogg
            ["4f274d3d93864b37b2b6bb4c3c09c641"] = 0.030f, // PunchMiss.ogg
            ["6fab86354b054a54b8b4828f689970e4"] = 0.058f, // Punch1.ogg
            ["82588e82537544f59a9a0d330ff3d7ee"] = 0.042f, // Punch2.ogg
            ["36c53e237ddb426ea20825ce79dd1737"] = 0.028f, // GenHit1.ogg
            ["d592855338f1467d897447bbfee4dc11"] = 0.012f, // WeakHit1.ogg
            ["ef71dd3508fc4bb08994dac77bd48140"] = 0.102f, // Pierce.ogg
            ["8892d96a3d6d4eceb040c775cecb7a4c"] = 0.101f, // BulletHit.ogg
            ["3cd350866d2be174584b9acd88c39bc6"] = 0.031f, // MetalHit1.wav
            ["02bde19c53af4ddea8d833976eca87a5"] = 0.146f, // Medium Hit Metal Thin1.wav
            ["99b6fe945b3d41a687620ea39eb32905"] = 0.335f, // Medium Hit Metal Thin2.wav
            ["02e4d9a5316845c3be50ed367526ac13"] = 0.041f, // Medium Hit Metal Thin3.wav
            ["d2fff2d63bc34d3bb7407aebe5cc1b2c"] = 0.157f, // Medium Hit Metal Thin4.wav
            ["d1c05c1962e46d24bb24a817c61de9e9"] = 0.020f, // WoodHit1.ogg
            ["d0b0c2f8856a493d831028f0ad3d7494"] = 1.116f, // Medium Hit Wood1.wav
            ["56126974866f48b99e877c2dce55c732"] = 0.572f, // Light Hit Wood1.wav
            ["1da3ce1baa4a46e880201d11cbf8bdb8"] = 0.199f, // Light Hit Wood2.wav
            ["27c4891cb4354e5ba0d58da8058e82ed"] = 0.103f, // ThudSwoosh.ogg
            ["bbc50505d2224753aabe5f1dc915dcb1"] = 0.039f, // Splat.ogg
            ["d6baab8c168a439ba6e13e00d7941e2e"] = 0.104f, // Blood1.ogg
        };

        /// <summary>The seconds into the clip to start it at; 0 for one that starts with its sound.</summary>
        public static float Of(string clipId) => Seconds.TryGetValue(clipId, out float seconds) ? seconds : 0f;
    }
}
