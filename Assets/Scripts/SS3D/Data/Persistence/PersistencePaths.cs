using System.IO;

namespace SS3D.Data.Persistence
{
    public static class PersistencePaths
    {
        public const string LegacyTilemaps = "/Tilemaps";
        public const string StationTemplates = "/StationTemplates";
        /// <summary>The official maps in a player build. The updater replaces the folder whole; the game never writes to it.</summary>
        public const string PlayerOfficialMaps = "/Maps/Official";
        /// <summary>Maps saved in the Unity Editor that aren't official. Gitignored.</summary>
        public const string EditorUserMaps = "/UserMaps";

        /// <summary>
        /// The official maps and their list (2026-12_map-lifecycle.md, Official and user storage). In the Unity Editor
        /// it is the repo's StationTemplates/, which programmers keep editing and committing.
        /// </summary>
        public static string OfficialMaps => UnityEngine.Application.isEditor ? StationTemplates : PlayerOfficialMaps;

        /// <summary>Where maps that aren't official are saved: StationTemplates/ in a player build, as before.</summary>
        public static string UserMaps => UnityEngine.Application.isEditor ? EditorUserMaps : StationTemplates;

        /// <summary>Which maps in <see cref="OfficialMaps"/> are official (<see cref="Persistence.MapManifest"/>).</summary>
        public static string MapManifest => OfficialMaps + "/" + Persistence.MapManifest.FileName;
        /// <summary>The manifest a release generates, with each official file's hash and earlier revisions.</summary>
        public static string OfficialRevisions => OfficialMaps + "/" + Persistence.MapManifest.ReleaseFileName;
        /// <summary>The map editor's saved templates (rooms and shuttles), shared by every map. Gitignored.</summary>
        public const string TileGroups = "/TileGroups";
        /// <summary>The templates that ship with the game: committed, and written only from the Unity Editor.</summary>
        public static string OfficialTemplates => OfficialTemplatesIn(
            Paths.GetPath(GamePaths.Data, true), UnityEngine.Application.isEditor);

        /// <summary>
        /// A release carries them beside the official maps, so the updater replaces them with those. A player built
        /// straight from the Unity Editor isn't packaged and has no such folder: it reads the committed ones, as the Editor does.
        /// </summary>
        public static string OfficialTemplatesIn(string dataRoot, bool isEditor) =>
            isEditor || !Directory.Exists(dataRoot + PlayerOfficialMaps) ? "/Templates" : PlayerOfficialMaps + "/Templates";
        public const string ServerMeta = "/ServerMeta";
        public const string ServerMetaPermissions = ServerMeta + "/permissions";
        public const string RoundHistory = ServerMeta + "/round-history";
        public const string ServerInfo = ServerMeta + "/server-info";
        public const string ResetHealth = ServerMeta + "/reset-health";
        /// <summary>The bans in force, written by <c>BanStore</c> (admin-tools.md §7). It may hold addresses, so it never leaves the server.</summary>
        public const string Bans = ServerMeta + "/bans.jsonl";
        /// <summary>What the station AI's model cost today (<c>StationAiDaySpending</c>).</summary>
        public const string StationAiSpending = ServerMeta + "/station-ai-spending";
        public const string BugReports = ServerMeta + "/bugs";
        /// <summary>Folder of JPEGs attached to dialog reports in <see cref="BugReports"/>.</summary>
        public const string BugScreenshots = ServerMeta + "/bug-screenshots";
        /// <summary>Reports clients send by themselves after an exception, a lost connection or a crash.</summary>
        public const string ClientReports = ServerMeta + "/client-reports";
    }
}
