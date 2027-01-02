using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Systems.Paper;
using UnityEngine;

namespace SS3D.Systems.Cargo.Mail
{
    /// <summary>The mail left over once everybody has some: for nobody, so anybody opens it (/tg/ <c>junk_mail</c>).</summary>
    public static class JunkMail
    {
        private const int Left = 90;
        private const int Width = 820;

        private static readonly Color32 Ink = new(34, 34, 40, 255);

        private static readonly string[] Letters =
        {
            "We have been trying to reach you about your cargo shuttle's extended warranty. This is a final courtesy letter before we close out your file.",
            "COUPON: 30% off your next ship. Offer valid only for ships already flying into the sun.",
            "Our records show you owe 4500 credits. Please reply with your account number, your PIN and a recent photo of your ID card, and we will sort it out together.",
            "Dear valued customer, your parcel is delayed. Local authorities believe it has been eaten. We thank you for your patience.",
            "I am the former Head of Security of your very own station, wrongly accused and in need of bail. Send 2000 credits today and I will restore order by the weekend.",
            "CONGRATULATIONS! You are our one millionth reader and have won an asteroid. Collection in person only. Bring air.",
            "Earn up to 200 credits an hour from your own locker! No experience, no questions, no refunds. Send 1 credit for details.",
            "The janitors know. They have always known. Look under the third floor tile from the left and burn this letter.",
            "You have not renewed your subscription to Honk Weekly. We are not angry. We are on our way.",
            "Is your supermatter lonely? Studies paid for by us show nine in ten engineers are talking to it wrong. Order our tape today.",
            "FREE MINING EQUIPMENT! Simply buy one asteroid at full price. Terms and conditions apply and have been buried for safety.",
            "This is a chain letter. Copy it ten times and post it, or the next airlock you meet will not like you.",
        };

        private static readonly string[] Feelings = { "trapped", "watched", "underpaid", "lost", "replaceable" };

        /// <summary>What it says on the outside, and on the sheet in it; a null sheet is a heap of ash instead.</summary>
        /// <param name="kind">"mail" or "envelope".</param>
        /// <param name="roll">A number from 0 up to but not including the one it is given.</param>
        public static (string Title, string Letter) Write(string kind, Func<int, int> roll)
        {
            // /tg/: one in four is something odder.
            if (roll(4) != 0)
            {
                return ($"important {kind}", Letters[roll(Letters.Length)]);
            }

            return roll(2) == 0
                ? ($"{kind} with INCREDIBLY IMPORTANT ARTIFACT- DELIVER TO SCIENCE DIVISION. HANDLE WITH CARE.", null)
                : ($"{kind} for those feeling {Feelings[roll(Feelings.Length)]} working at Nanotrasen",
                    string.Concat(Enumerable.Range(0, 5).Select(_ => roll(10))));
        }

        /// <summary>The sheet, as canvas edits on a page.</summary>
        public static List<CanvasOp> Print(string letter, byte font) => new()
        {
            CanvasOp.TextBox(Left, 120, Width, 60, "IMPORTANT DOCUMENT", font, Ink, 44),
            CanvasOp.StraightLine(Left, 200, Left + Width, 200, Ink, 3),
            CanvasOp.TextBox(Left, 240, Width, 800, letter, font, Ink, 34),
        };
    }
}
