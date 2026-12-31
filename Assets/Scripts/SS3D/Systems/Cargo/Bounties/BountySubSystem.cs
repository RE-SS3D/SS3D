using System;
using System.Collections.Generic;
using System.Linq;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Area;
using SS3D.Systems.Comms;
using SS3D.Systems.Economy;
using SS3D.Systems.Examine;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Items.Generic;
using SS3D.Systems.PlayerControl;
using SS3D.Systems.Rounds;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Cargo.Bounties
{
    /// <summary>
    /// The round's bounties (cargo.md §7a): keeps the <see cref="BountyBoard"/>, watches patrols walk, fills the station's list
    /// one at a time, makes the cubes, and lets an ID card say which bounty its account is on. A bounty belongs to the account, so
    /// any card of the same person shows it. Lives on the <c>NetworkSystemsHub</c> (BountySetup).
    /// </summary>
    public sealed class BountySubSystem : NetworkSubSystem, IExamineContentProvider
    {
        private const string SupplyChannel = "Supply";
        private const string Sender = "Automated Announcement System";

        /// <summary>/tg/: the station's list comes in one every 0.8 seconds.</summary>
        private const float ListSeconds = 0.8f;

        /// <summary>Often enough that nobody runs past a tile.</summary>
        private const float PatrolSeconds = 0.15f;

        /// <summary>A card's words on a patrol are brought up to date every so many metres.</summary>
        private const int MetresShown = 5;

        // The parts of a station /tg/ sends patrols to: commons, hallways, maintenance, checkpoints and the service rooms.
        private static readonly string[] PatrolTags = { "Hallways", "Maintenance", "Service", "Security" };

        [SerializeField]
        private BountyCatalog _catalog;

        [SerializeField]
        [Tooltip("The bounty cube.")]
        private ObjectAssetReference _cube;

        // By crew record: what the card says of the bounty.
        private readonly SyncDictionary<uint, string> _onCards = new();

        private readonly HashSet<BountyList> _drawn = new();
        private BountyBoard _board;
        private List<PatrolArea> _patrols;
        private int _round;
        private int _drawing;
        private float _nextDraw;
        private float _nextStep;

        /// <summary>Server: this round's bounties.</summary>
        public BountyBoard Board
        {
            get
            {
                int round = SubSystems.TryGet(out RoundSubSystem rounds) ? rounds.RoundId : 0;
                if (_board == null || round != _round)
                {
                    _round = round;
                    _board = new BountyBoard(_catalog, new System.Random(), FindReagent, Patrols, IsAboard);
                    _patrols = null;
                    _drawing = 0;
                    _onCards.Clear();
                }

                return _board;
            }
        }

        /// <summary>The station's list is still coming in.</summary>
        public bool IsDrawing => _drawing > 0;

        /// <summary>Server: says <paramref name="text"/> on Cargo's radio.</summary>
        public static void ServerRadio(string text) => SubSystems.GetOrNull<CommsSubSystem>()?.SendDeviceRadio(SupplyChannel, Sender, text);

        /// <summary>Server: <paramref name="holder"/>'s ID card tells whoever carries it (/tg/ <c>bank_card_talk</c>).</summary>
        public static void ServerTell(uint holder, string text)
        {
            if (holder != 0)
            {
                SubSystems.GetOrNull<EconomySubSystem>()?.ServerTellCarriers(new CrewRecordId(holder), text);
            }
        }

        /// <summary>What the room at <paramref name="at"/> is called.</summary>
        public static string PlaceName(Vector3 at) =>
            SubSystems.TryGet(out AreaSubSystem areas) && areas.TryGetAreaForWorldPosition(at, out AreaRecord area)
            && !string.IsNullOrEmpty(area.DisplayName) ? area.DisplayName : "space";

        public override void OnStartNetwork()
        {
            base.OnStartNetwork();
            ExamineContentResolver.AddEverywhere(this);
        }

        public override void OnStopNetwork()
        {
            ExamineContentResolver.RemoveEverywhere(this);
            base.OnStopNetwork();
        }

        /// <summary>Server: starts the station's list, longer with more people aboard. Nothing when it was started before.</summary>
        public void ServerStartList()
        {
            if (this.RefuseOnClient()) return;
            if (Board.Station.Count == 0 && Board.Served == 0 && !IsDrawing)
            {
                _drawn.Clear();
                _drawing = BountyBoard.FirstLength(SubSystems.TryGet(out PlayerSubSystem players) ? players.OnlinePlayers.Count() : 0);
                _nextDraw = 0f;
            }
        }

        /// <summary>Server: what <paramref name="holder"/>'s card says of their bounty changed.</summary>
        public void ServerShowOnCard(uint holder)
        {
            if (this.RefuseOnClient()) return;
            Bounty bounty = Board.CurrentOf(holder);
            if (bounty == null)
            {
                _onCards.Remove(holder);
                return;
            }

            _onCards[holder] = string.Join("\n", bounty.Description, "Quantity: " + bounty.Quantity, $"Reward: {bounty.Payout} cr");
        }

        /// <summary>Server: puts down the cube of a finished bounty, in the name of the card that claims it.</summary>
        public void ServerMakeCube(Bounty bounty, IDCard card, Vector3 at, float yaw)
        {
            if (this.RefuseOnClient()) return;
            if (_cube == null || !SubSystems.TryGet(out ItemSubSystem items))
            {
                return;
            }

            Item made = items.SpawnItemAtRest(_cube.Id, at, yaw);
            if (made != null && made.TryGetComponent(out BountyCube cube))
            {
                cube.ServerFill(bounty, card.OwnerName, card.RoleName);
            }
        }

        void IExamineContentProvider.AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (examinable is Component part && part.TryGetComponent(out IDCard card)
                && _onCards.TryGetValue(card.BoundRecordId.Value, out string bounty))
            {
                sections.Add(new ExamineSection(ExamineText.Get(ExamineCargoKeys.CardBounty, ExamineCargoKeys.CardBountyFallback), ExamineBand.Close));
                foreach (string line in bounty.Split('\n'))
                {
                    sections.Add(new ExamineSection(line, ExamineBand.Close));
                }
            }
        }

        [ReagentIdBoundary("the bounty table's authored chemicals, resolved as a bounty is drawn")]
        private static (ushort Index, string Name) FindReagent(string id)
        {
            ReagentRegistry registry = SubstancesSubSystem.CurrentRegistry;
            return registry != null && registry.TryGetIndex(id, out ushort index)
                ? (index, registry.Get(index).DisplayName) : (ReagentRegistry.None, null);
        }

        private void Update()
        {
            if (!IsServerInitialized || _board == null)
            {
                return;
            }

            if (IsDrawing && Time.time >= _nextDraw)
            {
                _nextDraw = Time.time + ListSeconds;
                _drawing = Board.TryAddToStation(_drawn, mayBePriority: true) ? _drawing - 1 : 0;
            }

            if (Time.time >= _nextStep)
            {
                _nextStep = Time.time + PatrolSeconds;
                ServerWalkPatrols();
            }
        }

        private void ServerWalkPatrols()
        {
            foreach (KeyValuePair<uint, Bounty> working in Board.Working)
            {
                PatrolWalk walk = working.Value.Patrol;
                if (walk == null || working.Value.IsDone || !TryFindCard(working.Key, out Vector3 at))
                {
                    continue;
                }

                bool inArea = SubSystems.TryGet(out AreaSubSystem areas) && areas.TryGetAreaForWorldPosition(at, out AreaRecord area)
                    && area.Id.Value == walk.Area;
                int before = walk.Walked;
                string says = walk.Step(new Vector2Int(Mathf.RoundToInt(at.x), Mathf.RoundToInt(at.z)), inArea);
                if (says != null)
                {
                    ServerTell(working.Key, says);
                }

                if (walk.Walked != before && (says != null || walk.Walked % MetresShown == 0))
                {
                    ServerShowOnCard(working.Key);
                }
            }
        }

        /// <summary>Where <paramref name="holder"/>'s card is: with whoever carries it, or where it lies.</summary>
        private static bool TryFindCard(uint holder, out Vector3 at)
        {
            at = default;
            if (!SubSystems.TryGet(out IdAccessSubSystem ids))
            {
                return false;
            }

            bool found = false;
            foreach (IDCard card in ids.CardsBoundTo(new CrewRecordId(holder)))
            {
                if (card == null)
                {
                    continue;
                }

                if (EconomySubSystem.TryFindCarrier(card, out HumanInventory carrier))
                {
                    at = carrier.transform.position;
                    return true;
                }

                at = card.transform.position;
                found = true;
            }

            return found;
        }

        /// <summary>Whether as many of a row's goods are in the round as it asks for.</summary>
        private bool IsAboard(BountyRow row)
        {
            int left = Math.Max(row.Count, row.CountUpTo);
            foreach (NetworkObject thing in ServerManager.Objects.Spawned.Values)
            {
                if (thing != null && row.Wants(ExportAppraiser.AssetIdOf(thing.gameObject)) && --left <= 0)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The parts of the station worth a patrol, counted once a round.</summary>
        private IReadOnlyList<PatrolArea> Patrols()
        {
            if (_patrols != null)
            {
                return _patrols;
            }

            _patrols = new List<PatrolArea>();
            if (!SubSystems.TryGet(out AreaSubSystem areas) || !SubSystems.TryGet(out TileSubSystem tiles) || tiles.QueryService == null
                || !tiles.Maps.TryGet(TileMapRegistry.StationId, out TileMap station))
            {
                return _patrols;
            }

            Dictionary<ushort, int> floors = AreaBoundaryEvaluator.CountWalkable(station, tiles.QueryService);
            foreach (AreaRecord area in areas.GetAllAreas())
            {
                if (Array.IndexOf(PatrolTags, area.ParentTag) >= 0 && floors.TryGetValue(area.Id.Value, out int floor))
                {
                    _patrols.Add(new PatrolArea(area.Id.Value, area.DisplayName, floor));
                }
            }

            return _patrols;
        }
    }
}
