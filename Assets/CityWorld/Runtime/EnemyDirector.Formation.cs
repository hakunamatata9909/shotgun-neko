using ShotgunNeko.Night;
using UnityEngine;

namespace ShotgunNeko.World
{
    public sealed partial class EnemyDirector
    {
        StreetPathField streetMap;
        int warningLoad, warningLimit;
        float windupCooldown, spacingCooldown;
        bool bossThreatening;

        static bool Committed(MachinePhase phase) => phase is MachinePhase.Warning or MachinePhase.Acting
            or MachinePhase.RoofWarning or MachinePhase.CutoffWarning;

        void PrepareFormation(float dt)
        {
            warningLoad = 0;
            bossThreatening = false;
            windupCooldown = Mathf.Max(0f, windupCooldown - dt);
            spacingCooldown -= dt;
            bool updateSpacing = spacingCooldown <= 0f;
            if (updateSpacing) spacingCooldown = .073f;
            foreach (var slot in slots)
            {
                if (slot.id == 0) continue;
                if (updateSpacing)
                {
                    slot.position = slot.actor.transform.position;
                    slot.separation = Vector3.zero;
                }
                if (!Committed(slot.actor.Phase)) continue;
                if (slot.Boss) bossThreatening = true;
                else warningLoad++;
            }

            // Preserve a readable opening. Later waves add angles and pressure,
            // while the compactor still gets a distinct beat for its wind-up.
            warningLimit = maxAlive <= 11 ? 2 : maxAlive <= 18 ? 3 : 4;
            if (bossThreatening) warningLimit = Mathf.Max(1, warningLimit - 2);
            if (!updateSpacing) return;
            for (int i = 0; i < slots.Count; i++)
            {
                var a = slots[i];
                if (a.id == 0) continue;
                for (int j = i + 1; j < slots.Count; j++)
                {
                    var b = slots[j];
                    if (b.id == 0) continue;
                    Vector3 delta = a.position - b.position;
                    if (Mathf.Abs(delta.y) > 1.35f) continue;
                    delta.y = 0f;
                    float range = a.Boss || b.Boss ? 2.45f : 1.59f;
                    float d2 = delta.sqrMagnitude;
                    if (d2 >= range * range) continue;
                    float d = Mathf.Sqrt(d2);
                    Vector3 normal = d > .02f ? delta / d : ((a.id & 1) == 0 ? Vector3.right : Vector3.forward);
                    Vector3 impulse = normal * Mathf.Min(1.7f, (1 - d / range) * 1.95f);
                    a.separation += impulse * (a.Boss ? .16f : 1f);
                    b.separation -= impulse * (b.Boss ? .16f : 1f);
                }
            }
        }

        void UpdatePlan(Slot slot, float dt)
        {
            var actor = slot.actor;
            if (actor.Phase == MachinePhase.Tracking)
            {
                slot.repathIn -= dt;
                Vector3 p = actor.transform.position;
                if (slot.repathIn <= 0f || slot.turn.HasValue && (slot.turn.Value - p).sqrMagnitude < 1.5f)
                {
                    slot.repathIn = .185f + (slot.id % 5) * .021f;
                    slot.turn = streetMap != null && streetMap.TryTurn(p, player.Position, slot.Boss, out var node)
                        ? node : null;
                }
            }
            else slot.turn = null;

            bool canStart = slot.Boss || (warningLoad < warningLimit && windupCooldown <= 0);
            actor.AssignApproach(slot.turn, slot.separation, travelVelocity, canStart);
        }

        void ReserveAttack(Slot slot)
        {
            if (slot.Boss)
            {
                bossThreatening = true;
                warningLimit = Mathf.Min(1, warningLimit);
                windupCooldown = .32f;
            }
            else
            {
                warningLoad++;
                windupCooldown = maxAlive <= 11 ? .195f : maxAlive <= 18 ? .144f : .112f;
            }
        }
    }
}
