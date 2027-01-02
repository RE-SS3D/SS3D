using System;
using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Observing;
using SS3D.Systems.Examine;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;
using SS3D.Systems.Vision;
using UnityEngine;

namespace SS3D.Systems.ActionMessages
{
    /// <summary>
    /// Narrated action lines (action-messages.md): the server picks recipients by visibility level
    /// and sends a key plus object references; each client formats names with
    /// <see cref="PresentedIdentity"/> and raises <see cref="ClientLineReceived"/> for the action feed
    /// and the chat log. Lives on the NetworkSystemsHub (added by <c>ActionMessageHubRecipe</c>).
    /// </summary>
    public sealed class ActionMessageSubSystem : NetworkSubSystem
    {
        /// <summary>Raised on a client for every line this viewer perceives.</summary>
        public event Action<ActionLine> ClientLineReceived;

        /// <summary>Client: why something the local player tried didn't work, for the action feed. Plain text.</summary>
        public event Action<string> ClientWarningReceived;

        private readonly ExamineCueLimiter _cueLimiter = new();
        private readonly List<(NetworkConnection Listener, Vector3 Position)> _listeners = new();
        private readonly List<NetworkConnection> _recipients = new();

        // The entity subsystem whose ghost-point events this listens to, kept to unsubscribe from the same one.
        private EntitySubSystem _serverGhostEvents;
        private EntitySubSystem _clientGhostEvents;

        public override void OnStartServer()
        {
            base.OnStartServer();
            SS3D.Interactions.Interfaces.InteractionNarration.ServerNarrated += HandleInteractionNarrated;
            Hands.ServerPointed += HandleServerPointed;
            if (SubSystems.TryGet(out _serverGhostEvents))
            {
                _serverGhostEvents.ServerGhostPointed += HandleServerGhostPointed;
            }
        }

        public override void OnStopServer()
        {
            SS3D.Interactions.Interfaces.InteractionNarration.ServerNarrated -= HandleInteractionNarrated;
            Hands.ServerPointed -= HandleServerPointed;
            if (_serverGhostEvents != null)
            {
                _serverGhostEvents.ServerGhostPointed -= HandleServerGhostPointed;
                _serverGhostEvents = null;
            }

            base.OnStopServer();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            PointAim.OwnerPointed += HandleOwnerPointed;
            QuickEquip.Refused += HandleQuickEquipRefused;
            if (SubSystems.TryGet(out _clientGhostEvents))
            {
                _clientGhostEvents.OwnerGhostPointed += HandleOwnerPointed;
            }

            PointAim.IsInSight = IsInSight;
        }

        public override void OnStopClient()
        {
            PointAim.OwnerPointed -= HandleOwnerPointed;
            QuickEquip.Refused -= HandleQuickEquipRefused;
            if (_clientGhostEvents != null)
            {
                _clientGhostEvents.OwnerGhostPointed -= HandleOwnerPointed;
                _clientGhostEvents = null;
            }

            PointAim.IsInSight = null;
            base.OnStopClient();
        }

        // A refusal is said to the one who tried, whom the interaction names as its target.
        private void HandleInteractionNarrated(SS3D.Interactions.Interfaces.InteractionNarration narration)
        {
            if (ActionMessageKeys.IsRefusal(narration.Key))
            {
                Warn(narration.Key, narration.Target, item: narration.Item);
                return;
            }

            Narrate(narration.Key, narration.Actor, narration.Target, narration.Item, (ActionVisibility)narration.Level, narration.AmountMl);
        }

        /// <summary>Server: a body pointed (<see cref="Hands.ServerPointed"/>); everyone who can see it is told at what.</summary>
        private void HandleServerPointed(NetworkObject actor, NetworkObject target) =>
            Narrate(PointKeyFor(actor, target), actor, target, null, ActionVisibility.Public);

        /// <summary>
        /// Server: a ghost pointed (<see cref="EntitySubSystem.ServerGhostPointed"/>). /tg/: the line comes from an invisible
        /// mob, so only those who see ghosts get it; here only ghosts are sent it (observer.md §3, §1: nothing a ghost does
        /// reaches the living).
        /// </summary>
        private void HandleServerGhostPointed(NetworkObject ghost, NetworkObject target)
        {
            if (ghost == null)
            {
                return;
            }

            CollectListeners();
            _listeners.RemoveAll(listener => !GhostObserverCondition.ConnectionIsGhost(listener.Listener));
            NarrateToCollected(PointKeyFor(ghost, target), ghost, target, null, ActionVisibility.Public, float.NaN);
        }

