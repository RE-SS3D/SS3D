using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Audio;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// Jukebox songs used to play over each other: stopping took the first child source, which could be a finished one
    /// left parented from an earlier song, while the playing one ran on.
    /// </summary>
    public class JukeboxAudioTests
    {
        private readonly List<GameObject> _created = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _created)
            {
                if (go != null)
                {
                    Object.DestroyImmediate(go);
                }
            }

            _created.Clear();
        }

        [Test]
        public void Release_StaleAndCurrentSourcesUnderParent_BothReturnToPool()
        {
            Transform poolRoot = Create("Pool").transform;
            Transform jukebox = Create("Jukebox").transform;
            List<AudioSource> pool = new() { CreateSource(poolRoot), CreateSource(poolRoot), CreateSource(poolRoot) };
            pool[0].transform.SetParent(jukebox);
            pool[1].transform.SetParent(jukebox);

            int released = AudioSubSystem.ReleaseSourcesUnder(pool, jukebox, poolRoot);

            Assert.AreEqual(2, released);
            Assert.AreEqual(0, jukebox.childCount, "no pooled source is left on the jukebox");
            Assert.IsTrue(pool.TrueForAll(source => source.transform.parent == poolRoot));
        }

        [Test]
        public void Release_SourceUnderOtherParent_IsLeftAlone()
        {
            Transform poolRoot = Create("Pool").transform;
            Transform jukebox = Create("Jukebox").transform;
            Transform generator = Create("Generator").transform;
            List<AudioSource> pool = new() { CreateSource(poolRoot), CreateSource(poolRoot) };
            pool[0].transform.SetParent(jukebox);
            pool[1].transform.SetParent(generator);

            AudioSubSystem.ReleaseSourcesUnder(pool, jukebox, poolRoot);

            Assert.AreEqual(generator, pool[1].transform.parent);
        }

        [Test]
        public void Release_DestroyedSource_IsSkipped()
        {
            Transform poolRoot = Create("Pool").transform;
            Transform jukebox = Create("Jukebox").transform;
            List<AudioSource> pool = new() { CreateSource(jukebox), CreateSource(jukebox) };
            Object.DestroyImmediate(pool[0].gameObject);

            Assert.AreEqual(1, AudioSubSystem.ReleaseSourcesUnder(pool, jukebox, poolRoot));
        }

        [Test]
        public void Playback_Stopped_KeepsSong()
        {
            JukeboxPlayback stopped = new JukeboxPlayback(true, 2, 50).Stopped();

            Assert.IsFalse(stopped.IsOn);
            Assert.AreEqual(2, stopped.Song);
        }

        [Test]
        public void Playback_NextSong_WrapsAndRestarts()
        {
            JukeboxPlayback next = new JukeboxPlayback(true, 2, 50).NextSong(3, 900);

            Assert.AreEqual(0, next.Song);
            Assert.AreEqual(900u, next.StartTick);
            Assert.IsTrue(next.IsOn);
        }

        private GameObject Create(string name)
        {
            GameObject go = new(name);
            _created.Add(go);
            return go;
        }

        private AudioSource CreateSource(Transform parent)
        {
            GameObject go = Create("Source");
            go.transform.SetParent(parent);
            return go.AddComponent<AudioSource>();
        }
    }
}
