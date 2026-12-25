using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Audio;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// Footfalls (audio.md §3, after /tg/station's footstep tables): which clips each floor and footwear take, that every clip is
    /// registered and plays positionally, and that the floor assets say what they sound like underfoot.
    /// </summary>
    public class FootstepAudioTests
    {
        private const string Floors = "Assets/Content/Data/TileMap/Resources/Structures/Floors/";

        private static IEnumerable<FootstepSurface> Surfaces => Enum.GetValues(typeof(FootstepSurface)).Cast<FootstepSurface>();

        private static IEnumerable<FootwearKind> Footwear => Enum.GetValues(typeof(FootwearKind)).Cast<FootwearKind>();

        [Test]
        public void EveryFootstepClip_IsRegistered_AndMono()
        {
            SS3D.Data.AssetDatabases.AssetDatabase sounds =
                AssetDatabase.LoadAssetAtPath<SS3D.Data.AssetDatabases.AssetDatabase>("Assets/Content/Data/Databases/Sounds.asset");
            HashSet<string> ids = new();
            foreach (FootstepSurface surface in Surfaces)
            {
                foreach (FootwearKind footwear in Footwear)
                {
                    string[] clips = FootstepSounds.For(surface, footwear).Clips;
                    Assert.That(clips, Is.Not.Empty, $"{footwear} on {surface} has clips");
                    ids.UnionWith(clips);
                }
            }

            foreach (string id in ids)
            {
                string path = AssetDatabase.GUIDToAssetPath(id);
                Assert.IsTrue(sounds.Assets.ContainsKey(id), $"{path} ({id}) is registered in Sounds.asset");
                Assert.That(sounds.Assets[id], Is.TypeOf<AudioClip>());
                AudioImporter importer = (AudioImporter)AssetImporter.GetAtPath(path);
                Assert.IsTrue(importer.forceToMono, $"{path} imports mono, so it plays positionally");

                // /tg/'s own recordings peak near -20 dB, about 25 dB under an airlock: unheard in the v0.24 playtest.
                AudioClip clip = (AudioClip)sounds.Assets[id];
                float[] samples = new float[clip.samples * clip.channels];
                Assert.IsTrue(clip.LoadAudioData() && clip.GetData(samples, 0), path);
                Assert.Greater(samples.Max(Mathf.Abs), 0.2f, $"{path} is levelled (-22 dB mean, -3 dB peak at most), so it can be heard");
            }
        }

        [Test]
        public void Magboots_StepHeavy_OnEveryFloor()
        {
            foreach (FootstepSurface surface in Surfaces)
            {
                Assert.AreSame(FootstepAudioTrackIds.Heavy, FootstepSounds.For(surface, FootwearKind.Magboots).Clips, surface.ToString());
            }
        }

        [TestCase(FootstepSurface.Floor)]
        [TestCase(FootstepSurface.Plating)]
        [TestCase(FootstepSurface.Catwalk)]
        public void BareFeet_OnAHardFloor_StepBare(FootstepSurface surface)
        {
            Assert.AreSame(FootstepAudioTrackIds.HardBarefoot, FootstepSounds.For(surface, FootwearKind.Barefoot).Clips);
        }

        [Test]
        public void Shoes_SoundLikeTheFloor()
        {
            Assert.AreSame(FootstepAudioTrackIds.Floor, FootstepSounds.For(FootstepSurface.Floor, FootwearKind.Shod).Clips);
            Assert.AreSame(FootstepAudioTrackIds.Plating, FootstepSounds.For(FootstepSurface.Plating, FootwearKind.Shod).Clips);
            Assert.AreSame(FootstepAudioTrackIds.Wood, FootstepSounds.For(FootstepSurface.Wood, FootwearKind.Shod).Clips);
            Assert.AreSame(FootstepAudioTrackIds.Catwalk, FootstepSounds.For(FootstepSurface.Catwalk, FootwearKind.Shod).Clips);
        }

        [Test]
        public void Carpet_IsQuieterAndCarriesLess_ThanPlating()
        {
            FootstepSound carpet = FootstepSounds.For(FootstepSurface.Carpet, FootwearKind.Shod);
            FootstepSound plating = FootstepSounds.For(FootstepSurface.Plating, FootwearKind.Shod);
            Assert.Less(carpet.Volume, plating.Volume);
            Assert.Less(carpet.ExtraRange, plating.ExtraRange);
        }

        [TestCase("Tiles/TIleGrey.asset", FootstepSurface.Floor)]
        [TestCase("Tiles/TileGreyDark.asset", FootstepSurface.Floor)]
        [TestCase("Tiles/TileWhite.asset", FootstepSurface.Floor)]
        [TestCase("Tiles/TileKitchen.asset", FootstepSurface.Floor)]
        [TestCase("Tiles/TileBar.asset", FootstepSurface.Floor)]
        [TestCase("Tiles/TileReinforced.asset", FootstepSurface.Floor)]
        [TestCase("Tiles/TilePlating.asset", FootstepSurface.Plating)]
        [TestCase("Tiles/TileWood.asset", FootstepSurface.Wood)]
        [TestCase("Tiles/TileCarpet.asset", FootstepSurface.Carpet)]
        [TestCase("Tiles/TileCarpetGrimy.asset", FootstepSurface.Carpet)]
        [TestCase("Tiles/TileLight.asset", FootstepSurface.Floor)]
        [TestCase("Tiles/ShuttleFloorVariants/TileShuttleGrey.asset", FootstepSurface.Floor)]
        [TestCase("Tiles/TileGrass.asset", FootstepSurface.Grass)]
        [TestCase("Tiles/TileDirt.asset", FootstepSurface.Sand)]
        [TestCase("Plenum.asset", FootstepSurface.Plating)]
        [TestCase("Catwalk.asset", FootstepSurface.Catwalk)]
        [TestCase("Lattice.asset", FootstepSurface.Catwalk)]
        public void FloorAsset_SaysWhatItSoundsLikeUnderfoot(string floor, FootstepSurface surface)
        {
            TileObjectSo so = AssetDatabase.LoadAssetAtPath<TileObjectSo>(Floors + floor);
            Assert.IsNotNull(so, floor);
            Assert.AreEqual(surface, so.footstepSurface, $"{floor}: set footstepSurface on the floor asset");
        }

        [Test]
        public void OnlyABodyOnItsFeet_Steps()
        {
            Assert.IsTrue(FootstepAudio.IsOnItsFeet(false, default), "standing or walking");
            Assert.IsFalse(FootstepAudio.IsOnItsFeet(true, default), "knocked down or downed");
            Assert.IsFalse(FootstepAudio.IsOnItsFeet(false, new BodyAnimationSnapshot { IsFloating = true }), "floating");
            Assert.IsFalse(FootstepAudio.IsOnItsFeet(false, new BodyAnimationSnapshot { IsSeated = true }), "seated");
            Assert.IsFalse(FootstepAudio.IsOnItsFeet(false, new BodyAnimationSnapshot { IsCrawling = true }), "crawling");
            Assert.IsFalse(FootstepAudio.IsOnItsFeet(false, new BodyAnimationSnapshot { IsBeingDragged = true }), "dragged");
        }

        [Test]
        public void Human_HasFootstepAudio()
        {
            GameObject human = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Content/WorldObjects/Entities/Humanoids/Human/Human.prefab");
            Assert.IsNotNull(human.GetComponent<FootstepAudio>(), "Human.prefab steps (FootstepContentSetup.WireHuman)");
        }
    }
}
