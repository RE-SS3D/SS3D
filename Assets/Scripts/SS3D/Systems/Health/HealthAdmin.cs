namespace SS3D.Systems.Health
{
    /// <summary>
    /// Server: whole-body health edits for admin tools (the admin inspector): a full heal, and brute and burn read and set as
    /// totals over the zones. Everything goes through <see cref="HumanHealthController"/>'s own calls.
    /// </summary>
    public static class HealthAdmin
    {
        /// <summary>Heals more than any zone can hold.</summary>
        private const float FullHeal = 999f;

        /// <summary>Every zone treated and its bleeding stopped, blood, oxygen and toxin reset, every organ restored, the stomach and blood emptied, sight and hearing back.</summary>
        public static void ServerHealAll(HumanHealthController health)
        {
            for (int i = 0; i < HealthConstants.ZoneCount; i++)
            {
                health.ApplyTreatment((BodyZone)i, FullHeal, FullHeal, stopBleeding: true);
            }

            health.RestoreSystemicPools();
            health.RestoreOrgans();
            if (health.TryGetComponent(out BodyReagents reagents))
            {
                reagents.ServerClear();
            }

            if (health.TryGetComponent(out SensesModifier senses))
            {
                senses.ServerClear();
            }
        }

        /// <summary>Brute (or <paramref name="burn"/>) summed over the zones.</summary>
        public static float Total(HumanHealthController health, bool burn)
        {
            HealthDebugDetail detail = health.DebugDetail;
            float total = 0f;
            for (int i = 0; i < HealthConstants.ZoneCount; i++)
            {
                ZoneDamageState zone = detail.GetZone((BodyZone)i);
                total += burn ? zone.Burn : zone.Brute;
            }

            return total;
        }

        /// <summary>
        /// Sets the brute (or <paramref name="burn"/>) total. Lowering it heals every zone by the same share of what it has;
        /// raising it adds the difference to the chest. False, changing nothing, when the rise is refused (an invincible body).
        /// </summary>
        public static bool ServerSetTotal(HumanHealthController health, bool burn, float total)
        {
            float current = Total(health, burn);
            if (total > current)
            {
                float rise = total - current;
                health.ApplyDamage(BodyZone.Chest, burn ? 0f : rise, burn ? rise : 0f);
                return Total(health, burn) > current;
            }

            if (current <= 0f)
            {
                return true;
            }

            float share = 1f - (total / current);
            HealthDebugDetail detail = health.DebugDetail;
            for (int i = 0; i < HealthConstants.ZoneCount; i++)
            {
                ZoneDamageState zone = detail.GetZone((BodyZone)i);
                float heal = (burn ? zone.Burn : zone.Brute) * share;
                if (heal > 0f)
                {
                    health.ApplyTreatment((BodyZone)i, burn ? 0f : heal, burn ? heal : 0f);
                }
            }

            return true;
        }
    }
}
