using System.Collections;
using System.IO;
using System.Text;
using BuppaFes.Combat;
using BuppaFes.Core;
using BuppaFes.Enemies;
using BuppaFes.Festival;
using BuppaFes.Scoring;
using BuppaFes.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BuppaFes.Tests
{
    /// <summary>
    /// Balance probe, not a regular test: a bot plays full runs and reports how far it gets. It turns
    /// at a human-ish rate toward the nearest robot, holds the trigger of whatever weapon it has,
    /// backs away from whatever is closing in, walks over to weapon crates when it is safe, and fires
    /// the matsuri bomb when the gauge is full and it is in trouble. Fever happens on its own.
    /// Unlike a person it would see all around it, so by default it only notices robots inside a
    /// cone in front of it (about the middle of a 16:9 screen) or close enough to hear; with nothing
    /// in view it turns toward the nearest robot it knows of, or toward where it was last hit from.
    /// Results go to the console and Logs/balance.txt.
    /// Run with: unity command test run --mode playmode --include-explicit true --filter DifficultyBot
    /// </summary>
    [Explicit, Category("Balance")]
    public class DifficultyBotTests
    {
        const int Runs = 12;
        const float MaxRunSeconds = 900f;
        const float TurnRate = 300f;      // deg/s
        const float AimJitter = 1.2f;     // deg
        const float MoveSpeedScale = 0.9f;
        const float ViewHalfAngle = 50f;  // deg; the camera shows about +-55 at 16:9
        const float HearRadius = 5f;      // m; closer than this is noticed even from behind
        /// <summary>Measure the balance values as they were before M3 (no early-wave grace or late ramp, chargers on boss waves, boss hits on touch, 0.35 s invulnerability). The hit-stop interval and the gate entry speed stay as they are now.</summary>
        static readonly bool LegacyBalance = false;

        sealed class MemoryScores : IScoreStorage
        {
            readonly System.Collections.Generic.Dictionary<string, int> _values = new System.Collections.Generic.Dictionary<string, int>();
            public bool HasKey(string key) => _values.ContainsKey(key);
            public int GetInt(string key, int fallback) => _values.TryGetValue(key, out int v) ? v : fallback;
            public void SetInt(string key, int value) => _values[key] = value;
            public void Save() { }
        }

        int _oldFrameRate, _oldVSync;

        [SetUp]
        public void SetUp()
        {
            // Run the simulation as fast as the machine allows: the game time is fixed per frame anyway.
            _oldFrameRate = Application.targetFrameRate;
            _oldVSync = QualitySettings.vSyncCount;
            Application.targetFrameRate = -1;
            QualitySettings.vSyncCount = 0;
        }

        [TearDown]
        public void TearDown()
        {
            Application.targetFrameRate = _oldFrameRate;
            QualitySettings.vSyncCount = _oldVSync;
            Time.captureDeltaTime = 0f;
            Time.timeScale = 1f;
            FestivalDirector.StorageOverride = null;
        }

        [UnityTest]
        [Timeout(3600000)]
        public IEnumerator DifficultyBotPlaysFullRuns()
        {
            var report = new StringBuilder();
            report.AppendLine($"# difficulty bot  {System.DateTime.Now:yyyy-MM-dd HH:mm}");
            float totalTime = 0f, minTime = float.MaxValue, maxTime = 0f;
            FestivalDirector.StorageOverride = new MemoryScores(); // never touch the real high score

            for (int run = 0; run < Runs; run++)
            {
                SceneManager.LoadScene("Game");
                yield return null;
                yield return null;

                Random.InitState(1000 + run * 7919);
                Game game = Game.Instance;
                WeaponArsenal arsenal = Object.FindAnyObjectByType<WeaponArsenal>();
                WeaponCrateSystem crates = Object.FindAnyObjectByType<WeaponCrateSystem>();
                FestivalDirector festival = FestivalDirector.Instance;
                int pickups = 0, bombs = 0;
                if (crates != null) crates.Collected += (_, __) => pickups++;
                FpsController controller = game.PlayerController;
                CharacterController cc = controller.GetComponent<CharacterController>();
                Transform pivot = controller.transform.Find("CameraPivot");
                controller.enabled = false;
                // Nobody watches: skip drawing the world (the rules never read the renderer). About 4x faster.
                foreach (Camera cam in Object.FindObjectsByType<Camera>()) cam.enabled = false;
                var wall = System.Diagnostics.Stopwatch.StartNew();

                int bossesKilled = 0, bossesMet = 0;
                game.Enemies.BossDefeated += _ => bossesKilled++;
                game.Waves.BossIncoming += _ => bossesMet++;
                var damageByKind = new float[EnemyKinds.Count];
                EnemyKind lastHitBy = EnemyKind.Zako;
                Vector3 lastHurtDir = Vector3.zero;
                float lastHurtAt = -10f;
                game.PlayerHealth.Hurt += (amount, dir) =>
                {
                    lastHitBy = NearestKind(game.Enemies.Swarm, controller.transform.position + dir * 2f);
                    damageByKind[(int)lastHitBy] += amount;
                    lastHurtDir = dir;
                    lastHurtAt = Time.time;
                };

                if (LegacyBalance) UseLegacyBalance(game);
                Time.captureDeltaTime = 1f / 60f;
                game.BeginPlay();
                float yaw = controller.transform.eulerAngles.y, pitch = 0f;
                float clock = 0f, lastWaveAt = 0f;
                int lastWave = 0;
                var waveTimes = new StringBuilder();
                Vector3 strafe = Vector3.right;
                float strafeTimer = 0f;

                int lastKills = 0;
                float lastKillAt = 0f;
                string stall = "";
                while (game.State == GameState.Playing && clock < MaxRunSeconds)
                {
                    if (game.Kills != lastKills)
                    {
                        lastKills = game.Kills;
                        lastKillAt = clock;
                    }
                    else if (clock - lastKillAt > 60f && game.Waves.Director.Phase == BuppaFes.Waves.WavePhase.Active)
                    {
                        // Nothing has died for a minute: something can't be reached. Say what and stop.
                        stall = DescribeStall(game);
                        Debug.LogWarning("[Balance] stalled: " + stall);
                        break;
                    }
                    // Player-experienced time: one fixed 1/60 s step per frame, hit-stop freezes included.
                    clock += Time.captureDeltaTime;
                    if (game.Waves.Wave != lastWave)
                    {
                        if (lastWave > 0) waveTimes.Append($" w{lastWave}:{clock - lastWaveAt:0}s");
                        lastWave = game.Waves.Wave;
                        lastWaveAt = clock;
                    }

                    Vector3 hurtDir = Time.time - lastHurtAt < 1.5f ? lastHurtDir : Vector3.zero;
                    Steer(game, crates, controller, cc, pivot, hurtDir, ref yaw, ref pitch, ref strafe, ref strafeTimer, Time.deltaTime);
                    HoldTrigger(arsenal, true);
                    if (festival != null && festival.Meter.Gauge01 >= 1f && !festival.Bomb.IsActive &&
                        (game.PlayerHealth.Current < 50f || BombStrike.CountTargets(game.Enemies) >= 45) && festival.TryBomb())
                        bombs++;
                    yield return null;
                }

                HoldTrigger(arsenal, false);
                Time.captureDeltaTime = 0f;
                totalTime += clock;
                minTime = Mathf.Min(minTime, clock);
                maxTime = Mathf.Max(maxTime, clock);
                int fevers = festival != null ? festival.Meter.FeverCount : 0;
                string line = $"run {run + 1}: {(game.State == GameState.GameOver ? "died" : stall.Length > 0 ? "STALLED" : "timeout")} at {clock / 60f:0.00} min, " +
                              $"wave {game.Waves.Wave}, kills {game.Kills}, bosses {bossesKilled}/{bossesMet}, crates {pickups}, bombs {bombs}, fevers {fevers}, " +
                              $"game time {game.PlayTime / 60f:0.00} min, killed by {lastHitBy}, wall {wall.Elapsed.TotalSeconds:0}s, " +
                              $"damage zako/dash/deka/boss {damageByKind[0]:0}/{damageByKind[1]:0}/{damageByKind[2]:0}/{damageByKind[3]:0} |{waveTimes}";
                Debug.Log("[Balance] " + line);
                report.AppendLine(line);
                if (stall.Length > 0) report.AppendLine("  " + stall);
                Time.timeScale = 1f;
            }

            report.AppendLine($"{(LegacyBalance ? "legacy balance, " : "")}mean {totalTime / Runs / 60f:0.00} min, min {minTime / 60f:0.00}, max {maxTime / 60f:0.00} ({Runs} runs, view cone +-{ViewHalfAngle:0} deg, hearing {HearRadius:0} m)");
            Debug.Log("[Balance] " + report);
            Directory.CreateDirectory("Logs");
            File.AppendAllText(Path.Combine("Logs", "balance.txt"), report + "\n");
            Assert.Pass(report.ToString());
        }

        static string DescribeStall(Game game)
        {
            EnemySwarm swarm = game.Enemies.Swarm;
            var d = game.Waves.Director;
            var sb = new StringBuilder();
            sb.Append($"wave {d.Wave} spawned {d.SpawnedThisWave}/{d.TotalThisWave} killed {d.KilledThisWave}, alive {swarm.AliveCount}, player {game.PlayerController.transform.position}");
            for (int i = 0; i < swarm.AliveCount && i < 12; i++)
            {
                EnemyState s = swarm.Get(swarm.ActiveId(i));
                sb.Append($" | {s.Kind} at {s.Position} (r {new Vector2(s.Position.x, s.Position.z).magnitude:0.0}) {s.Mode}{(s.Entering ? " entering" : "")} hp {s.Hp:0.#} tag {s.Tag} v {s.Velocity}");
            }
            return sb.ToString();
        }

        static void UseLegacyBalance(Game game)
        {
            var w = game.Waves.Director.Settings;
            w.EarlyWaves = 0;
            w.LateFromWave = 0; // also turns the late heal cut off
            w.MaxDamageScale = 3f;
            w.BossWaveDashCut = 0f;
            typeof(BuppaFes.Waves.WaveDirector)
                .GetField("<Settings>k__BackingField", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .SetValue(game.Waves.Director, w);
            game.Enemies.Swarm.Settings.BossSlamReach = 0f;
            game.Enemies.Swarm.Settings.BossSlamWindup = 0f;
            game.Enemies.Swarm.Settings.BossSlamRange = 0f;
            game.Enemies.Swarm.Settings.BossSlamRecover = 0f;
            typeof(PlayerHealth)
                .GetField("invulnerability", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .SetValue(game.PlayerHealth, 0.35f);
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

        static void HoldTrigger(WeaponArsenal arsenal, bool held)
        {
            if (arsenal == null) return;
            Weapon current = arsenal.CurrentWeapon;
            foreach (WeaponKind kind in System.Enum.GetValues(typeof(WeaponKind)))
            {
                Weapon w = arsenal.Get(kind);
                if (w != null) w.TriggerHeld = held && w == current;
            }
        }

        static void Steer(Game game, WeaponCrateSystem crates, FpsController controller, CharacterController cc, Transform pivot,
            Vector3 hurtDir, ref float yaw, ref float pitch, ref Vector3 strafe, ref float strafeTimer, float dt)
        {
            EnemySwarm swarm = game.Enemies.Swarm;
            Vector3 me = controller.transform.position;
            Vector3 eye = pivot.position;

            int target = -1, unseen = -1;
            float best = float.MaxValue, bestUnseen = float.MaxValue;
            Vector3 flee = Vector3.zero;
            Vector3 facing = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            for (int i = 0; i < swarm.AliveCount; i++)
            {
                int id = swarm.ActiveId(i);
                EnemyState s = swarm.Get(id);
                if (s.Mode == EnemyMode.Drop) continue;
                Vector3 d = s.Position - me;
                d.y = 0f;
                float dist = d.magnitude;
                bool noticed = dist < HearRadius + swarm.Settings.Stats(s.Kind).BodyRadius ||
                               Vector3.Angle(facing, d) < ViewHalfAngle + Mathf.Atan2(swarm.Settings.Stats(s.Kind).BodyRadius, Mathf.Max(dist, 0.1f)) * Mathf.Rad2Deg;
                if (!noticed)
                {
                    // Out of sight: only good for deciding which way to turn when nothing is in view.
                    if (dist < bestUnseen)
                    {
                        bestUnseen = dist;
                        unseen = id;
                    }
                    continue;
                }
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

            if (target < 0 && hurtDir.sqrMagnitude > 0.01f)
            {
                // Just got hit from somewhere off screen: turn toward it.
                yaw = Mathf.MoveTowardsAngle(yaw, Mathf.Atan2(hurtDir.x, hurtDir.z) * Mathf.Rad2Deg, TurnRate * dt);
            }
            else if (target < 0 && unseen >= 0)
            {
                Vector3 to = swarm.Get(unseen).Position - me;
                yaw = Mathf.MoveTowardsAngle(yaw, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, TurnRate * dt);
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
            // A crate nearby and nothing breathing down our neck: go and grab it.
            if (crates != null && flee.sqrMagnitude < 0.15f)
            {
                float bestCrate = 14f * 14f;
                Vector3 goal = Vector3.zero;
                bool found = false;
                for (int c = 0; c < 64; c++)
                {
                    if (!crates.IsAlive(c)) continue;
                    Vector3 d = crates.CratePosition(c) - me;
                    d.y = 0f;
                    if (d.sqrMagnitude < bestCrate)
                    {
                        bestCrate = d.sqrMagnitude;
                        goal = d;
                        found = true;
                    }
                }
                if (found) move = goal.normalized + flee * 2f;
            }
            float r = flat.magnitude;
            if (r > 17f) move -= flat / r * (r - 17f) * 0.5f;
            if (move.sqrMagnitude > 1f) move.Normalize();
            if (cc != null && cc.enabled) cc.Move((move * 8f * MoveSpeedScale + Vector3.down * 2f) * dt);
        }
    }
}
