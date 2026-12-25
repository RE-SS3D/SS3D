using System.IO;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Health;
using UnityEditor;

namespace EditorTests
{
    /// <summary>A recording added to the folder but not to its set would never play.</summary>
    public sealed class MouthAudioTests
    {
        private const string Vocal = "Assets/Art/Sound/Entities/Humanoids/Human/Vocal/";

        [TestCase("Eat&Drink", "Eat")]
        [TestCase("Eat&Drink", "Drink")]
        [TestCase("Burp", "Burp")]
        public void EveryRecordingIsInItsSet(string folder, string name)
        {
            string[] set = name switch
            {
                "Eat" => MouthAudio.Eat,
                "Drink" => MouthAudio.Drink,
                _ => MouthAudio.Burp,
            };
            string[] recordings = Directory.GetFiles(Vocal + folder, name + "*")
                .Where(file => !file.EndsWith(".meta"))
                .Select(file => AssetDatabase.AssetPathToGUID(file.Replace('\\', '/')))
                .ToArray();
            CollectionAssert.IsNotEmpty(recordings);
            CollectionAssert.AreEquivalent(recordings, set);
        }
    }
}
