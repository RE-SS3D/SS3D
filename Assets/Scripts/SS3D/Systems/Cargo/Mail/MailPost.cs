using System.Collections.Generic;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Cargo.Mail
{
    /// <summary>Server: writes the mail that comes in the mail crate (/tg/ <c>closet/crate/mail/populate</c>).</summary>
    public static class MailPost
    {
        private const float LetterShare = 0.7f;

        /// <summary>
        /// Puts one more piece in <paramref name="crate"/>, for one of <paramref name="left"/>, who is then off the list; junk
        /// once everybody has some. Null when the crate is full.
        /// </summary>
        public static MailPiece ServerPost(AttachedContainer crate, List<MailAddressee> left)
        {
            if (!SubSystems.TryGet(out ItemSubSystem items))
            {
                return null;
            }

            Item item = items.SpawnItemInContainer(Random.value < LetterShare ? Items.MailLetter : Items.MailEnvelope, crate);
            if (item == null || !item.TryGetComponent(out MailPiece piece))
            {
                return null;
            }

            if (left.Count == 0)
            {
                piece.ServerMakeJunk();
                return piece;
            }

            int at = Random.Range(0, left.Count);
            piece.ServerAddress(left[at]);
            left.RemoveAt(at);
            return piece;
        }
    }
}
