using System;
using System.Collections.Generic;
using SS3D.Data.AssetDatabases;
using UnityEngine;

namespace SS3D.Systems.Cargo.Bounties
{
    /// <summary>Whose work a bounty is (/tg/ <c>CIV_JOB_*</c>). The station's list takes from each in turn.</summary>
    public enum BountyList : byte
    {
        Assistant = 0,
        Engineering = 1,
        Drinks = 2,
        Chemistry = 3,
        Security = 4,
    }

    /// <summary>What a bounty counts.</summary>
    public enum BountyKind : byte
    {
        /// <summary>The goods it lists, by the piece.</summary>
        Goods = 0,

        /// <summary>A toolbox with every tool it lists in it; whatever else is in it stays here.</summary>
        StockedToolbox = 1,

        /// <summary>mL of one chemical, drawn from the ones it lists, in any container.</summary>
        Reagent = 2,

        /// <summary>Metres walked in one part of the station, with the ID card along.</summary>
        Patrol = 3,
    }

    /// <summary>One line of the bounty table (/tg/ <c>datum/bounty</c>). <see cref="Bounty"/> is one handed out.</summary>
    [Serializable]
    public sealed class BountyRow
    {
        [SerializeField]
        [Tooltip("Stable key, unique.")]
        private string _id;

        [SerializeField]
        private BountyList _list;

        [SerializeField]
        private BountyKind _kind;

        [SerializeField]
        [Tooltip("What it is called. {0} is the chemical or the area drawn.")]
        private string _name;

        [SerializeField]
        [TextArea]
        [Tooltip("What Central says it is for. {0} is the chemical or the area drawn, {1} the metres of a patrol.")]
        private string _description;

        [SerializeField]
        [Tooltip("Credits for all of it. A patrol pays this for every 100 metres.")]
        private int _reward;

        [SerializeField]
        [Tooltip("Up to this many steps are added to the reward, at random.")]
        private int _rewardSteps;

        [SerializeField]
        private int _rewardStep;

        [SerializeField]
        [Tooltip("How many pieces, or how many mL of a chemical.")]
        private int _count = 1;

        [SerializeField]
        [Tooltip("When more than the count: how many is drawn between the two.")]
        private int _countUpTo;

        [SerializeField]
        [Tooltip("How often it is drawn next to the others of its list.")]
        private int _weight = 1;

        [SerializeField]
        [Tooltip("Nobody can make or buy these goods: asked for only while the station has enough of them.")]
        private bool _foundOnly;

        [SerializeField]
        private List<ObjectAssetReference> _goods = new();

        [SerializeField]
        [Tooltip("Stocked toolbox only: the tools that have to be in it.")]
        private List<ObjectAssetReference> _tools = new();

        [SerializeField]
        [Tooltip("Chemicals only: the reagent ids it is drawn from.")]
        private List<string> _reagents = new();

        public string Id => _id;

        public BountyList List => _list;

        public BountyKind Kind => _kind;

        public string Name => _name;

        public string Description => _description;

        public int Reward => _reward;

        public int RewardSteps => _rewardSteps;

        public int RewardStep => _rewardStep;

        public int Count => _count;

        public int CountUpTo => _countUpTo;

        public int Weight => _weight;

        public bool FoundOnly => _foundOnly;

        public IReadOnlyList<ObjectAssetReference> Goods => _goods;

        public IReadOnlyList<ObjectAssetReference> Tools => _tools;

        public IReadOnlyList<string> Reagents => _reagents;

