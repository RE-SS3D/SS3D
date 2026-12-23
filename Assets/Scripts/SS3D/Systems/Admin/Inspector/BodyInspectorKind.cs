using SS3D.Systems.Entities;
using SS3D.Systems.Npc;
using SS3D.Systems.PlayerControl;

namespace SS3D.Systems.Admin.Inspector
{
    /// <summary>
    /// Server: a body that isn't a person's (<see cref="CharacterInspectorKind"/>): a creature or bot, with its health, Heal,
    /// Kill, Gib, Explode and Dust, or a ghost. Both have Transform into; a creature also has Take control and Delete.
    /// </summary>
    public sealed class BodyInspectorKind : IInspectorKind
    {
        public const string HealthKey = "creature.health";
        public const string HealKey = "creature.heal";
        public const string KillKey = "creature.kill";

        public int Order => 330;

        public bool Matches(InspectSubject subject) =>
            subject.Root != null && subject.Root.TryGetComponent(out Entity body) && body is not Human;

        public void Build(InspectSubject subject, InspectBuilder builder)
        {
            Entity body = subject.Root.GetComponent<Entity>();
            CreatureBody creature = body as CreatureBody;
            Player player = body.HasMind ? body.Mind.player.Value : null;
            string name = creature != null ? creature.Actor.DisplayName : GenericInspectorKind.DisplayName(subject.Root);
            string subtitle = string.Join(" · ", body.IsGhost ? "Ghost" : "Creature", body.HasMind ? body.Mind.DisplayName : "No player",
                player != null ? player.Ckey : "—");
            builder.Header(name, subtitle, "user", "medical");
            if (creature != null)
            {
                Health(builder, creature);
            }

            InspectSectionBuilder control = builder.Section("Control", "sliders", "access");
            control.Text("Player", player != null ? player.Ckey : "—");
            if (creature != null)
            {
                InspectBodies.TakeControl(control, subject, body);
            }

            InspectBodies.Transform(control, body);
            GenericInspectorKind.ObjectSection(subject, builder);
            if (creature != null)
            {
                builder.Foot.Action(GenericInspectorKind.DeleteKey, "Delete", () =>
                {
                    NpcSubSystem.ServerDespawn(creature.Actor);
                    return "Deleted " + name;
                }, danger: true).WithIcon("trash");
            }
        }

        private static void Health(InspectBuilder builder, CreatureBody creature)
        {
            NpcHealth health = creature.Actor.Health;
            bool dead = health.IsDead;
            builder.SetStatus(dead ? "Dead" : "Alive", dead ? "danger" : "ok", dead ? "skull" : "heartSolid");

            InspectSectionBuilder section = builder.Section("Health", "heartOrgan", "medical");
            string why = dead ? "Dead" : null;
            float left = 1f - health.ServerHealthLost;
            section.Meter("Health", left, InspectFormat.Number(health.ServerHealth), left < 0.5f ? "warn" : "ok");
            section.Action(HealKey, "Heal", () => health.ServerRepair(float.MaxValue) ? "Healed fully" : null,
                disabledReason: why).WithIcon("medkit").AsPrimary();
            section.Action(KillKey, "Kill", () =>
            {
                creature.Kill();
                return "Killed";
            }, danger: true, disabledReason: why).WithIcon("skull");
            InspectBodies.Remains(section, creature);
        }
    }
}
