using System.Collections;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Logging;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Paper
{
    /// <summary>
    /// Sheets of paper kept in order, top last: a paper bundle (two written sheets put together) or a paper bin
    /// (a tray of blank sheets), or what a clipboard holds (<see cref="Clipboard"/>). The sheets are real items in a hidden <see cref="AttachedContainer"/>, so every
    /// page keeps its writing. Take the top sheet, add a flat sheet on top, or write on the top sheet where it lies.
    /// A bundle shows its top page and falls back to a single sheet when only one is left; a bin starts full and
    /// can be emptied.
    /// </summary>
    [RequireComponent(typeof(AttachedContainer))]
    public sealed class PaperStack : InteractionTargetNetworkBehaviour, IThrowFlightModifier, IExamineContentProvider, IUseTarget, IInventoryUseTarget
    {
        [Tooltip("A bundle turns back into a single sheet when one is left; a bin stays a bin, even empty.")]
        [SerializeField]
        private bool _isBundle = true;

        [Tooltip("A clipboard: it starts and stays as a bin does, but is carried about like a bundle.")]
        [SerializeField]
        private bool _isClipboard;

        [SerializeField]
        private int _startingSheets;

        [Tooltip("The blank sheet a bin starts with.")]
        [SerializeField]
        private GameObject _sheetPrefab;

        [SerializeField]
        private int _maxSheets = 30;

        [Tooltip("Shows the top sheet's front.")]
        [SerializeField]
        private PaperSurface _topSurface;

        [Tooltip("The pile under the top sheet; its height follows the sheet count.")]
        [SerializeField]
        private Transform _pile;

        [SerializeField]
        private float _pileBase;

        [SerializeField]
        private float _sheetThickness = 0.0012f;

        private AttachedContainer _container;
        private int _shownCount = -1;
        private Item _shownTop;

        public bool IsBundle => _isBundle;

        public int Count => Container.ItemCount;

        public bool IsFull => Count >= _maxSheets;

        public AttachedContainer Container => _container != null ? _container : _container = GetComponent<AttachedContainer>();

        /// <summary>The top sheet, if any.</summary>
        public Paper Top
        {
            get
            {
                Item top = TopItem;
                return top != null ? top.GetComponent<Paper>() : null;
            }
        }

        private Item TopItem
        {
            get
            {
                Item top = null;
                foreach (Item item in Container.Items)
                {
                    top = item;
                }

                return top;
            }
        }

        // A bundle is a handful of flat sheets: it doesn't throw much better than one.
        public float RangeMultiplier => 0.3f;

        public float FlightTimeMultiplier => 1f;

        public float GravityScale => 1f;

#if UNITY_EDITOR
        /// <summary>Editor recipes.</summary>
        public void EditorSet(bool isBundle, int startingSheets, GameObject sheetPrefab, int maxSheets, PaperSurface topSurface, Transform pile, float pileBase)
        {
            _sheetPrefab = sheetPrefab;
            _isBundle = isBundle;
            _startingSheets = startingSheets;
            _maxSheets = maxSheets;
            _topSurface = topSurface;
            _pile = pile;
            _pileBase = pileBase;
        }
#endif

        public override void OnStartServer()
        {
            base.OnStartServer();
            if (_startingSheets > 0 && _sheetPrefab != null)
            {
                StartCoroutine(FillWithBlankSheets());
            }
        }

        private IEnumerator FillWithBlankSheets()
        {
            // A bin's contents aren't saved with the map (its container's save-contents switch is off), so it fills
            // itself each time it's spawned.
            yield return null;
            if (!SubSystems.TryGet(out ItemSubSystem items))
            {
                yield break;
            }

            int spawned = 0;
            for (int i = Count; i < _startingSheets; i++)
            {
                if (items.SpawnItemInContainer(_sheetPrefab, Container, logSpawn: false) != null)
                {
                    spawned++;
                }
            }

            Log.Information(this, "{stack} filled with {sheets} blank sheets", Logs.ServerOnly, name, spawned);
        }

        private void Update()
        {
            int count = Count;
            Item top = TopItem;
            if (count == _shownCount && top == _shownTop)
            {
                return;
            }

            _shownCount = count;
            _shownTop = top;
            float height = Mathf.Max(1, count) * _sheetThickness;
            if (_pile != null)
            {
                _pile.gameObject.SetActive(count > 0);
                Vector3 scale = _pile.localScale;
                _pile.localScale = new Vector3(scale.x, height, scale.z);
                Vector3 position = _pile.localPosition;
                _pile.localPosition = new Vector3(position.x, _pileBase + (height * 0.5f), position.z);
            }

            if (_topSurface != null)
            {
                _topSurface.gameObject.SetActive(count > 0);
                Vector3 position = _topSurface.transform.localPosition;
                _topSurface.transform.localPosition = new Vector3(position.x, _pileBase + height + 0.0005f, position.z);
                _topSurface.SetSource(top != null && top.TryGetComponent(out NetworkedCanvas canvas) ? canvas : null);
            }
        }

        // ---------------------------------------------------------------- server

        /// <summary>Whether <paramref name="item"/> is a flat sheet that can go on top.</summary>
        public bool CanAdd(Item item) =>
            item != null && !IsFull && item.GetComponent<Item>() != GetComponent<Item>()
            && item.TryGetComponent(out Paper _) && (!item.TryGetComponent(out PaperForm form) || form.IsFlat)
            && !item.TryGetComponent(out PaperStack _);

        /// <summary>Server: puts a flat sheet on top.</summary>
        public bool TryAdd(Item sheet)
        {
            if (this.RefuseOnClient()) return false;
            if (!CanAdd(sheet))
            {
                return false;
            }

            sheet.GiveOwnership(null);
            if (sheet.Container != null)
            {
                sheet.Container.RemoveItem(sheet);
            }

            return Container.AddItem(sheet);
        }

        /// <summary>Server: the bottom sheet comes to the top, so turning it again and again goes through them all.</summary>
        public void Turn()
        {
            if (this.RefuseOnClient()) return;
            if (Count < 2)
            {
                return;
            }

            Item bottom = null;
            foreach (Item item in Container.Items)
            {
                bottom = item;
                break;
            }

            Container.RemoveItem(bottom);
            Container.AddItem(bottom);
        }

        /// <summary>Server: the top sheet into <paramref name="hand"/>. A bundle left with one sheet becomes that sheet.</summary>
        public void TakeTop(Hand hand)
        {
            if (this.RefuseOnClient()) return;
            Item top = TopItem;
            if (top == null || hand == null || !hand.IsEmpty())
            {
                return;
            }

            Container.RemoveItem(top);
            hand.Pickup(top);
            if (_isBundle && Count <= 1)
            {
                Dissolve();
            }
        }

        /// <summary>Server: the last sheet takes the bundle's place (in the hand or bag holding it, or where it lies).</summary>
        private void Dissolve()
        {
            Item bundle = GetComponent<Item>();
            Item last = TopItem;
            if (last != null)
            {
                Container.RemoveItem(last);
                // Stored sheets ride under the bundle; out from under it before it despawns, or it takes the sheet along.
                last.transform.SetParent(null, true);
                AttachedContainer holder = bundle.Container;
                if (holder != null)
                {
                    holder.RemoveItem(bundle);
                    last.GiveOwnership(bundle.Owner);
                    if (!holder.AddItem(last))
                    {
                        PlaceInWorld(last, holder.transform.position, Quaternion.identity);
                    }
                }
                else
                {
                    PlaceInWorld(last, transform.position, transform.rotation);
                }
            }

            StartCoroutine(DespawnWhenSettled(last));
        }

        /// <summary>
        /// The container applies adds and removes through its sync callbacks a tick or so later. Despawning at once
        /// could let a late "added" put the last sheet back under the bundle just before the bundle (and so the
        /// sheet) is destroyed, so the bundle waits for them, and lets the sheet go once more before it goes.
        /// </summary>
        private IEnumerator DespawnWhenSettled(Item last)
        {
            yield return new WaitForSeconds(0.25f);
            if (last != null && last.transform.IsChildOf(transform))
            {
                last.transform.SetParent(null, true);
            }

            if (IsSpawned)
            {
                ItemLifecycle.ServerDelete(GetComponent<Item>());
            }
        }

        /// <summary>
        /// Server: puts <paramref name="held"/> (from <paramref name="hand"/>) and <paramref name="target"/> together into
        /// a new bundle where the target was, the held sheet on top.
        /// </summary>
        public static void Bundle(Hand hand, Item held, Item target, GameObject bundlePrefab)
        {
            if (PeerGuard.RefuseOnClient(typeof(PaperStack))) return;
            if (hand == null || held == null || target == null || held == target || bundlePrefab == null || !SubSystems.TryGet(out ItemSubSystem items))
            {
                return;
            }

            AttachedContainer holder = target.Container;
            Item bundleItem;
            if (holder != null)
            {
                holder.RemoveItem(target);
                bundleItem = items.SpawnItemInContainer(bundlePrefab, holder);
            }
            else
            {
                GameObject spawned = Object.Instantiate(bundlePrefab, target.transform.position, target.transform.rotation);
                items.ServerManager.Spawn(spawned);
                bundleItem = spawned.GetComponent<Item>();
                ItemLifecycle.ServerTrack(bundleItem);
            }

            if (bundleItem == null || !bundleItem.TryGetComponent(out PaperStack bundle))
            {
                if (holder != null)
                {
                    holder.AddItem(target);
                }

                return;
            }

            bundle.TryAdd(target);
            bundle.TryAdd(held);
        }

        private static void PlaceInWorld(Item item, Vector3 position, Quaternion rotation)
        {
            item.GiveOwnership(null);
            ItemLifecycle.ServerReleaseToWorld(item, position, rotation, onSurface: true);
        }

        // ---------------------------------------------------------------- interactions

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) => new IInteraction[]
        {
            new TakeSheetInteraction(this),
            new AddSheetInteraction(this),
            new OpenTopSheetInteraction(this),
            new QuickStampInteraction(() => Top),
        };

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            int count = Count;
            sections.Add(new ExamineSection(count switch
            {
                0 => "It's empty.",
                1 => "There's one sheet in it.",
                _ => $"There are {count} sheets in it.",
            }));

            if ((_isBundle || _isClipboard) && Top != null)
            {
                StampExamine.Append(Top.Canvas, sections, "The top sheet is");
            }
        }

        private static Hand HandOf(InteractionEvent interactionEvent) => interactionEvent.Source?.GetRootSource() as Hand;

        private sealed class TakeSheetInteraction : IInteraction
        {
            private readonly PaperStack _stack;

            public TakeSheetInteraction(PaperStack stack) => _stack = stack;

            /// <summary>A bin hands out a sheet before it's picked up; a bundle or a clipboard is picked up whole first.</summary>
            public int Priority => _stack._isBundle || _stack._isClipboard ? 24 : 31;

            public string GetName(InteractionEvent interactionEvent) => _stack._isBundle || _stack._isClipboard ? "Take top sheet" : "Take paper";

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

            public bool CanInteract(InteractionEvent interactionEvent)
            {
                Hand hand = HandOf(interactionEvent);
                return _stack != null && hand != null && hand.IsEmpty() && _stack.Count > 0
                    && InteractionExtensions.RangeCheck(interactionEvent);
            }

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (CanInteract(interactionEvent) && _stack.IsServerInitialized)
                {
                    _stack.TakeTop(HandOf(interactionEvent));
                }

                return false;
            }
        }

        private sealed class AddSheetInteraction : IInteraction, IHeldItemInteraction
        {
            private readonly PaperStack _stack;

            public AddSheetInteraction(PaperStack stack) => _stack = stack;

            public int Priority => 32;

            public string GetName(InteractionEvent interactionEvent) => _stack._isBundle ? "Add to bundle" : _stack._isClipboard ? "Clip on" : "Put in paper bin";

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Get(InteractionIcons.ContainerStore);

            public bool CanInteract(InteractionEvent interactionEvent)
            {
                Item held = HeldItems.GetHeldItem(interactionEvent);
                return _stack != null && held != null && _stack.CanAdd(held)
                    && HeldBy.CanReach(interactionEvent, _stack.GetComponent<Item>());
            }

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (CanInteract(interactionEvent) && _stack.IsServerInitialized)
                {
                    _stack.TryAdd(HeldItems.GetHeldItem(interactionEvent));
                }

                return false;
            }
        }

        /// <summary>Write on (with a pen) or read the top sheet without taking it off.</summary>
        private sealed class OpenTopSheetInteraction : IUseInteraction
        {
            private readonly PaperStack _stack;

            public OpenTopSheetInteraction(PaperStack stack) => _stack = stack;

            public int Priority => 5;

            public string GetName(InteractionEvent interactionEvent) =>
                Paper.NameFor(Paper.UtensilFor(interactionEvent, _stack.GetComponent<Item>()), "on top sheet").Replace("Read on", "Read");

            public Sprite GetIcon(InteractionEvent interactionEvent) =>
                InteractionIconLookup.Get(Paper.UtensilFor(interactionEvent, _stack.GetComponent<Item>()) != null ? InteractionIcons.Type : InteractionIcons.Look);

            public bool CanInteract(InteractionEvent interactionEvent) =>
                _stack != null && _stack.Top != null && HandOf(interactionEvent) != null
                && InteractionExtensions.RangeCheck(interactionEvent);

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (CanInteract(interactionEvent) && _stack.IsServerInitialized)
                {
                    _stack.Top.Canvas.ServerOpenEditor(HandOf(interactionEvent), Paper.UtensilFor(interactionEvent, _stack.GetComponent<Item>()));
                }

                return false;
            }
        }
    }
}
