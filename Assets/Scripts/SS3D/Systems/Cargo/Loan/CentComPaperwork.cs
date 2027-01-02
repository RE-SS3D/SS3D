using System.Collections.Generic;
using SS3D.Core.Behaviours;
using SS3D.Systems.Paper;
using UnityEngine;

namespace SS3D.Systems.Cargo.Loan
{
    /// <summary>
    /// Server: another station's documents, each waiting for one head's stamp (/tg/ <c>obj/item/paperwork</c>). Sent back with it
    /// they pay, and without it they cost as much (<c>datum/export/paperwork</c>). <see cref="Shuttle.CargoShuttleSubSystem"/> has
    /// one a round.
    /// </summary>
    public sealed class CentComPaperwork
    {
        /// <summary>/tg/'s three crate values.</summary>
        public const int Worth = 600;

        private const int Left = 90;
        private const int Width = 820;

        /// <summary>The box to stamp in, in page units: a quick stamp lands there.</summary>
        private static readonly RectInt StampBox = new(500, 900, 410, 290);

        private static readonly Color32 Ink = new(34, 34, 40, 255);
        private static readonly Color32 Faint = new(120, 118, 112, 255);

        /// <summary>The documents, one for each head. <c>Flag</c> is the stamp's in <see cref="PaperSettings"/>.</summary>
        public static readonly (string Flag, string Head, string Subject, string Body)[] Documents =
        {
            ("quartermaster", "Quartermaster", "Shipping orders",
                "Forty-one order forms in no order at all. All are filled in properly. One asks for a second engine, urgently. "
                + "The reason was crossed out, and someone wrote beside it that they only want to see what two of them do."),
            ("head_of_security", "Head of Security", "Conduct complaint",
                "A lawyer on a neighboring station accuses its security department of misconduct, harassment and eating the "
                + "evidence. The department looked into the matter itself and found that it did nothing wrong."),
            ("head_of_personnel", "Head of Personnel", "Priority request",
                "A nearby station asks for coal, as much as there is, at the highest priority. Reason given: looking into other "
                + "ways to power the station. Nobody has asked what happened to the first way."),
            ("chief_medical_officer", "Chief Medical Officer", "Autopsy report",
                "Examination of an unknown alien creature found behind a bar. Page nine identifies it as the bartender's monkey, "
                + "altered by radiation in an incident that the authors call unrelated to the engine."),
            ("chief_engineer", "Chief Engineer", "Power output report",
                "Output was steady until the nineteenth minute, when it rose tenfold and the department lost its air. The authors "
                + "explain that the air was needed for cooling, and call the experiment a success."),
            ("research_director", "Research Director", "Ordnance test results",
                "A clean blast with excellent readings. The distances only add up if the charge went off in the engine room and "
                + "not at the test site. The readings are still good."),
            ("captain", "Captain", "Station status letter",
                "The captain of a nearby station reports that everything runs as it should. The letter says three times that the "
                + "engine is fine, and twice that nobody needs to come and look."),
        };

        /// <summary>The documents out there, and the stamp each needs.</summary>
        private readonly Dictionary<NetworkedCanvas, string> _open = new();

        /// <summary>What <paramref name="isStamped"/> or not makes of a document at CentCom, in credits.</summary>
        public static int PayFor(bool isStamped) => isStamped ? Worth : -Worth;

        /// <summary>The page of document <paramref name="index"/>.</summary>
        public static List<CanvasOp> Build(int index, byte font)
        {
            (string _, string head, string subject, string body) = Documents[index];
            RectInt box = StampBox;
            ushort x0 = (ushort)box.xMin;
            ushort x1 = (ushort)box.xMax;
            ushort y0 = (ushort)box.yMin;
            ushort y1 = (ushort)box.yMax;
            return new List<CanvasOp>
            {
                CanvasOp.TextBox(Left, 80, Width, 40, "CentCom Paperwork Division", font, Faint, 26),
                CanvasOp.TextBox(Left, 130, Width, 70, subject, font, Ink, 50),
                CanvasOp.StraightLine(Left, 220, Left + Width, 220, Ink, 3),
                CanvasOp.TextBox(Left, 250, Width, 40, "For the attention of: " + head, font, Ink, 28),
                CanvasOp.TextBox(Left, 340, Width, 480, body, font, Ink, 32),
                CanvasOp.TextBox(Left, 920, 370, 240, $"Needs the stamp of the {head}. Then return it on the supply shuttle.", font, Ink, 26),
                CanvasOp.StraightLine(x0, y0, x1, y0, Ink, 3),
                CanvasOp.StraightLine(x1, y0, x1, y1, Ink, 3),
                CanvasOp.StraightLine(x1, y1, x0, y1, Ink, 3),
                CanvasOp.StraightLine(x0, y1, x0, y0, Ink, 3),
                CanvasOp.TextBox((ushort)(x0 + 14), (ushort)(y0 + 10), (ushort)(box.width - 28), 34, "STAMP HERE", font, Faint, 22),
            };
        }

        /// <summary>Server: prints document <paramref name="index"/> on a blank sheet.</summary>
        public void ServerPrint(NetworkedCanvas sheet, int index)
        {
            if (PeerGuard.RefuseOnClient(this)) return;
            sheet.ServerPrint(0, Build(index, PaperSettings.Get().PrintFont));
            sheet.ServerSetStampArea(StampBox);
            sheet.ServerSetTitle($"Paperwork for the {Documents[index].Head}");
            _open[sheet] = Documents[index].Flag;
        }

        /// <summary>Server: settles the documents among <paramref name="goods"/> and in them, with a line for each in CentCom's message.</summary>
        public void ServerSettle(IReadOnlyList<GameObject> goods, CargoLedger ledger, int roundSeconds, List<string> lines)
        {
            if (PeerGuard.RefuseOnClient(this)) return;
            List<NetworkedCanvas> back = new();
            foreach (GameObject thing in goods)
            {
                ExportSale.FindPages(thing, _open.ContainsKey, back);
            }

            foreach (NetworkedCanvas page in back)
            {
                bool isStamped = page.HasFlag(_open[page]);
                _open.Remove(page);
                int pay = ledger.PostCentCom(roundSeconds, isStamped ? "Paperwork processed for CentCom" : "Paperwork returned without its stamp", PayFor(isStamped));
                lines.Add(isStamped ? $"+{pay} credits: Received processed paperwork." : $"{pay} credits: Received paperwork without the right stamp.");
            }
        }

        public void Reset() => _open.Clear();
    }
}