        /// <summary>Client: the local player's own point (<see cref="PointAim.OwnerPointed"/>), or its ghost's (<see cref="EntitySubSystem.OwnerGhostPointed"/>).</summary>
        private void HandleOwnerPointed(NetworkObject actor, NetworkObject target) => ShowOwnLine(PointKeyFor(actor, target), actor, target);

        /// <summary>
        /// A person is named bare, a thing with "the", the pointer's own body as "themselves", a bare spot not at all
        /// (<see cref="ActionMessageKeys.PointKey"/>).
        /// </summary>
        private static string PointKeyFor(NetworkObject actor, NetworkObject target) =>
            ActionMessageKeys.PointKey(target != null, target != null && target.GetComponent<HumanInventory>() != null, target == actor);

        /// <summary>
        /// Server: narrate an action. <paramref name="actor"/> and <paramref name="target"/> are the
        /// characters (or objects) involved, <paramref name="item"/> what was used; any may be null. A line that says how much
        /// moved takes it as <paramref name="amountMl"/> ({3}); NaN for none.
        /// </summary>
        public void Narrate(string key, NetworkObject actor, NetworkObject target, NetworkObject item, ActionVisibility level,
            float amountMl = float.NaN)
        {
            if (this.RefuseOnClient()) return;
            if (string.IsNullOrEmpty(key))
            {
                return;
            }

            CollectListeners();
            NarrateToCollected(key, actor, target, item, level, amountMl);
        }

        /// <summary>Server: <see cref="Narrate"/> to the listeners already collected (all players, or a ghosts-only subset).</summary>
        private void NarrateToCollected(string key, NetworkObject actor, NetworkObject target, NetworkObject item, ActionVisibility level,
            float amountMl)
        {
            level = ActionMessageRecipients.LevelFor(level, actor != null && IsShutAway(actor.gameObject));
            Vector3 origin = actor != null ? actor.transform.position : target != null ? target.transform.position : Vector3.zero;
            ActionMessageRecipients.Select(level, origin, actor != null ? actor.Owner : null,
                target != null ? target.Owner : null, _listeners, _recipients);

            foreach (NetworkConnection recipient in _recipients)
            {
                if (recipient != null && recipient.IsActive)
                {
                    TargetLine(recipient, key, actor, target, item, (byte)level, amountMl);
                }
            }
        }

        /// <summary>A disposal unit's mouth is open to the room, so there it takes the pipe.</summary>
        private static bool IsShutAway(GameObject body) => StowRegistry.IsBehindDoor(body) || StowRegistry.IsInPipe(body);

        /// <summary>
        /// Server: a line to <paramref name="actor"/> alone with a word no networked object carries (the filter a tagger
        /// set), as <c>{0}</c>.
        /// </summary>
        public void Tell(string key, NetworkObject actor, string word)
        {
            if (this.RefuseOnClient()) return;
            if (!string.IsNullOrEmpty(key) && actor != null && actor.Owner != null && actor.Owner.IsActive)
            {
                TargetWord(actor.Owner, key, actor, word);
            }
        }

        /// <summary>
        /// Server: tells <paramref name="actor"/> alone what came of something they did ("You refill the welder."), naming
        /// <paramref name="target"/> as <c>{1}</c>, <paramref name="item"/> as <c>{2}</c> and the amount as <c>{3}</c>.
        /// <see cref="Narrate"/> can't: it never sends an actor their own line. Why it didn't work is a <see cref="Warn"/>.
        /// </summary>
        public void TellActor(string key, NetworkObject actor, NetworkObject target = null, NetworkObject item = null, float amountMl = float.NaN)
        {
            if (this.RefuseOnClient()) return;
            if (!string.IsNullOrEmpty(key) && actor != null && actor.Owner != null && actor.Owner.IsActive)
            {
                TargetLine(actor.Owner, key, null, target, item, (byte)ActionVisibility.TargetOnly, amountMl);
            }
        }

        /// <summary>
        /// Server: warns <paramref name="actor"/> alone that what they tried didn't work, as a refusal in the action feed. The
        /// template takes <paramref name="word"/> as <c>{0}</c> and the item's name as <c>{2}</c>.
        /// </summary>
        public void Warn(string key, NetworkObject actor, string word = null, NetworkObject item = null)
        {
            if (this.RefuseOnClient()) return;
            if (!string.IsNullOrEmpty(key) && actor != null && actor.Owner != null && actor.Owner.IsActive)
            {
                TargetWarning(actor.Owner, key, word, item);
            }
        }

