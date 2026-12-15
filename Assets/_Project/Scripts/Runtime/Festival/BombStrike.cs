using BuppaFes.Enemies;
using UnityEngine;

namespace BuppaFes.Festival
{
    /// <summary>
    /// The matsuri bomb's damage, in one place, on top of the enemy side's mass-damage API.
    /// A strike is a blast front expanding over the ground from the player
    /// (<see cref="EnemySystem.Sweep"/>): every enemy on the ground is hit once as the front reaches
    /// it and blown outward. Regular robots die (1000 damage by default); a boss loses
    /// <see cref="EnemySystem.BossMassDamageFraction"/> of its full health, so one bomb never
    /// finishes a fresh boss. A boss still falling from the sky is not hit.
    /// </summary>
    public static class BombStrike
    {
        /// <summary>Open a new strike. Returns its id for <see cref="Advance"/>.</summary>
        public static int Begin(EnemySystem enemies) => enemies != null ? enemies.BeginStrike() : 0;

        /// <summary>How many enemies the bomb can hit right now (all on the ground).</summary>
        public static int CountTargets(EnemySystem enemies)
        {
            if (enemies == null) return 0;
            EnemySwarm swarm = enemies.Swarm;
            int n = 0;
            for (int i = 0; i < swarm.AliveCount; i++)
                if (swarm.Get(swarm.ActiveId(i)).Mode != EnemyMode.Drop) n++;
            return n;
        }

        /// <summary>Move the front to <paramref name="radius"/> and hit whatever it newly covers.</summary>
        public static AreaHit Advance(EnemySystem enemies, int strike, Vector3 center, float radius, float damage, float push) =>
            enemies != null ? enemies.Sweep(strike, center, radius, damage, push) : default;
    }
}
