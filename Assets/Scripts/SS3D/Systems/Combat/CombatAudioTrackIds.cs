namespace SS3D.Systems.Combat
{
    /// <summary>
    /// <c>AssetDatabases.Sounds</c> clip ids for combat SFX. Surface impacts and the C-20r's report are SS14
    /// CC-BY-SA-3.0 imports under <c>Assets/Art/Sound/Items/Weapons/Firearms/SS14/</c>; /tg/station's gunshots, reload
    /// and pierce sounds (the owner's Sound Bible picks) sit in its <c>TG/</c> folder. Energy reports and impacts live
    /// under <c>Items/Weapons/Energy/SS14/</c> and <c>TG/</c>.
    /// See <c>Assets/Art/Sound/ATTRIBUTIONS.md</c> for per-clip sources and licenses.
    /// </summary>
    public static class CombatAudioTrackIds
    {
        public static string[] FireFor(RangedVisualStyle style) => style switch
        {
            RangedVisualStyle.Laser => LaserFire,
            RangedVisualStyle.Emitter => LaserFire,
            RangedVisualStyle.Ion => IonFire,
            RangedVisualStyle.Taser => TaserFire,
            _ => GunFire,
        };

        public const string FlameJet = "a84cef50ecde439ab9da0a34ce80cb92";

        /// <summary>/tg/ <c>laser.ogg</c>.</summary>
        public static readonly string[] LaserFire = { "1551e13f4fbf45009660b759a5a825e8" };
        /// <summary>/tg/ <c>ionrifle.ogg</c>.</summary>
        public static readonly string[] IonFire = { "b3fa120200584dabaf5298cc2ecef90e" };
        public static readonly string[] TaserFire = { "46d1ebcf19d64594a03b8053351b1a3a" };
        public static readonly string[] EnergyHit = { "a6351208c22943d8a9e52e4a37bf9ced", "e48acffcbdc544129677ae54abbfd947" };
        public static readonly string[] EnergyFleshHit = { "32bf9af821e047a49907cd5d1b76d077", "bfcb361d68ba498eade01a32f2ff5037" };
        /// <summary>/tg/ <c>empty.ogg</c>: an energy gun out of charge, and its cell going in.</summary>
        public const string EnergyReady = "f81c57554fbf4295a474b3b2afe5c27b";

        /// <summary>/tg/ <c>welderactivate.ogg</c> / <c>welderdeactivate.ogg</c>: the flamethrower's igniter on and off.</summary>
        public const string FlameIgnite = "c51cfba0ad434625b95b88e059000ac4";
        public const string FlameExtinguish = "ef829fbcc200440c9f1ab92489991148";

        /// <summary>/tg/'s older <c>gunshot2-4.ogg</c> for the M4's report (its current rifle shot isn't in our clip set).</summary>
        public static readonly string[] GunFire =
        {
            "711a49dd83ed48abb54ad93b39383beb", // TG/Gunshot2.ogg
            "20dfd8951d434ceeafedf9f0f4048a6f", // TG/Gunshot3.ogg
            "6f7b9614018048078f0fd01be06ad2ad", // TG/Gunshot4.ogg
        };

        /// <summary>
        /// Ballistic gunshot and reload clips for <paramref name="set"/>: the M4's rifle set, the C-20r's SMG set,
        /// and /tg/'s <c>gunshot.ogg</c> for both pistols. Every gun reloads with /tg/'s one set of magazine and slide
        /// sounds. The dry-fire click is shared.
        /// </summary>
        public static FirearmSounds SoundsFor(FirearmSoundSet set) => set switch
        {
            FirearmSoundSet.Smg => Smg,
            FirearmSoundSet.Pistol or FirearmSoundSet.ServicePistol => Pistol,
            FirearmSoundSet.Shotgun => Shotgun,
            _ => Rifle,
        };

        /// <summary>/tg/ <c>gun_magazine_remove_full.ogg</c>: a magazine with rounds left pulled free.</summary>
        public static readonly string[] MagazineOutFull = { "2af5a48beefe46b3a4cbe77da7d49c96" };

        /// <summary>/tg/ <c>gun_magazine_remove_empty_1-4.ogg</c>: an empty magazine pulled free.</summary>
        public static readonly string[] MagazineOutEmpty =
        {
            "664884bbc599438f832572c6e6539293", "af754b55c9ff4f228b08e0d31ea78440", "fc0680ae30e543dda14d6264b44a772d",
            "d5a58c1b5b6448098517513cdf79458b",
        };

        /// <summary>/tg/ <c>gun_magazine_insert_full_1-5.ogg</c>: a magazine seated.</summary>
        public static readonly string[] MagazineIn =
        {
            "8f89c0add1e1470ab77d6b5c252d3c2d", "935fffe17d7d4af0bf27521d2b0b3b93", "32a57b7ab3df46d099e589787c982548",
            "dd09b1ec68844b828841dc7c326c7cfd", "a41fb2486f3547e0a81880fea11e9309",
        };

        /// <summary>/tg/ <c>gun_chamber_round.ogg</c> and <c>gun_slide_lock_1-5.ogg</c>: the bolt or slide released.</summary>
        public static readonly string[] Cock =
        {
            "2990ef3217e74b709b77b9cc7dc079d9", "af7166e8d5894ed59b8ca4a26e2df9b2", "ae999de86f1d4c608491138a859fc5db",
            "b9a81c16ef45437bb347fe6b947d69ca", "50c0cf806d6e475796247bf86bc543b6", "2b3315164e8c48758fe4908c69dfca6d",
        };

        private static readonly FirearmSounds Rifle = new(GunFire);

        private static readonly FirearmSounds Smg = new(new[] { "3a9db0b2c069b71a6906d15d98b6ddb7" }); // C20RFire.ogg

        private static readonly FirearmSounds Pistol = new(new[] { "37abdfb80932497d816d807666e68320" }); // TG/Gunshot.ogg

        /// <summary>/tg/ <c>shotgun/shot.ogg</c>, the double-barrel's report.</summary>
        private static readonly FirearmSounds Shotgun = new(new[] { "96a8d4bfd59a48749c0d06cbcb99ff00" }); // TG/ShotgunShot.ogg

        /// <summary>/tg/ <c>shotgun/insert_shell.ogg</c>: a shell pushed into a barrel of the double-barrel shotgun.</summary>
        public const string ShotgunInsertShell = "fcf065630f7c4ba3acae12669559b715"; // TG/ShotgunInsertShell.ogg

        /// <summary>/tg/ <c>shotgun/rack.ogg</c>: the double-barrel snapping shut (/tg/'s own shuts silently).</summary>
        public const string ShotgunClose = "debb54143670480aae9d82b8cab6347d"; // TG/ShotgunRack.ogg

        /// <summary>Fire selector moved to automatic (SS3D-Art AR-15 foley).</summary>
        public const string FireSelectorAuto = "66c7be1399df456dab9df6d0fe70688d"; // AR Fire Selector Down.wav

        /// <summary>Fire selector moved back to semi-automatic.</summary>
        public const string FireSelectorSemi = "4ac791bc41dd4265839487e58464e2d0"; // AR Fire Selector Up.wav

        /// <summary>Dry-fire click when the mag is empty.</summary>
        public const string GunEmpty = "c09143590f9c417ab03c13e03f8fb274"; // Empty.ogg

        /// <summary>/tg/ <c>pierce.ogg</c>, a projectile's default <c>hitsound</c>: a bullet hitting a body.</summary>
        public static readonly string[] BulletFleshHit = { "ef71dd3508fc4bb08994dac77bd48140" };

        /// <summary>
        /// A bullet hitting anything but a body: SS14's <c>BulletHit.ogg</c> only, the owner's Sound Bible pick (/tg/
        /// plays nothing on a wall unless the bullet ricochets). <c>Ric1</c>–<c>Ric5</c> stay registered but unused.
        /// A bullet hitting a body plays <see cref="BulletFleshHit"/> instead, and an energy shot its own flesh hit.
        /// </summary>
        public static readonly string[] SurfaceHit =
        {
            "8892d96a3d6d4eceb040c775cecb7a4c", // BulletHit.ogg
        };

        /// <summary>
        /// Flesh impact variety (SS14 punch / genhit / weak_hit) — health damage path, for a hit that brings no sound
        /// of its own (melee and gunfire bring theirs; see <c>HealthVocalAudio.NoteHitSoundPlayed</c>).
        /// </summary>
        public static readonly string[] FleshHit =
        {
            "6fab86354b054a54b8b4828f689970e4",
            "82588e82537544f59a9a0d330ff3d7ee",
            "36c53e237ddb426ea20825ce79dd1737",
            "d592855338f1467d897447bbfee4dc11",
        };
    }

    /// <summary>
    /// One ballistic gun's sound clip ids (<c>AssetDatabases.Sounds</c>): its own report, and the reload clips every gun
    /// shares, each a random pick from its /tg/ set.
    /// </summary>
    public readonly struct FirearmSounds
    {
        public readonly string[] Fire;

        public FirearmSounds(string[] fire)
        {
            Fire = fire;
        }

        /// <summary>A magazine with rounds left pulled free.</summary>
        public string MagazineOut => Pick(CombatAudioTrackIds.MagazineOutFull);

        public string MagazineIn => Pick(CombatAudioTrackIds.MagazineIn);

        public string Cock => Pick(CombatAudioTrackIds.Cock);

        /// <summary>The magazine pulled free: /tg/'s full or empty eject, by the rounds left in it.</summary>
        public string MagazineOutFor(int roundsLeft) =>
            roundsLeft > 0 ? MagazineOut : Pick(CombatAudioTrackIds.MagazineOutEmpty);

        private static string Pick(string[] clips) => clips[UnityEngine.Random.Range(0, clips.Length)];
    }
}
