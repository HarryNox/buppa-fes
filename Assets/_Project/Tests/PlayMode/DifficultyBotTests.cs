using System.Collections;
using System.IO;
using System.Text;
using BuppaFes.Combat;
using BuppaFes.Core;
using BuppaFes.Enemies;
using BuppaFes.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BuppaFes.Tests
{
    /// <summary>
    /// Balance probe, not a regular test: a bot plays full runs with the machine gun and reports how far
    /// it gets. It turns at a human-ish rate toward the nearest robot, holds the trigger and backs away
    /// from whatever is closing in. Results go to the console and Logs/balance.txt.
    /// Run with: unity command test run --mode playmode --include-explicit true --filter DifficultyBot
    /// </summary>
    [Explicit, Category("Balance")]
    public class DifficultyBotTests
    {
        const int Runs = 8;
        const float MaxRunSeconds = 900f;
        const float TurnRate = 300f;      // deg/s
        const float AimJitter = 1.2f;     // deg
        const float MoveSpeedScale = 0.9f;

        [UnityTest]
        [Timeout(3600000)]
        public IEnumerator DifficultyBotPlaysFullRuns()
        {
            var report = new StringBuilder();
            report.AppendLine($"# difficulty bot  {System.DateTime.Now:yyyy-MM-dd HH:mm}");
            float totalTime = 0f;

            for (int run = 0; run < Runs; run++)
            {
                SceneManager.LoadScene("Game");
                yield return null;
                yield return null;

                Random.InitState(1000 + run * 7919);
                Game game = Game.Instance;
                MachineGun gun = Object.FindAnyObjectByType<MachineGun>();
                FpsController controller = game.PlayerController;
                CharacterController cc = controller.GetComponent<CharacterController>();
                Transform pivot = controller.transform.Find("CameraPivot");
                controller.enabled = false;

                int bossesKilled = 0, bossesMet = 0;
                game.Enemies.BossDefeated += _ => bossesKilled++;
                game.Waves.BossIncoming += _ => bossesMet++;
                var damageByKind = new float[EnemyKinds.Count];
                game.PlayerHealth.Hurt += (amount, dir) =>
                    damageByKind[(int)NearestKind(game.Enemies.Swarm, controller.transform.position + dir * 2f)] += amount;

                Time.captureDeltaTime = 1f / 60f;
                game.BeginPlay();
                float yaw = controller.transform.eulerAngles.y, pitch = 0f;
                float clock = 0f, lastWaveAt = 0f;
                int lastWave = 0;
                var waveTimes = new StringBuilder();
                Vector3 strafe = Vector3.right;
                float strafeTimer = 0f;

                while (game.State == GameState.Playing && clock < MaxRunSeconds)
                {
                    // Player-experienced time: one fixed 1/60 s step per frame, hit-stop freezes included.
                    clock += Time.captureDeltaTime;
                    if (game.Waves.Wave != lastWave)
                    {
                        if (lastWave > 0) waveTimes.Append($" w{lastWave}:{clock - lastWaveAt:0}s");
                        lastWave = game.Waves.Wave;
                        lastWaveAt = clock;
                    }

                    Steer(game, controller, cc, pivot, ref yaw, ref pitch, ref strafe, ref strafeTimer, Time.deltaTime);
                    gun.TriggerHeld = true;
                    yield return null;
                }

                gun.TriggerHeld = false;
                Time.captureDeltaTime = 0f;
                totalTime += clock;
                string line = $"run {run + 1}: {(game.State == GameState.GameOver ? "died" : "timeout")} at {clock / 60f:0.00} min, " +
                              $"wave {game.Waves.Wave}, kills {game.Kills}, bosses {bossesKilled}/{bossesMet}, game time {game.PlayTime / 60f:0.00} min, " +
                              $"damage zako/dash/deka/boss {damageByKind[0]:0}/{damageByKind[1]:0}/{damageByKind[2]:0}/{damageByKind[3]:0} |{waveTimes}";
                Debug.Log("[Balance] " + line);
                report.AppendLine(line);
                Time.timeScale = 1f;
            }

            report.AppendLine($"mean {totalTime / Runs / 60f:0.00} min");
            Debug.Log("[Balance] " + report);
            Directory.CreateDirectory("Logs");
            File.AppendAllText(Path.Combine("Logs", "balance.txt"), report + "\n");
            Assert.Pass(report.ToString());
        }

        static EnemyKind NearestKind(EnemySwarm swarm, Vector3 source)
        {
            EnemyKind kind = EnemyKind.Zako;
            float best = float.MaxValue;
            for (int i = 0; i < swarm.AliveCount; i++)
            {
                EnemyState s = swarm.Get(swarm.ActiveId(i));
                float d = (s.Position - source).sqrMagnitude;
                if (d < best)
                {
                    best = d;
                    kind = s.Kind;
                }
            }
            return kind;
        }

        static void Steer(Game game, FpsController controller, CharacterController cc, Transform pivot,
            ref float yaw, ref float pitch, ref Vector3 strafe, ref float strafeTimer, float dt)
        {
            EnemySwarm swarm = game.Enemies.Swarm;
            Vector3 me = controller.transform.position;
            Vector3 eye = pivot.position;

            int target = -1;
            float best = float.MaxValue;
            Vector3 flee = Vector3.zero;
            for (int i = 0; i < swarm.AliveCount; i++)
            {
                int id = swarm.ActiveId(i);
                EnemyState s = swarm.Get(id);
                if (s.Mode == EnemyMode.Drop) continue;
                Vector3 d = s.Position - me;
                d.y = 0f;
                float dist = d.magnitude;
                float reach = 7f + swarm.Settings.Stats(s.Kind).BodyRadius;
                if (dist < reach && dist > 1e-3f) flee -= d / dist * (reach - dist) / reach;
                // Prefer what is closest, with a nudge toward whatever is charging.
                float score = dist - swarm.Settings.Stats(s.Kind).BodyRadius - (s.Mode == EnemyMode.Charge ? 4f : 0f);
                if (score < best)
                {
                    best = score;
                    target = id;
                }
            }

            if (target >= 0)
            {
                Vector3 to = swarm.AimPoint(target) - eye;
                float wantYaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg + Random.Range(-AimJitter, AimJitter);
                float wantPitch = -Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg + Random.Range(-AimJitter, AimJitter);
                yaw = Mathf.MoveTowardsAngle(yaw, wantYaw, TurnRate * dt);
                pitch = Mathf.MoveTowards(pitch, Mathf.Clamp(wantPitch, -80f, 80f), TurnRate * dt);
            }
            controller.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            pivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);

            // Kite: back off from the pressure, circle-strafe, stay off the fence.
            strafeTimer -= dt;
            if (strafeTimer <= 0f)
            {
                strafeTimer = Random.Range(1.5f, 3.5f);
                strafe = Random.value < 0.5f ? Vector3.right : Vector3.left;
            }
            Vector3 flat = new Vector3(me.x, 0f, me.z);
            Vector3 move = flee * 2f + controller.transform.rotation * strafe * 0.35f;
            float r = flat.magnitude;
            if (r > 17f) move -= flat / r * (r - 17f) * 0.5f;
            if (move.sqrMagnitude > 1f) move.Normalize();
            if (cc != null && cc.enabled) cc.Move((move * 8f * MoveSpeedScale + Vector3.down * 2f) * dt);
        }
    }
}