        [TargetRpc]
        private void TargetWarning(NetworkConnection connection, string key, string word, NetworkObject item) =>
            ClientWarningReceived?.Invoke(Format(key, word, string.Empty, Name(item)));

        /// <summary>
        /// Client: <see cref="Warn"/> for the local player, when their own client already knows why what they tried didn't work and
        /// nothing goes to the server.
        /// </summary>
        public void WarnLocal(string key, string word = null, NetworkObject item = null)
        {
            if (this.RefuseOffClient()) return;
            ClientWarningReceived?.Invoke(Format(key, word, string.Empty, Name(item)));
        }

        /// <summary>Owner: a quick equip key did nothing, which their own client already knows.</summary>
        private void HandleQuickEquipRefused(string key, NetworkObject item) => WarnLocal(key, null, item);

        // The actor isn't read; taking it out would change the message older clients know.
        [TargetRpc]
        private void TargetWord(NetworkConnection connection, string key, NetworkObject actor, string word)
        {
            string text = ExamineText.Get(key, ActionMessageKeys.EnglishFor(key) ?? key, ActionNameColours.Plain(word));
            ClientLineReceived?.Invoke(new ActionLine(ActionNameColours.ItalicAround(text), aimedAtViewer: false, hostile: false));
        }

        /// <summary>
        /// Client: the local player began holding examine on <paramref name="target"/> (examine.md §4).
        /// The server decides whether they were close enough to be noticed.
        /// </summary>
        public void RequestExamineCue(NetworkObject target)
        {
            if (this.RefuseOffClient()) return;
            if (target != null)
            {
                CmdExamineCue(target);
            }
        }

        [AuthorityCheck(AuthorityKind.Revalidated, "examiner is the caller's own body; server range + per-pair cooldown")]
        [ServerRpc(RequireOwnership = false)]
        private void CmdExamineCue(NetworkObject target, NetworkConnection sender = null)
        {
            if (target == null || sender == null
                || !SubSystems.TryGet(out EntitySubSystem entities)
                || !entities.TryGetOwnedEntity(sender, out Entity examiner)
                || examiner == null
                || examiner.NetworkObject == target
                || target.GetComponent<HumanInventory>() == null)
            {
                return;
            }

            float distance = Vector3.Distance(examiner.Position, target.transform.position);
            if (distance > ActionMessageConfig.CueRange)
            {
                return;
            }

            if (!_cueLimiter.TryAllow(sender.ClientId, target.ObjectId, Time.unscaledTime))
            {
                return;
            }

            Narrate(ActionMessageKeys.ExamineCue, examiner.NetworkObject, target, null, ActionVisibility.TargetOnly);
        }

        /// <summary>
        /// Client: the local player's own copy of a public line they caused. The server never sends an actor their own line
        /// (it would also tell a cheater what stands where they point), so a point the owner's client can already see the
        /// target of is raised here, the same way <see cref="TargetLine"/> would for everyone else.
        /// </summary>
        private void ShowOwnLine(string key, NetworkObject actor, NetworkObject target)
        {
            if (!string.IsNullOrEmpty(key) && actor != null)
            {
                RaiseLine(key, actor, target, null, ActionVisibility.Public, float.NaN);
            }
        }

        /// <summary>Client: a line only the local player reads, about their own <paramref name="body"/>, that no server sent (a hallucination).</summary>
        public void ShowFeeling(string key, NetworkObject body)
        {
            if (this.RefuseOffClient()) return;
            RaiseLine(key, null, body, null, ActionVisibility.TargetOnly, float.NaN);
        }

        [TargetRpc]
        private void TargetLine(NetworkConnection connection, string key, NetworkObject actor, NetworkObject target, NetworkObject item, byte level,
            float amountMl) =>
            RaiseLine(key, actor, target, item, (ActionVisibility)level, amountMl);

        private void RaiseLine(string key, NetworkObject actor, NetworkObject target, NetworkObject item, ActionVisibility visibility,
            float amountMl)
        {
            Entity actorEntity = actor != null ? actor.GetComponent<Entity>() : null;

            // Public lines follow the screen: what the FOV hides, you didn't see (examine map Pitfall).
            // A ghost the viewer has hidden says nothing either.
            if (visibility == ActionVisibility.Public && actor != null
                && (GhostHideAbility.IsHidden(actor)
                    || !(actorEntity != null ? IsVisibleToViewer(actorEntity) : IsInSight(actor.transform.position))))
            {
                return;
            }

            bool aimedAtViewer = IsAimedAtViewer(actor, target, target != null && target.IsOwner);
            bool gesture = ActionMessageKeys.IsGesture(key);
            string targetName = aimedAtViewer && ActionMessageKeys.NamesViewerAsYou(key) ? "you" : NameIn(key, 1, target);
            string markup = FormatColoured(key, NameIn(key, 0, actor), targetName, Name(item), AmountText(amountMl));
            ClientLineReceived?.Invoke(new ActionLine(markup, aimedAtViewer, ActionMessageKeys.IsHostile(key), gesture,
                actor != null ? actor.ObjectId : ActionLine.NoActor));
        }

