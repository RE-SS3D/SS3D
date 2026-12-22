using System.Globalization;
using FishNet.Connection;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Npc;
using SS3D.Systems.StructuralDamage;
using UnityEngine;

namespace SS3D.Systems.Admin.Inspector
{
    /// <summary>
    /// Server: the rows that put an admin in a body, turn one body into another and make new ones, shared by the pages of a
    /// person, a creature, a ghost and a tile. The client sends only a kind's id, checked here (TECH_DEBT §1.19).
    /// </summary>
    public static class InspectBodies
    {
        public const string TakeControlKey = "control.take";
        public const string TransformKey = "control.transform";
        public const string SpawnKey = "tile.body";
        public const string BecomeKey = "tile.become";
        public const string GibKey = "health.gib";
        public const string ExplodeKey = "health.explode";
        public const string DustKey = "health.dust";

        /// <summary>The body or ghost the admin is in; null from the console and tests, which have no connection.</summary>
        public static Entity AdminOf(NetworkConnection connection) =>
            connection == null || connection.FirstObject == null ? null : connection.FirstObject.GetComponent<Entity>();

        /// <summary>Take control: the admin goes into <paramref name="body"/>, and a player in it becomes a ghost.</summary>
        public static void TakeControl(InspectSectionBuilder section, InspectSubject subject, Entity body)
        {
            Entity admin = AdminOf(subject.Connection);
            section.Action(TakeControlKey, "Take control", () =>
            {
                string theirs = body.HasMind ? body.Mind.DisplayName : null;
                if (!SubSystems.Get<MindSubSystem>().TryServerTakeControl(admin, body, out string refusal))
                {
                    throw new InspectRefusedException(refusal);
                }

                return theirs == null ? "Took control" : string.Concat("Took control; ", theirs, " is a ghost now");
            }, disabledReason: MindSubSystem.ControlRefusal(admin, body)).WithIcon("hand");
        }

        /// <summary>
        /// Gib, Explode and Dust: the ways any body goes for good, a person's, a creature's or a bot's
        /// (<see cref="Entity.TryServerGib"/>, <see cref="Entity.TryServerDust"/>).
        /// </summary>
        public static void Remains(InspectSectionBuilder section, Entity body)
        {
            section.Action(GibKey, "Gib", () => body.TryServerGib(out string refusal) ? "Gibbed" : Refused(refusal), danger: true)
                .WithIcon("gib");
            section.Action(ExplodeKey, "Explode",
                () => BodyExplosion.TryServerExplode(body, out string refusal) ? "Exploded" : Refused(refusal), danger: true)
                .WithIcon("explode");
            section.Action(DustKey, "Dust", () => body.TryServerDust(out string refusal) ? "Dusted" : Refused(refusal), danger: true)
                .WithIcon("burn");
        }

        private static string Refused(string why) => throw new InspectRefusedException(why);

        /// <summary>Transform into: <paramref name="body"/> becomes the kind picked, with whoever is in it.</summary>
        public static void Transform(InspectSectionBuilder section, Entity body) =>
            section.Search(TransformKey, "Transform into", 1, (id, _) => Transformed(body, id, null), InspectCatalogs.Bodies);

        /// <summary>A tile's rows: a new body there, or the admin turned into one there.</summary>
        public static void OnTile(InspectSectionBuilder section, InspectSubject subject, Vector3 floor)
        {
            section.Search(SpawnKey, "Spawn body here", EntityKinds.MaxPerCall, (id, count) =>
            {
                string kind = Resolve(id);
                int spawned = EntityKinds.ServerSpawnNear(kind, floor, Quaternion.identity, count, out string refusal);
                if (spawned == 0)
                {
                    throw new InspectRefusedException(refusal);
                }

                return string.Concat("Spawned ", spawned.ToString(CultureInfo.InvariantCulture), " ", EntityKinds.NameOf(kind));
            }, InspectCatalogs.Bodies);

            Entity admin = AdminOf(subject.Connection);
            if (admin != null && admin.HasMind)
            {
                section.Search(BecomeKey, "Become here", 1, (id, _) => Transformed(admin, id, floor), InspectCatalogs.Bodies);
            }
        }

        private static string Transformed(Entity body, string id, Vector3? floor)
        {
            string kind = Resolve(id);
            InspectTarget was = InspectTarget.ForObject(body.ObjectId);
            Entity made = EntityKinds.ServerTransform(body, kind, out string refusal, floor);
            if (made == null)
            {
                throw new InspectRefusedException(refusal);
            }

            // An open page of the old body goes on to the new one.
            SubSystems.Get<AdminInspectorSubSystem>().ServerFollow(was, InspectTarget.ForObject(made.ObjectId));
            return string.Concat("Turned into ", EntityKinds.NameOf(kind));
        }

        private static string Resolve(string id) =>
            EntityKinds.TryFind(id, out string kind) ? kind : throw new InspectRefusedException(string.Concat("No body \"", id, "\""));
    }
}