        public static BountyRow Create(string id, BountyList list, BountyKind kind, string name, string description, int reward,
            int count = 1, int countUpTo = 0, int weight = 1, int rewardSteps = 0, int rewardStep = 0,
            IEnumerable<ObjectAssetReference> goods = null, IEnumerable<ObjectAssetReference> tools = null,
            IEnumerable<string> reagents = null, bool foundOnly = false) => new()
        {
            _id = id,
            _list = list,
            _kind = kind,
            _name = name,
            _description = description,
            _reward = reward,
            _count = count,
            _countUpTo = countUpTo,
            _weight = weight,
            _rewardSteps = rewardSteps,
            _rewardStep = rewardStep,
            _foundOnly = foundOnly,
            _goods = goods != null ? new List<ObjectAssetReference>(goods) : new List<ObjectAssetReference>(),
            _tools = tools != null ? new List<ObjectAssetReference>(tools) : new List<ObjectAssetReference>(),
            _reagents = reagents != null ? new List<string>(reagents) : new List<string>(),
        };

        public bool Wants(string assetId) => _goods.Exists(good => good != null && good.Id == assetId);
    }

    /// <summary>
    /// What Central asks for and pays (cargo.md §7a), from /tg/'s bounties, and which job is offered which list. A balancing
    /// pass, so it lives on this asset.
    /// </summary>
    [CreateAssetMenu(menuName = "SS3D/Cargo/Bounty Catalog", fileName = "BountyCatalog")]
    public sealed class BountyCatalog : ScriptableObject
    {
        [SerializeField]
        private List<BountyRow> _rows = new();

        [SerializeField]
        [Tooltip("Whose list each job is offered. A job that isn't here is offered any.")]
        private List<JobList> _jobs = new();

        public IReadOnlyList<BountyRow> Rows => _rows;

        public static BountyCatalog Create(IEnumerable<BountyRow> rows, IEnumerable<(string Role, BountyList List)> jobs)
        {
            BountyCatalog catalog = CreateInstance<BountyCatalog>();
            catalog._rows = new List<BountyRow>(rows);
            foreach ((string role, BountyList list) in jobs)
            {
                catalog._jobs.Add(new JobList { Role = role, List = list });
            }

            return catalog;
        }

        /// <summary>The list <paramref name="job"/> is offered; null for any of them.</summary>
        public BountyList? ListOf(string job)
        {
            JobList found = _jobs.Find(entry => entry.Role == job);
            return found?.List;
        }

        /// <summary>Content problems, empty when the table is sound. EditMode tests run this on the shipped asset.</summary>
        public List<string> Validate()
        {
            List<string> problems = new();
            HashSet<string> ids = new();
            foreach (BountyRow row in _rows)
            {
                string where = string.IsNullOrEmpty(row?.Id) ? "a row" : row.Id;
                if (row == null || string.IsNullOrEmpty(row.Id) || string.IsNullOrEmpty(row.Name) || string.IsNullOrEmpty(row.Description))
                {
                    problems.Add(where + ": needs an id, a name and a description");
                    continue;
                }

                if (!ids.Add(row.Id))
                {
                    problems.Add(where + ": id used twice");
                }

                if (row.Reward <= 0 || row.Weight <= 0 || (row.Kind != BountyKind.Patrol && row.Count <= 0))
                {
                    problems.Add(where + ": needs a reward, a weight and a count");
                }

                bool wantsGoods = row.Kind is BountyKind.Goods or BountyKind.StockedToolbox;
                if ((wantsGoods && row.Goods.Count == 0) || (row.Kind == BountyKind.StockedToolbox && row.Tools.Count == 0)
                    || (row.Kind == BountyKind.Reagent && row.Reagents.Count == 0))
                {
                    problems.Add(where + ": lists nothing to send");
                }

                foreach (ObjectAssetReference good in row.Goods)
                {
                    if (good == null)
                    {
                        problems.Add(where + ": an empty good");
                    }
                }

                foreach (ObjectAssetReference tool in row.Tools)
                {
                    if (tool == null)
                    {
                        problems.Add(where + ": an empty tool");
                    }
                }
            }

            foreach (JobList job in _jobs)
            {
                if (!_rows.Exists(row => row != null && row.List == job.List))
                {
                    problems.Add($"{job.Role}: its list is empty");
                }
            }

            return problems;
        }

        [Serializable]
        private sealed class JobList
        {
            public string Role;
            public BountyList List;
        }
    }
}
