using System.Collections;
using System.Collections.Generic;
using FishNet;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.AssetDatabases;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Logging;
using SS3D.Systems.Audio;
using SS3D.Systems.Examine;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// What a generator burns and how hard it runs (/tg/ <c>port_gen/pacman</c>, electricity.md §2; numbers in
    /// <see cref="GeneratorRules"/>). The sheets are a real stack in a hidden, unsaved bay, so taking the machine apart or
    /// blowing it up lets go of them as of any machine's contents. The part of a sheet already burning and the heat are
    /// the server's.
    /// </summary>
    public partial class FuelPowerGenerator : IInteractionTarget, IFrameBuiltMachine, IEmaggable, IExamineContentProvider
    {
        [SerializeField, Tooltip("The hidden container its fuel sheets sit in.")]
        private AttachedContainer _fuelBay;

        [SerializeField, Tooltip("The sheet it burns.")]
        private ObjectAssetReference _fuel;

        private readonly SyncVar<GeneratorFuelState> _fuelState = new(GeneratorFuelState.Fine);
        private readonly SyncVar<byte> _level = new(GeneratorRules.MinLevel);
        private readonly SyncVar<bool> _limiterOff = new();
        private readonly SyncVar<bool> _overheating = new();

        private IInteraction[] _fuelInteractions;
        private ElectricitySubSystem _ticking;
        private int _startSheets = GeneratorRules.MappedSheets;
        private bool _packed;
        private float _burning;
        private int _heat;
        private float _heatStep;

        public int PowerLevel => _level.Value;

        public bool LimiterOff => _limiterOff.Value;

        public bool IsRunning => _enabled.Value;

        public GeneratorFuelState FuelState => _fuelState.Value;

        /// <summary>Whole sheets in the bay, not counting the one it is burning.</summary>
        public int Sheets => FuelStack != null ? FuelStack.StackCount
            : _packed || IsClientOnlyInitialized ? 0
            : _startSheets;

        /// <summary>Server only: 0 when cold; past <see cref="GeneratorRules.BlowUpHeat"/> it blows up.</summary>
        public int Heat => _heat;

        /// <summary>Server only.</summary>
        public float SecondsLeft => GeneratorRules.SecondsLeft(Sheets, _burning, PowerLevel);

        /// <summary>One level's output (kW).</summary>
        public float LevelPowerKw => _powerProduction;

        public bool Emagged => _limiterOff.Value;

        /// <summary>Hot enough for a bystander to notice.</summary>
        public bool Overheating => _overheating.Value;

        private bool HasFuel => Sheets > 0 || _burning > 0f;

        private Item FuelStack
        {
            get
            {
                if (_fuelBay == null)
                {
                    return null;
                }

                foreach (Item item in _fuelBay.Items)
                {
                    if (item != null)
                    {
                        return item;
                    }
                }

                return null;
            }
        }

        public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            _fuelInteractions ??= new IInteraction[] { new LoadGeneratorFuelInteraction(this) };

        /// <summary>Whether <paramref name="item"/> is its fuel and some of it fits.</summary>
        public bool TakesFuel(Item item) =>
            item != null && item.Asset != null && _fuel != null && item.Asset.Equals(_fuel) && item.StackCount > 0
            && GeneratorRules.SheetsTaken(Sheets, item.StackCount) > 0;

        /// <summary>Server: loads as much of the held stack as fits. Returns how many sheets went in.</summary>
        public int ServerLoadFuel(Item item)
        {
            if (this.RefuseOnClient()) return 0;
            if (!_packed || !TakesFuel(item))
            {
                return 0;
            }

            int taken = GeneratorRules.SheetsTaken(Sheets, item.StackCount);
            ServerSetSheets(Sheets + taken);
            item.TryConsume(taken);
            Play(AudioTrackIds.Panel);
            return taken;
        }

        /// <summary>
        /// Server: hands over the stack in the bay, still in it, for the caller to put down (/tg/ <c>eject</c>). Null while it
        /// runs or with nothing in it. The sheet already burning stays.
        /// </summary>
        public Item ServerFuelToEject()
        {
            if (this.RefuseOnClient()) return null;
            return IsRunning ? null : FuelStack;
        }

        /// <summary>Server: the ejected stack has left the bay.</summary>
        public void ServerFuelTaken()
        {
            if (this.RefuseOnClient()) return;
            RefreshFuelState();
        }

        /// <summary>Server: its output, one to four times the base; five without the limiter.</summary>
        public void ServerSetLevel(int level)
        {
            if (this.RefuseOnClient()) return;
            _level.Value = (byte)GeneratorRules.ClampLevel(level, _limiterOff.Value);
        }

        /// <summary>Server: takes the limiter out or puts it back; back in, overdrive drops to the highest safe level.</summary>
        /// <param name="ckey">Who did it, for the server log.</param>
        public void ServerSetLimiterOff(bool off, string ckey = null)
        {
            if (this.RefuseOnClient()) return;
            if (_limiterOff.Value == off)
            {
                return;
            }

            _limiterOff.Value = off;
            Log.Information(this, "Generator at {position}: power limiter {state} by {ckey}", Logs.ServerOnly, transform.position,
                off ? "taken out" : "refitted", ckey ?? "no player");
            ServerSetLevel(PowerLevel);
            Play(AudioTrackIds.Panel);
        }

        public bool ServerEmag()
        {
            if (this.RefuseOnClient()) return false;
            if (_limiterOff.Value)
            {
                return false;
            }

            ServerSetLimiterOff(true);
            return true;
        }

        /// <summary>Server: switches it on or off through the machine's own switch, so its sound and lights follow.</summary>
        public bool ServerSetRunning(bool on)
        {
            if (this.RefuseOnClient()) return false;
            if (on && !MayTurnOn)
            {
                return false;
            }

            SetOn(on);
            return true;
        }

        /// <summary>Server: one built from a frame starts empty, or taking it apart and rebuilding it would make fuel.</summary>
        public void ServerBuiltFromFrame(List<Item> frameParts)
        {
            _startSheets = 0;
            ServerPack();
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            sections.Add(new ExamineSection(ExamineText.GetAmount(ExamineDeviceKeys.GeneratorFuel, ExamineDeviceKeys.GeneratorFuelFallback, Sheets <= 0, Sheets)));
            sections.Add(new ExamineSection(IsRunning
                ? ExamineText.Get(ExamineDeviceKeys.GeneratorRunning, ExamineDeviceKeys.GeneratorRunningFallback, RatedPowerKw.ToString("0"))
                : ExamineText.Get(ExamineDeviceKeys.GeneratorOff, ExamineDeviceKeys.GeneratorOffFallback)));
            if (Overheating)
                sections.Add(new ExamineSection(ExamineText.Get(ExamineDeviceKeys.GeneratorHot, ExamineDeviceKeys.GeneratorHotFallback)));
        }

        private void StartFuel()
        {
            RefreshFuelState();
            StartCoroutine(PackNextFrame());
            if (SubSystems.TryGet(out ElectricitySubSystem electricity))
            {
                _ticking = electricity;
                _ticking.OnTick += HandleFuelTick;
            }
        }

        private void StopFuel()
        {
            if (_ticking != null)
            {
                _ticking.OnTick -= HandleFuelTick;
                _ticking = null;
            }

            // One that leaves its floor takes its fuel; taken apart or destroyed, it has already let go of it.
            if (InstanceFinder.IsServerStarted && _fuelBay != null)
            {
                ItemLifecycle.ServerDeleteContents(_fuelBay.gameObject);
            }
        }

        private IEnumerator PackNextFrame()
        {
            // A frame later, once the bay is spawned too, its map setup is in and a frame that built it has said so.
            yield return null;
            ServerPack();
        }

        private void ServerPack()
        {
            if (_packed)
            {
                return;
            }

            _packed = true;
            ServerSetSheets(_startSheets);
        }

        private void ServerSetSheets(int sheets)
        {
            sheets = Mathf.Clamp(sheets, 0, GeneratorRules.MaxSheets);
            if (!_packed)
            {
                _startSheets = sheets;
                RefreshFuelState();
                return;
            }

            Item stack = FuelStack;
            if (sheets == 0)
            {
                if (stack != null)
                {
                    ItemLifecycle.ServerDelete(stack);
                }
            }
            else
            {
                if (stack == null && _fuelBay != null && _fuel != null && SubSystems.TryGet(out ItemSubSystem items))
                {
                    stack = items.SpawnItemInContainer(_fuel.Id, _fuelBay);
                }

                if (stack != null)
                {
                    stack.SetStackCount(sheets);
                }
            }

            RefreshFuelState();
        }

        private void RefreshFuelState() => _fuelState.Value = GeneratorRules.FuelState(Sheets, _burning);

        private void HandleFuelTick()
        {
            if (!IsServerInitialized || !_packed)
            {
                return;
            }

            float seconds = _ticking.TickSeconds;
            if (IsRunning)
            {
                Burn(seconds);
            }

            _heatStep += seconds;
            if (_heatStep < GeneratorRules.HeatStepSeconds)
            {
                return;
            }

            _heatStep = 0f;
            _heat = GeneratorRules.NextHeat(_heat, IsRunning, PowerLevel, Random.value);
            _overheating.Value = GeneratorRules.Overheating(_heat);
            if (GeneratorRules.BlowsUp(_heat))
            {
                BlowUp();
            }
        }

        private void Burn(float seconds)
        {
            _burning -= GeneratorRules.SheetsBurnt(PowerLevel, seconds);
            if (_burning > 0f)
            {
                return;
            }

            if (Sheets > 0)
            {
                _burning += 1f;
                ServerSetSheets(Sheets - 1);
                return;
            }

            _burning = 0f;
            RefreshFuelState();
            SetOn(false);
        }

        /// <summary>/tg/ <c>overheat</c>: the blast, and nothing left of the generator or its fuel.</summary>
        private void BlowUp()
        {
            Log.Warning(this, "Generator at {position} overheated and blew up", Logs.Generic, transform.position);
            Vector3 position = transform.position;
            ServerSetSheets(0);
            if (!SubSystems.TryGet(out TileSubSystem tiles) || tiles.CurrentMap == null || tiles.QueryService == null
                || !SubSystems.TryGet(out StructuralDamageSubSystem structural))
            {
                SetOn(false);
                return;
            }

            TileCoord coord = tiles.QueryService.WorldToTile(position, tiles.CurrentMap.MapId);
            if (TryGetComponent(out PlacedTileObject placed))
            {
                // It goes before its blast, so it doesn't shield its own tile.
                tiles.CurrentMap.ClearTileObject(position, placed.Layer, placed.Direction);
            }

            structural.ResolveBlast(coord, GeneratorRules.BlastYield, GeneratorRules.BlastFalloff);
        }

        private void Play(string clipId)
        {
            if (NetworkObject != null && NetworkObject.IsSpawned && SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(AudioType.Sfx, clipId, transform.position, NetworkObject, false, 0.7f, 1f, 1f, 6f);
            }
        }
    }
}
