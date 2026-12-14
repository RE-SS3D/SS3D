using System;
using System.Collections.Generic;
using System.Globalization;
using FishNet.Connection;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.PlayerControl;
using SS3D.Systems.Roles;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Admin.Inspector
{
    /// <summary>
    /// Server: a character's body (Documents/architecture/2026-12_admin-inspector.md, Phase 3). Identity (name, job, player),
    /// Health (state, damage totals, pools; Heal all, Gib, Explode), Control (godmode, take control, bring here) and Outfit
    /// (each slot's item, dress as a job, strip). A dead body can't be revived yet: its health reads only.
    /// </summary>
    public sealed class CharacterInspectorKind : IInspectorKind
    {
        public const string NameKey = "character.name";
        public const string JobKey = "character.job";
        public const string StateKey = "health.state";
        public const string BruteKey = "health.brute";
        public const string BurnKey = "health.burn";
        public const string ToxinKey = "health.toxin";
        public const string OxygenKey = "health.oxygen";
        public const string BloodKey = "health.blood";
        public const string HealKey = "health.heal";
        public const string GibKey = "health.gib";
        public const string ExplodeKey = "health.explode";
        public const string GodmodeKey = "control.godmode";
        public const string TakeControlKey = "control.take";
        public const string BringKey = "control.bring";
        public const string DressKey = "outfit.dress";
        public const string StripKey = "outfit.strip";
        public const string PutOnKey = "outfit.puton";

        /// <summary>The highest brute or burn total the panel sets; a body is long dead before it.</summary>
        public const float MaxDamage = 500f;
        /// <summary>The highest toxin or oxygen debt the panel sets, in percent; critical is 75.</summary>
        public const float MaxPoolPercent = 200f;

        /// <summary>How far from the admin Bring here looks for a free floor tile.</summary>
        private const int BringRadius = 3;

        private static readonly string[] States = { "Alive", "Dead" };

        public int Order => 100;

        public bool Matches(InspectSubject subject) => subject.Root != null && subject.Root.GetComponent<Human>() != null;

        public void Build(InspectSubject subject, InspectBuilder builder)
        {
            Human body = subject.Root.GetComponent<Human>();
            Mind mind = body.Mind != null && body.Mind != Mind.Empty ? body.Mind : null;
            Player player = mind != null ? mind.player.Value : null;
            SubSystems.TryGet(out RoleSubSystem roles);
            string job = roles != null && roles.TryGetRole(player, out RoleData role) ? role.Name : string.Empty;
            HumanHealthController health = subject.Root.GetComponent<HumanHealthController>();
            bool dead = health != null && health.Snapshot.State == HealthState.Dead;

            string name = mind != null ? mind.DisplayName : GenericInspectorKind.DisplayName(subject.Root);
            string subtitle = string.Join(" · ", "Human", job.Length > 0 ? job : "No job", player != null ? player.Ckey : "No player");
            builder.Header(name, subtitle, "user", "medical");
            if (health != null)
            {
                (string words, string tone) = StatusOf(health.Snapshot.State);
                builder.SetStatus(words, tone, StatusIcon(tone));
            }

            Identity(builder, body, mind, player, roles, job);
            if (health != null)
            {
                Health(builder, health, dead);
            }

            Control(builder, subject, body, dead);
            Outfit(builder, body, roles, job);
            GenericInspectorKind.ObjectSection(subject, builder);
        }

        private static void Identity(InspectBuilder builder, Human body, Mind mind, Player player, RoleSubSystem roles, string job)
        {
            InspectSectionBuilder section = builder.Section("Identity", "card", "access");
            if (mind != null)
            {
                section.TextEdit(NameKey, "Name", mind.CharacterName.Value, value => mind.CharacterName.Value = value);
            }
            else
            {
                section.Text("Name", GenericInspectorKind.DisplayName(body.gameObject), "No player");
            }

            string[] jobs = JobNames(roles);
            int index = Array.IndexOf(jobs, job);
            if (player != null && index >= 0)
            {
                section.Choice(JobKey, "Job", jobs, index, pick => Require(roles.ServerReassignJob(body, jobs[pick]), "No such job"));
            }
            else
            {
                section.Text("Job", job.Length > 0 ? job : "—");
            }

            section.Text("Player", player != null ? player.Ckey : "—");
        }

        private static void Health(InspectBuilder builder, HumanHealthController health, bool dead)
        {
            InspectSectionBuilder section = builder.Section("Health", "heartOrgan", "medical");
            HealthSnapshot snapshot = health.Snapshot;
            if (dead)
            {
                section.Text("State", "Dead", "Can't be revived yet");
            }
            else
            {
                // Killing can't be undone from here: the dead don't come back yet.
                section.Raw(new InspectRow { Type = InspectRowType.Choice, Label = "State", Value = "0", Options = States },
                    new InspectEdit
                    {
                        Key = StateKey, Label = "State", Type = InspectRowType.Choice, Options = States, Undoable = false,
                        Read = () => 0,
                        Write = pick =>
                        {
                            if ((int)pick == 1)
                            {
                                health.ForceBrainDeath();
                            }
                        },
                    });
            }

            // Godmode refuses damage and pool changes, so the rows only read while it is on.
            string locked = LockedReason(health, dead);
            Damage(section, locked, BruteKey, "Brute", HealthAdmin.Total(health, burn: false),
                total => Require(HealthAdmin.ServerSetTotal(health, false, total), "Godmode is on"));
            section.WithIcon("brute").WithBar(HealthAdmin.Total(health, burn: false) / MaxDamage, HarmTone(HealthAdmin.Total(health, burn: false) / MaxDamage));
            Damage(section, locked, BurnKey, "Burn", HealthAdmin.Total(health, burn: true),
                total => Require(HealthAdmin.ServerSetTotal(health, true, total), "Godmode is on"));
            section.WithIcon("burn").WithBar(HealthAdmin.Total(health, burn: true) / MaxDamage, HarmTone(HealthAdmin.Total(health, burn: true) / MaxDamage));
            Pool(section, locked, ToxinKey, "Toxin", snapshot.Pools.ToxinConcentration, MaxPoolPercent, health, SystemicPool.Toxin);
            section.WithIcon("biohazard").WithBar(snapshot.Pools.ToxinConcentration * 100f / MaxPoolPercent, HarmTone(snapshot.Pools.ToxinConcentration * 100f / MaxPoolPercent));
            Pool(section, locked, OxygenKey, "Oxygen debt", snapshot.Pools.OxyDebt, MaxPoolPercent, health, SystemicPool.OxyDebt);
            section.WithIcon("lungs").WithBar(snapshot.Pools.OxyDebt * 100f / MaxPoolPercent, HarmTone(snapshot.Pools.OxyDebt * 100f / MaxPoolPercent));
            Pool(section, locked, BloodKey, "Blood", snapshot.Pools.BloodVolumeRatio, 100f, health, SystemicPool.Blood);
            section.WithIcon("blood").WithBar(snapshot.Pools.BloodVolumeRatio, BloodTone(snapshot.Pools.BloodVolumeRatio));

            section.Action(HealKey, "Heal all", () =>
            {
                HealthAdmin.ServerHealAll(health);
                return "Healed fully";
            }, disabledReason: dead ? "Dead" : null).WithIcon("medkit").AsPrimary();
            section.Action(GibKey, "Gib", () => HumanGibbing.TryServerGib(health, out string refusal) ? "Gibbed" : Refused(refusal), danger: true)
                .WithIcon("gib");
            section.Action(ExplodeKey, "Explode", () => BodyExplosion.TryServerExplode(health, out string refusal) ? "Exploded" : Refused(refusal),
                danger: true).WithIcon("explode");
        }

        private static string LockedReason(HumanHealthController health, bool dead)
        {
            if (dead)
            {
                return "Dead";
            }

            return EntityInvincibility.IsInvincible(health) ? "Godmode is on" : null;
        }

        private static void Damage(InspectSectionBuilder section, string locked, string key, string label, float total, Action<float> set)
        {
            if (locked != null)
            {
                section.Text(label, InspectFormat.Number(total), locked);
                return;
            }

            section.Number(key, label, total, 0f, MaxDamage, string.Empty, set);
        }

        /// <summary>A pool as a percent: 100 is a full blood volume, or the oxygen debt or toxin level a body dies of.</summary>
        private static void Pool(InspectSectionBuilder section, string locked, string key, string label, float value, float max,
            HumanHealthController health, SystemicPool pool)
        {
            float percent = Mathf.Round(value * 1000f) / 10f;
            if (locked != null)
            {
                section.Text(label, InspectFormat.Number(percent), string.Concat("% · ", locked));
                return;
            }

            section.Number(key, label, percent, 0f, max, "%", set => Require(health.SetPool(pool, set / 100f), "Godmode is on"));
        }

        private static void Control(InspectBuilder builder, InspectSubject subject, Human body, bool dead)
        {
            InspectSectionBuilder section = builder.Section("Control", "sliders", "access");
            section.Toggle(GodmodeKey, "Godmode", EntityInvincibility.IsServerBody(body.NetworkObject),
                on => EntityInvincibility.SetServerBody(body.NetworkObject, on));

            Entity admin = AdminEntityOf(subject.Connection);
            string own = OwnRefusal(admin, body);
            section.Action(TakeControlKey, "Take control", () =>
            {
                // A swap: the body's player, if it has one, takes over what the admin was in.
                string theirs = body.Mind != null && body.Mind != Mind.Empty ? body.Mind.DisplayName : null;
                SubSystems.Get<MindSubSystem>().SwapMinds(admin, body);
                return theirs == null ? "Took control" : string.Concat("Took control; ", theirs, " has your old body or ghost");
            }, disabledReason: own ?? (dead ? "Dead" : null)).WithIcon("hand");

            Ragdoll ragdoll = body.GetComponent<Ragdoll>();
            string lying = ragdoll != null && ragdoll.IsKnockedDown ? "Lying down" : null;
            builder.Foot.Action(BringKey, "Bring here", () =>
            {
                Vector3 near = admin.transform.position + (admin.transform.forward * 1f);
                if (!StationBoundsRescue.TryFindWalkableDeck(near, BringRadius, out Vector3 deck))
                {
                    return Refused("No free floor near you");
                }

                BodyMover.ServerTeleport(body.gameObject, deck, body.transform.rotation);
                return "Brought to " + InspectFormat.Position(deck);
            }, disabledReason: own ?? (dead ? "Dead" : lying)).WithIcon("hand");
        }

        private static string OwnRefusal(Entity admin, Human body)
        {
            if (admin == null)
            {
                return "Only from your own body or ghost";
            }

            return admin == body ? "That's you" : null;
        }

        private static void Outfit(InspectBuilder builder, Human body, RoleSubSystem roles, string job)
        {
            InspectSectionBuilder section = builder.Section("Outfit", "backpack", "trade");
            if (!body.TryGetComponent(out HumanInventory inventory))
            {
                section.Text("Slots", "—", "No inventory");
                return;
            }

            Dictionary<ContainerType, int> seen = new();
            foreach (AttachedContainer container in inventory.Containers)
            {
                int count = seen.GetValueOrDefault(container.ContainerType) + 1;
                seen[container.ContainerType] = count;
                string label = count > 1 ? string.Concat(SlotName(container.ContainerType), " ", count.ToString(CultureInfo.InvariantCulture)) : SlotName(container.ContainerType);
                Item item = FirstItem(container);
                bool held = item != null && item.NetworkObject != null;
                section.Slot(label, held ? item.Name : string.Empty, held ? InspectTarget.ForObject(item.NetworkObject.ObjectId) : default);
            }

            string[] jobs = JobNames(roles);
            if (jobs.Length > 0)
            {
                int index = Math.Max(0, Array.IndexOf(jobs, job));
                // A new outfit deletes the old one, so there is nothing to undo to.
                section.Raw(new InspectRow { Type = InspectRowType.Choice, Label = "Dress as", Value = index.ToString(CultureInfo.InvariantCulture), Options = jobs },
                    new InspectEdit
                    {
                        Key = DressKey, Label = "Dress as", Type = InspectRowType.Choice, Options = jobs, Undoable = false,
                        Read = () => index,
                        Write = pick => Require(roles.ServerDressAs(body, jobs[(int)pick]), "That job has no outfit"),
                    });
            }

            section.Search(PutOnKey, "Put on", 1, (id, _) => PutOn(body, inventory, id));
            section.Action(StripKey, "Strip", () =>
            {
                int emptied = Strip(inventory);
                return emptied == 0 ? Refused("Nothing to take") : string.Concat("Deleted what ", emptied.ToString(CultureInfo.InvariantCulture), " slots held");
            }, danger: true).WithIcon("trash");
        }

        /// <summary>
        /// Puts a new <paramref name="id"/> item on the body: in the worn slot whose filter takes it, replacing (deleting) what
        /// is there, else in an empty hand. Refused when no slot takes it or it doesn't fit (a belt without a jumpsuit). The
        /// item is spawned first: its traits, which the slot filters read, exist only once it is spawned.
        /// </summary>
        private static string PutOn(Human body, HumanInventory inventory, string id)
        {
            Item prefab = InspectItems.Resolve(id);
            Item item = SubSystems.Get<ItemSubSystem>().SpawnItem(id, body.transform.position, Quaternion.identity, isLogged: false);
            if (item == null)
            {
                throw new InspectRefusedException(string.Concat(prefab.Name, " couldn't be spawned"));
            }

            AttachedContainer slot = null;
            AttachedContainer hand = null;
            foreach (AttachedContainer container in inventory.Containers)
            {
                if (container.ContainerType == ContainerType.Hand)
                {
                    hand = hand == null && container.Empty ? container : hand;
                }
                else if (slot == null && container.ContainerType.IsWornSlot() && container.StartFilter != null
                         && container.StartFilter.CanStore(item))
                {
                    slot = container;
                }
            }

            AttachedContainer target = slot != null ? slot : hand;
            // The old item comes off first and is deleted only once the new one is on; a refusal puts it back.
            Item old = target != null ? FirstItem(target) : null;
            if (old != null)
            {
                target.RemoveItem(old);
            }

            if (target == null || !target.AddItem(item))
            {
                if (old != null)
                {
                    target.AddItem(old);
                }

                item.Delete();
                throw new InspectRefusedException(target == null
                    ? string.Concat("No slot takes ", prefab.Name, " and both hands are full")
                    : string.Concat(prefab.Name, " doesn't fit there"));
            }

            if (old != null)
            {
                old.Delete();
            }

            inventory.TriggerInventorySetup();
            return string.Concat("Put on ", item.Name, " (", SlotName(target.ContainerType), ")");
        }

        /// <summary>Deletes everything worn and held. Returns how many slots had something.</summary>
        private static int Strip(HumanInventory inventory)
        {
            int emptied = 0;
            foreach (AttachedContainer container in inventory.Containers)
            {
                if (!container.Empty)
                {
                    container.Purge();
                    emptied++;
                }
            }

            inventory.TriggerInventorySetup();
            return emptied;
        }

        private static Item FirstItem(AttachedContainer container)
        {
            foreach (Item item in container.Items)
            {
                return item;
            }

            return null;
        }

        /// <summary>The body or ghost the admin controls, which Take control swaps with and Bring here brings to.</summary>
        private static Entity AdminEntityOf(NetworkConnection connection)
        {
            if (connection == null || connection.FirstObject == null)
            {
                return null;
            }

            return connection.FirstObject.GetComponent<Entity>();
        }

        private static string[] JobNames(RoleSubSystem roles)
        {
            if (roles == null)
            {
                return Array.Empty<string>();
            }

            string[] names = new string[roles.Jobs.Count];
            for (int i = 0; i < names.Length; i++)
            {
                names[i] = roles.Jobs[i].Name;
            }

            return names;
        }

        /// <summary>A damage bar's colour: ok under a tenth, warn under a half, then danger.</summary>
        private static string HarmTone(float fraction)
        {
            if (fraction < 0.1f)
            {
                return "ok";
            }

            return fraction < 0.5f ? "warn" : "danger";
        }

        /// <summary>The blood bar's colour: ok from 90 %, warn from 60 %, then danger.</summary>
        private static string BloodTone(float ratio)
        {
            if (ratio >= 0.9f)
            {
                return "ok";
            }

            return ratio >= 0.6f ? "warn" : "danger";
        }

        private static string StatusIcon(string tone)
        {
            if (tone == "ok")
            {
                return "heartSolid";
            }

            return tone == "danger" ? "skull" : "warn";
        }

        private static (string Words, string Tone) StatusOf(HealthState state)
        {
            switch (state)
            {
                case HealthState.Dead:
                    return ("Dead", "danger");
                case HealthState.CardiacArrest:
                    return ("Cardiac arrest", "danger");
                case HealthState.Critical:
                    return ("Critical", "danger");
                case HealthState.Downed:
                    return ("Downed", "warn");
                default:
                    return ("Alive", "ok");
            }
        }

        private static string SlotName(ContainerType type)
        {
            switch (type)
            {
                case ContainerType.Bag:
                    return "Back";
                case ContainerType.Identification:
                    return "ID";
                case ContainerType.ShoeLeft:
                    return "Left shoe";
                case ContainerType.ShoeRight:
                    return "Right shoe";
                case ContainerType.GloveLeft:
                    return "Left glove";
                case ContainerType.GloveRight:
                    return "Right glove";
                case ContainerType.EarLeft:
                    return "Left ear";
                case ContainerType.EarRight:
                    return "Right ear";
                case ContainerType.ExoSuit:
                    return "Suit";
                case ContainerType.SuitStorage:
                    return "Suit storage";
                case ContainerType.Pda:
                    return "PDA";
                default:
                    return type.ToString();
            }
        }

        /// <summary>A setter that the domain refused: the admin is told <paramref name="why"/>.</summary>
        private static void Require(bool done, string why)
        {
            if (!done)
            {
                throw new InspectRefusedException(why);
            }
        }

        /// <summary>An action that did nothing: the admin is told <paramref name="why"/>.</summary>
        private static string Refused(string why) => throw new InspectRefusedException(why);
    }
}
