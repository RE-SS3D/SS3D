using System;
using UnityEngine;

namespace SS3D.Systems.Tile.Validation
{
    /// <summary>
    /// The spots a shared map's merge couldn't settle by itself (Tools/maps/applymap.py). The merged map it hands back to the
    /// mapper lists them in a <c>map-conflicts</c> chunk, and Map Check shows each as a warning with Locate. No
    /// contributor reads the chunk, so saves carry it unchanged until the map is submitted again, which drops it.
    /// </summary>
    public static class SubmissionSpots
    {
        public const string ContributorId = "map-conflicts";
        public const string Category = "Submission";

        public static void Add(MapValidationReport report, string payloadJson)
        {
            if (string.IsNullOrEmpty(payloadJson))
                return;

            SavedSubmissionSpots saved;
            try
            {
                saved = JsonUtility.FromJson<SavedSubmissionSpots>(payloadJson);
            }
            catch (ArgumentException)
            {
                return;
            }

            if (saved?.spots == null)
                return;

            for (int i = 0; i < saved.spots.Length; i++)
            {
                SavedSubmissionSpot spot = saved.spots[i];
                if (spot == null || string.IsNullOrEmpty(spot.title))
                    continue;

                report.AddIssue($"submission-spot:{i}", true, Category, spot.title, $"{spot.title}. {spot.body}",
                    new Vector3(spot.x, 0f, spot.z), spot.hasCell);
            }
        }
    }

    [Serializable]
    public sealed class SavedSubmissionSpots
    {
        public SavedSubmissionSpot[] spots = Array.Empty<SavedSubmissionSpot>();
    }

    [Serializable]
    public sealed class SavedSubmissionSpot
    {
        public string title;
        public string body;
        public bool hasCell;
        public int x;
        public int z;
    }
}
