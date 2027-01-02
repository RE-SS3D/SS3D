using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Cargo
{
    /// <summary>One kind of thing sold: how many and for how much, and what the barcodes on it pay to the crew.</summary>
    public sealed class ExportLine
    {
        public ExportRow Row;
        public int Amount;

        /// <summary>What Central pays, before anybody's cut.</summary>
        public int Credits;

        /// <summary>How much of it goes to the crew who tagged it.</summary>
        public int Cuts;
    }

    /// <summary>What a sale pays, or would (/tg/ <c>datum/export_report</c>).</summary>
    public sealed class ExportReport
    {
        private readonly List<ExportLine> _lines = new();
        private readonly List<GameObject> _sold = new();
        private readonly HashSet<GameObject> _seen = new();
        private readonly Dictionary<uint, int> _cuts = new();

        public IReadOnlyList<ExportLine> Lines => _lines;

        /// <summary>The objects a price was paid for, what is inside a thing before the thing itself.</summary>
        public IReadOnlyList<GameObject> Sold => _sold;

        /// <summary>Credits by the crew record they go to.</summary>
        public IReadOnlyDictionary<uint, int> Cuts => _cuts;

        /// <summary>Everything Central pays, the crew's cuts included.</summary>
        public int Total { get; private set; }

        /// <summary>True once anything was found inside what was looked at.</summary>
        public bool HadContents { get; internal set; }

        /// <summary>False when <paramref name="thing"/> was already looked at.</summary>
        internal bool Visit(GameObject thing) => _seen.Add(thing);

        internal void Add(GameObject thing, ExportRow row, int amount, int credits, uint payee, int cut)
        {
            ExportLine line = _lines.Find(known => known.Row == row);
            if (line == null)
            {
                line = new ExportLine { Row = row };
                _lines.Add(line);
            }

            line.Amount += amount;
            line.Credits += credits;
            Total += credits;
            _sold.Add(thing);
            AddCut(row, payee, cut);
        }

        /// <summary>Pays <paramref name="cut"/> of what <paramref name="row"/> came to on to <paramref name="payee"/>.</summary>
        internal void AddCut(ExportRow row, uint payee, int cut)
        {
            if (payee != 0 && cut > 0)
            {
                _lines.Find(known => known.Row == row).Cuts += cut;
                _cuts[payee] = _cuts.GetValueOrDefault(payee) + cut;
            }
        }
    }
}