        /// <summary>
        /// Someone else did it to the viewer, which the feed ranks higher. What you do to yourself isn't that, and neither is
        /// a line with no actor: what came of your own action ("You pour 25 mL into the cup.") or what your body feels.
        /// </summary>
        public static bool IsAimedAtViewer(NetworkObject actor, NetworkObject target, bool viewerOwnsTarget) =>
            viewerOwnsTarget && actor != null && actor != target;

        /// <summary>Fills the line's template with names already formatted for this viewer, and the amount it says ({3}).</summary>
        public static string Format(string key, string actorName, string targetName, string itemName, string amount = null) =>
            ExamineText.Get(key, ActionMessageKeys.EnglishFor(key) ?? key, actorName ?? string.Empty,
                targetName ?? string.Empty, itemName ?? string.Empty, amount ?? string.Empty);

        /// <summary>An amount in mL in words ("25 mL", "1 L"), or nothing for NaN.</summary>
        public static string AmountText(float amountMl) => float.IsNaN(amountMl) ? string.Empty : PourSteps.Label(amountMl);

        /// <summary>
        /// <see cref="Format"/> with the actor's and the target's names in <see cref="ActionNameColours"/> and the words
        /// around them in italics: the rich text the action feed shows.
        /// </summary>
        public static string FormatColoured(string key, string actorName, string targetName, string itemName, string amount = null) =>
            ActionNameColours.ItalicAround(Format(key, ActionNameColours.Actor(actorName), ActionNameColours.Target(targetName),
                ActionNameColours.Plain(itemName), amount));

        private void CollectListeners()
        {
            _listeners.Clear();
            if (!SubSystems.TryGet(out EntitySubSystem entities))
            {
                return;
            }

            foreach (Entity entity in entities.SpawnedPlayers)
            {
                if (entity != null && entity.Owner != null && entity.Owner.IsValid)
                {
                    _listeners.Add((entity.Owner, entity.Position));
                }
            }
        }

        private static bool IsVisibleToViewer(Entity actor)
        {
            Vector3 point = actor.ViewPoint != null ? actor.ViewPoint.transform.position : actor.Position;
            return IsInSight(point);
        }

        private static bool IsInSight(Vector3 point) => !SubSystems.TryGet(out VisionSubSystem vision) || vision.IsVisible(point);

        /// <summary>A dusted person's skeleton is nobody, but is dragged, thrown and crushed in the same words as a person.</summary>
        private static string NameIn(string key, int place, NetworkObject subject) =>
            subject != null && subject.TryGetComponent(out HumanSkeleton _) ? ActionMessageKeys.WithThe(key, place, Name(subject)) : Name(subject);

        private static string Name(NetworkObject subject)
        {
            if (subject == null)
            {
                return null;
            }

            HumanInventory inventory = subject.GetComponent<HumanInventory>();
            if (inventory != null)
            {
                return PresentedIdentity.DisplayName(inventory);
            }

            // A ghost goes by the character it joined as, or its account if it only observed (observer.md §4).
            if (subject.TryGetComponent(out HumanoidGhostController _))
            {
                Entity ghost = subject.GetComponent<Entity>();
                string ghostName = ghost != null && ghost.Mind != null ? ghost.Mind.DisplayName : null;
                return string.IsNullOrEmpty(ghostName) ? "a ghost" : ghostName;
            }

            // Lower-cased to sit mid-sentence, like the structures below ("the toolbox").
            if (subject.TryGetComponent(out Item item))
            {
                return item.Name.ToLowerInvariant();
            }

            // A wall, door, machine or creature: its examine name, lower-cased to sit mid-sentence unless it's a proper
            // name (Ian).
            IExaminable examinable = subject.GetComponentInChildren<IExaminable>();
            string examined = examinable != null ? new ExamineContentResolver().Resolve(examinable).Name : null;
            if (string.IsNullOrEmpty(examined))
            {
                return subject.name;
            }

            return subject.TryGetComponent(out ICreatureTraits creature) && creature.HasProperName ? examined : examined.ToLowerInvariant();
        }
    }
}
