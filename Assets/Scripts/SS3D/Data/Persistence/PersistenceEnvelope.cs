using System;
using System.Collections.Generic;

namespace SS3D.Data.Persistence
{
    [Serializable]
    public class PersistenceEnvelope
    {
        /// <summary>
        /// The format version this build writes. <see cref="SchemaHistory"/> says what each version added; raise both together.
        /// </summary>
        public const int CurrentSchemaVersion = 10;

        /// <summary>
        /// A template saved by a newer build: it still loads, but settings that build added may be missing here.
        /// </summary>
        public static bool IsNewerThanThisBuild(int schemaVersion) => schemaVersion > CurrentSchemaVersion;

        public const string StationTemplateType = "station-template";

        public const string ServerMetaType = "server-meta";

        public int schemaVersion;

        public string envelopeType;

        public string createdAt;

        public string gameVersion;

        public List<PersistenceChunk> chunks = new();
    }
}
