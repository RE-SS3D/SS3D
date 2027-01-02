using SS3D.Systems.ActionMessages;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Construction.Posters
{
    /// <summary>Why a poster can't go up, or <see cref="None"/>.</summary>
    public enum PosterRefusal : byte
    {
        None = 0,

        /// <summary>The player isn't standing on the cell straight in front of a face (/tg/: "stand in line with wall!").</summary>
        NotInLine = 1,

        /// <summary>A window, a door or a girder: /tg/ hangs posters on closed turfs only.</summary>
        NotAFinishedWall = 2,

        /// <summary>The face, or a face beside it on the same wall, already holds a mount (/tg/: "no room!").</summary>
        NoRoom = 3,
    }

    /// <summary>
    /// The rules for putting a poster up, taking it down and ripping it (construction.md §9c, from /tg/
    /// <c>code/game/objects/effects/posters/poster.dm</c>). Pure, so the client's offer, the server's start and its
    /// completion check all ask the same questions.
    /// </summary>
    public static class PosterHangRules
    {
        /// <summary>/tg/ <c>PLACE_SPEED</c> (37 deciseconds).</summary>
        public const float HangSeconds = 3.7f;

        /// <summary>Wirecutters taking a poster down whole: close to the hang, where /tg/ <c>wirecutter_act</c> is instant.</summary>
        public const float TakeDownSeconds = 3f;

        /// <summary>A bare hand ripping a poster down (owner, 2027-01-02), where /tg/ <c>attack_hand</c> is instant.</summary>
        public const float RipSeconds = 3f;

        /// <summary>The rolled poster item's asset name.</summary>
        public const string ItemName = "Poster";

        /// <summary>
        /// The kind a rolled poster holds when nothing set one: the Lusty Xenomorph, which the shipped maps already place
        /// as <c>PosterVertical</c>.
        /// </summary>
        public const string DefaultKind = "PosterVertical";

        /// <summary>
        /// The face of the wall on <paramref name="wallCell"/> that a player on <paramref name="actorCell"/> works on: the
        /// one toward them, only when they stand on the cell straight in front of it. A wall mount's direction points out of
        /// the wall, toward that cell.
        /// </summary>
        public static bool TryFaceFor(Vector2Int wallCell, Vector2Int actorCell, out Direction face)
        {
            Vector2Int offset = actorCell - wallCell;
            face = Direction.North;
            if (offset == Vector2Int.up)
            {
                face = Direction.North;
                return true;
            }

            if (offset == Vector2Int.right)
            {
                face = Direction.East;
                return true;
            }

            if (offset == Vector2Int.down)
            {
                face = Direction.South;
                return true;
            }

            if (offset == Vector2Int.left)
            {
                face = Direction.West;
                return true;
            }

            return false;
        }

        /// <summary>The cell a player stands on to work the face <paramref name="face"/> of the wall on <paramref name="wallCell"/>.</summary>
        public static Vector2Int FrontCell(Vector2Int wallCell, Direction face) =>
            wallCell + TileHelper.CoordinateDifferenceInFrontFacingDirection(face);

        /// <summary>
        /// Whether a poster can go on this turf: a finished wall, plain, reinforced or dual-grid. A girder counts as a wall
        /// for the build check, and a window or a glass panel would be refused there anyway; both are named here so the
        /// player is told why.
        /// </summary>
        public static bool IsFinishedWall(TileObjectGenericType genericType, string wallName) =>
            genericType == TileObjectGenericType.Wall
            && !string.IsNullOrEmpty(wallName)
            && !wallName.Contains("Girder")
            && !wallName.Contains("Window")
            && !wallName.Contains("Grille");

        /// <summary>The rolled item's name: <paramref name="itemName"/> and the kind it holds, as /tg/'s "poster - name".</summary>
        public static string ItemTitle(string itemName, string kindName) =>
            string.IsNullOrEmpty(kindName) ? itemName : $"{itemName} - {kindName}";

        /// <summary>The action line the player is warned with when the hang is refused; null for <see cref="PosterRefusal.None"/>.</summary>
        public static string MessageKey(PosterRefusal refusal) => refusal switch
        {
            PosterRefusal.NotInLine => ActionMessageKeys.PosterNotInLine,
            PosterRefusal.NotAFinishedWall => ActionMessageKeys.PosterNotAWall,
            PosterRefusal.NoRoom => ActionMessageKeys.PosterNoRoom,
            _ => null,
        };
    }
}
