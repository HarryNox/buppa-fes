using System.Collections;
using System.Collections.Generic;
using BuppaFes.Combat;
using BuppaFes.Core;
using BuppaFes.Enemies;
using BuppaFes.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BuppaFes.Tests
{
    /// <summary>
    /// M1 weapons against the real Game scene: crates drop and hand over guns, guns time out back
    /// to the machine gun, and each crate weapon does its job (cone knockback, radius blast,
    /// piercing beam, firework burst + stars).
    /// </summary>
    public class WeaponTests
    {
        Game _game;
        WeaponArsenal _arsenal;
        WeaponCrateSystem _crates;
        ProjectileSystem _projectiles;
        FpsController _controller;
        EnemySystem _enemies;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            SceneManager.LoadScene("Game");
            yield return null;
            yield return null;
            _game = Game.Instance;
            Assert.IsNotNull(_game);
            _arsenal = Object.FindAnyObjectByType<WeaponArsenal>();
            _crates = Object.FindAnyObjectByType<WeaponCrateSystem>();
            _projectiles = Object.FindAnyObjectByType<ProjectileSystem>();
            _controller = _game.PlayerController;
            _enemies = _game.Enemies;
            Assert.IsNotNull(_arsenal);
            Assert.IsNotNull(_crates);
            Assert.IsNotNull(_projectiles);
        }

        [TearDown]
        public void ResetTime()
        {
            Time.timeScale = 1f;
        }

        /// <summary>Run started, no waves, no device input, player at the origin looking down +Z.</summary>
        void StartIsolated(bool frozenEnemies = true, float enemyHp = -1f)
        {
            _game.BeginPlay();
            _game.Waves.Stop();
            _enemies.ClearAll();
            _controller.enabled = false;
            _controller.Warp(Vector3.zero, 0f);
            SwarmSettings s = _enemies.Swarm.Settings;
            if (frozenEnemies)
            {
                s.Zako.MoveSpeed = 0f;
                s.SpeedJitter = 0f;
            }
            if (enemyHp > 0f) s.Zako.MaxHp = enemyHp;
            _enemies.Swarm.Settings = s;
        }

        int Spawn(float x, float z) => _enemies.Spawn(new Vector3(x, 0f, z), 0, 0, puff: false);

        float Hp(int id) => _enemies.Swarm.IsAlive(id) ? _enemies.Swarm.Get(id).Hp : 0f;

        static IEnumerator WaitFor(System.Func<bool> condition, float realSeconds)
        {
            float end = Time.realtimeSinceStartup + realSeconds;
            while (!condition() && Time.realtimeSinceStartup < end) yield return null;
        }

        /// <summary>One trigger pull: fires exactly one shot on the next frame.</summary>
        IEnumerator Pull(Weapon w)
        {
            int before = w.ShotsFired;
            w.TriggerHeld = true;
            yield return WaitFor(() => w.ShotsFired > before, 2f);
            w.TriggerHeld = false;
            Assert.AreEqual(before + 1, w.ShotsFired, "one pull, one shot");
        }

        // ------------------------------------------------------------------ crates and timer

        [UnityTest]
        public IEnumerator KillsDropACrateThatHandsOverACrateWeapon()
        {
            StartIsolated();
            _crates.Rule.Settings = new CrateDropSettings { Chance = 1f, FirstDropKills = 0, PityKills = 0, MinInterval = 0f, MaxOnField = 3 };
            Assert.AreEqual(WeaponKind.MachineGun, _arsenal.Current);

            int id = Spawn(0f, 6f);
            _enemies.ApplyHit(id, 99f, Vector3.zero, _enemies.Swarm.AimPoint(id), Vector3.back);
            Assert.AreEqual(1, _crates.ActiveCount, "the kill dropped a crate");

            WeaponKind got = WeaponKind.MachineGun;
            _crates.Collected += (p, k) => got = k;
            yield return new WaitForSeconds(0.6f); // pops up and lands
            _controller.Warp(new Vector3(0f, 0.05f, 5.5f), 0f);
            yield return WaitFor(() => _crates.ActiveCount == 0, 2f);

            Assert.AreEqual(0, _crates.ActiveCount, "walking into it picks it up");
            Assert.AreNotEqual(WeaponKind.MachineGun, got);
            Assert.AreEqual(got, _arsenal.Current);
            Assert.IsTrue(_arsenal.CurrentWeapon.gameObject.activeInHierarchy, "its viewmodel is out");
            Assert.IsFalse(_arsenal.Get(WeaponKind.MachineGun).gameObject.activeSelf, "the machine gun is put away");
            Assert.AreEqual(_arsenal.Duration, _arsenal.Remaining, 0.2f);
            Assert.AreSame(_arsenal.CurrentWeapon, _controller.Weapon, "the trigger now drives the new gun");
        }

        [UnityTest]
        public IEnumerator AFarKillDropsItsCrateWithinReach()
        {
            StartIsolated();
            _crates.Rule.Settings = new CrateDropSettings { Chance = 1f, FirstDropKills = 0, PityKills = 0, MinInterval = 0f, MaxOnField = 3 };
            int id = Spawn(0f, 22f);
            _enemies.ApplyHit(id, 99f, Vector3.zero, _enemies.Swarm.AimPoint(id), Vector3.back);
            Assert.AreEqual(1, _crates.ActiveCount);
            int slot = -1;
            for (int c = 0; c < 64 && slot < 0; c++) if (_crates.IsAlive(c)) slot = c;
            Vector3 p = _crates.CratePosition(slot);
            Vector3 player = _controller.transform.position;
            Assert.LessOrEqual(new Vector2(p.x - player.x, p.z - player.z).magnitude, 9.01f, "lands near the player, not 22 m out in the crowd");
            Assert.Greater(p.z, player.z + 5f, "on the way to where the robot fell");
            yield return null;
        }

        [UnityTest]
        public IEnumerator CrateWeaponRunsOutWithACountdownAndTheMachineGunReturns()
        {
            StartIsolated();
            _arsenal.Duration = 4f;
            var ticks = new List<int>();
            bool expired = false;
            _arsenal.WarningTick += s => ticks.Add(s);
            _arsenal.WeaponChanged += (k, e) => expired |= e;

            _arsenal.Give(WeaponKind.Rocket);
            Assert.AreEqual(WeaponKind.Rocket, _arsenal.Current);
            yield return WaitFor(() => _arsenal.Current == WeaponKind.MachineGun, 8f);

            Assert.AreEqual(WeaponKind.MachineGun, _arsenal.Current);
            Assert.IsTrue(expired);
            CollectionAssert.AreEqual(new[] { 3, 2, 1 }, ticks, "3-2-1 warning before it runs out");
            Assert.IsTrue(_arsenal.Get(WeaponKind.MachineGun).gameObject.activeSelf);
            Assert.IsFalse(_arsenal.Get(WeaponKind.Rocket).gameObject.activeSelf);
        }

        [UnityTest]
        public IEnumerator PickingUpACrateDuringACrateWeaponSwapsAndRestartsTheTimer()
        {
            StartIsolated();
            _arsenal.Give(WeaponKind.Shotgun);
            yield return new WaitForSeconds(1f);
            Assert.Less(_arsenal.Remaining, _arsenal.Duration - 0.5f);

            _crates.Spawn(new Vector3(0f, 0f, 1f)); // lands right on the player
            yield return WaitFor(() => _crates.ActiveCount == 0, 3f);

            Assert.AreNotEqual(WeaponKind.Shotgun, _arsenal.Current, "a crate never repeats the gun in hand");
            Assert.AreNotEqual(WeaponKind.MachineGun, _arsenal.Current);
            Assert.AreEqual(_arsenal.Duration, _arsenal.Remaining, 0.2f);
            Assert.IsFalse(_arsenal.Get(WeaponKind.Shotgun).gameObject.activeSelf);
        }

        [UnityTest]
        public IEnumerator UncollectedCratesVanish()
        {
            StartIsolated();
            _controller.Warp(new Vector3(0f, 0.05f, -20f), 0f);
            _crates.Lifetime = 1.5f;
            _crates.Spawn(new Vector3(0f, 0f, 10f));
            Assert.AreEqual(1, _crates.ActiveCount);
            yield return new WaitForSeconds(1f);
            Assert.AreEqual(1, _crates.ActiveCount, "still there, blinking");
            yield return WaitFor(() => _crates.ActiveCount == 0, 3f);
            Assert.AreEqual(0, _crates.ActiveCount);
            Assert.AreEqual(WeaponKind.MachineGun, _arsenal.Current);
        }

        [UnityTest]
        public IEnumerator HeldTriggerKeepsFiringThroughTheTimeOut()
        {
            // Real input path: gamepad trigger -> FpsController -> whichever gun is held.
            InputSettings settings = InputSystem.settings;
            var oldEditor = settings.editorInputBehaviorInPlayMode;
            var oldBackground = settings.backgroundBehavior;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            Gamepad pad = InputSystem.AddDevice<Gamepad>();
            try
            {
                StartIsolated();
                _controller.enabled = true;
                _arsenal.Duration = 1.5f;
                _arsenal.Give(WeaponKind.Laser);
                var laser = (LaserGun)_arsenal.Get(WeaponKind.Laser);
                AudioSource loop = laser.GetComponent<AudioSource>();
                yield return new WaitForSeconds(0.3f); // the start click must be released first

                InputSystem.QueueStateEvent(pad, new GamepadState { rightTrigger = 1f });
                yield return WaitFor(() => laser.BeamVisible, 2f);
                Assert.IsTrue(laser.BeamVisible, "beam is on while the trigger is held");
                Assert.IsTrue(loop.isPlaying, "beam loop sound plays");

                Weapon mg = _arsenal.Get(WeaponKind.MachineGun);
                int mgShots = mg.ShotsFired;
                yield return WaitFor(() => _arsenal.Current == WeaponKind.MachineGun, 4f);
                yield return new WaitForSeconds(0.4f);

                Assert.AreEqual(WeaponKind.MachineGun, _arsenal.Current);
                Assert.Greater(mg.ShotsFired, mgShots + 2, "the machine gun takes over the held trigger at once");
                Assert.IsFalse(laser.gameObject.activeSelf);
                Assert.IsFalse(loop.isPlaying, "beam loop stops with the laser");
            }
            finally
            {
                InputSystem.QueueStateEvent(pad, new GamepadState());
                InputSystem.RemoveDevice(pad);
                settings.editorInputBehaviorInPlayMode = oldEditor;
                settings.backgroundBehavior = oldBackground;
            }
        }

        // ------------------------------------------------------------------ the four crate weapons

        [UnityTest]
        public IEnumerator ShotgunHitsTheWholeConeAndBlowsItBack()
        {
            StartIsolated(enemyHp: 100f); // tough robots, so the survivors show the knockback
            var inCone = new[] { Spawn(0f, 3f), Spawn(-0.8f, 5f), Spawn(1.2f, 7f), Spawn(0f, 10f), Spawn(-1.5f, 13f) };
            int wide = Spawn(6f, 6f);
            int behind = Spawn(0f, -5f);
            var z0 = new float[inCone.Length];
            for (int i = 0; i < inCone.Length; i++) z0[i] = _enemies.Swarm.Get(inCone[i]).Position.z;

            _arsenal.Give(WeaponKind.Shotgun);
            yield return null;
            yield return Pull(_arsenal.CurrentWeapon);
            yield return new WaitForSeconds(0.6f);

            float lastLoss = float.PositiveInfinity;
            for (int i = 0; i < inCone.Length; i++)
            {
                float loss = 100f - Hp(inCone[i]);
                Assert.Greater(loss, 1.9f, $"robot {i} in the cone is hit");
                Assert.LessOrEqual(loss, lastLoss + 1e-3f, "damage falls off with distance");
                lastLoss = loss;
                float pushed = _enemies.Swarm.Get(inCone[i]).Position.z - z0[i];
                Assert.Greater(pushed, 1.4f, $"robot {i} is blown back (moved {pushed:0.00} m)");
            }
            Assert.AreEqual(100f, Hp(wide), 1e-3f, "outside the cone is untouched");
            Assert.AreEqual(100f, Hp(behind), 1e-3f);
        }

        [UnityTest]
        public IEnumerator ShotgunOneShotClearsARankOfGrunts()
        {
            StartIsolated();
            int kills = _game.Kills;
            for (int i = -1; i <= 1; i++) Spawn(i * 1.2f, 6f);
            for (int i = -2; i <= 2; i++) Spawn(i * 0.9f, 9f);
            _arsenal.Give(WeaponKind.Shotgun);
            yield return null;
            yield return Pull(_arsenal.CurrentWeapon);
            yield return null;
            Assert.AreEqual(kills + 8, _game.Kills, "one blast takes the whole group");
        }

        [UnityTest]
        public IEnumerator RocketBlastErasesEverythingInItsRadius()
        {
            StartIsolated();
            BlastSettings blast = _projectiles.RocketBlastSettings;
            var cluster = new List<int>();
            for (int x = -2; x <= 2; x++)
            for (int z = -2; z <= 2; z++)
                if (x * x + z * z <= 8) cluster.Add(Spawn(x * 1.1f, 16f + z * 1.1f));
            int outside = Spawn(blast.Radius + 4f, 16f);
            int behindPlayer = Spawn(0f, -6f);

            var detonations = new List<(ProjectileKind kind, AreaHit result)>();
            _projectiles.Detonated += (k, p, r) => detonations.Add((k, r));

            _arsenal.Give(WeaponKind.Rocket);
            yield return null;
            yield return Pull(_arsenal.CurrentWeapon);
            yield return WaitFor(() => detonations.Count > 0, 3f);
            yield return null;

            Assert.AreEqual(1, detonations.Count);
            Assert.AreEqual(ProjectileKind.Rocket, detonations[0].kind);
            Assert.AreEqual(cluster.Count, detonations[0].result.Killed, "every robot in the blast is destroyed");
            foreach (int id in cluster) Assert.IsFalse(_enemies.Swarm.IsAlive(id));
            Assert.IsTrue(_enemies.Swarm.IsAlive(outside), "beyond the radius survives");
            Assert.IsTrue(_enemies.Swarm.IsAlive(behindPlayer));
        }

        [UnityTest]
        public IEnumerator RocketDamageFallsOffFromTheCenter()
        {
            StartIsolated(enemyHp: 100f);
            BlastSettings blast = _projectiles.RocketBlastSettings;
            int center = Spawn(0f, 18f);
            int mid = Spawn(2.6f, 18.5f);
            int edge = Spawn(blast.Radius, 18f);

            _arsenal.Give(WeaponKind.Rocket);
            yield return null;
            yield return Pull(_arsenal.CurrentWeapon);
            yield return WaitFor(() => Hp(center) < 100f, 3f);

            float c = 100f - Hp(center), m = 100f - Hp(mid), e = 100f - Hp(edge);
            Assert.AreEqual(blast.CenterDamage, c, 0.6f, "direct hit takes full damage");
            Assert.Greater(c, m);
            Assert.Greater(m, e);
            Assert.GreaterOrEqual(e, blast.EdgeDamage - 1e-3f, "even the edge takes at least edge damage");
        }

        [UnityTest]
        public IEnumerator LaserPiercesTheWholeLine()
        {
            StartIsolated(enemyHp: 100f);
            var line = new[] { Spawn(0f, 4f), Spawn(0.3f, 7f), Spawn(-0.3f, 10f), Spawn(0f, 13f), Spawn(0.2f, 17f), Spawn(0f, 22f) };
            int side = Spawn(4f, 10f);

            _arsenal.Give(WeaponKind.Laser);
            var laser = (LaserGun)_arsenal.CurrentWeapon;
            yield return null;
            int shots = laser.ShotsFired;
            laser.TriggerHeld = true;
            yield return WaitFor(() => laser.ShotsFired >= shots + 5, 3f);
            laser.TriggerHeld = false;
            int ticks = laser.ShotsFired - shots;

            float expected = ticks * laser.DamagePerTick;
            foreach (int id in line)
                Assert.AreEqual(expected, 100f - Hp(id), 1e-3f, "every robot on the line takes every tick");
            Assert.AreEqual(100f, Hp(side), 1e-3f, "off the line is untouched");
        }

        [UnityTest]
        public IEnumerator LaserMowsDownARowOfGrunts()
        {
            StartIsolated();
            var line = new List<int>();
            for (int i = 0; i < 8; i++) line.Add(Spawn(0f, 3f + i * 2f));
            int kills = _game.Kills;

            _arsenal.Give(WeaponKind.Laser);
            Weapon laser = _arsenal.CurrentWeapon;
            yield return null;
            laser.TriggerHeld = true;
            yield return WaitFor(() => _game.Kills >= kills + line.Count, 3f);
            laser.TriggerHeld = false;
            Assert.AreEqual(kills + line.Count, _game.Kills);
        }

        [UnityTest]
        public IEnumerator HanabiBurstsAndItsStarsCatchTheRobotsAround()
        {
            StartIsolated(enemyHp: 100f);
            BlastSettings burst = _projectiles.HanabiBlastSettings;
            Vector3 c = new Vector3(0f, 0f, 14f);
            int center = Spawn(c.x, c.z);
            // A ring just outside the burst itself: only the stars reach these. The side facing the
            // player is left open so the shell's path to the center is clear.
            var ring = new List<int>();
            float r = burst.Radius + _enemies.Swarm.Settings.Zako.HitRadius + 0.6f;
            for (int k = 0; k < 8; k++)
            {
                if (k == 6) continue; // angle 270 deg = toward the player (-Z)
                float a = k * Mathf.PI / 4f;
                ring.Add(Spawn(c.x + Mathf.Cos(a) * r, c.z + Mathf.Sin(a) * r));
            }
            int far = Spawn(c.x + 14f, c.z);

            int stars = 0;
            AreaHit main = default;
            _projectiles.Detonated += (k, p, res) =>
            {
                if (k == ProjectileKind.HanabiStar) stars++;
                else if (k == ProjectileKind.HanabiShell) main = res;
            };

            _arsenal.Give(WeaponKind.Hanabi);
            yield return null;
            yield return Pull(_arsenal.CurrentWeapon);
            yield return WaitFor(() => stars >= 8 && _projectiles.ActiveCount == 0, 4f);

            Assert.Greater(main.Hit, 0, "the shell burst at the crowd");
            Assert.Less(Hp(center), 100f - burst.EdgeDamage, "the robot it hit takes the burst");
            Assert.GreaterOrEqual(stars, 8, "the burst throws its stars");
            int caught = 0;
            foreach (int id in ring) if (Hp(id) < 100f) caught++;
            Assert.GreaterOrEqual(caught, ring.Count - 1, $"stars catch the ring around the burst ({caught}/{ring.Count})");
            Assert.AreEqual(100f, Hp(far), 1e-3f, "far away is untouched");
        }

        [UnityTest]
        public IEnumerator HanabiFiredAtTheSkyBurstsOverhead()
        {
            StartIsolated();
            Vector3 burstAt = Vector3.zero;
            _projectiles.Detonated += (k, p, res) => { if (k == ProjectileKind.HanabiShell) burstAt = p; };
            _arsenal.Give(WeaponKind.Hanabi);
            Weapon hanabi = _arsenal.CurrentWeapon;
            Transform pivot = Camera.main.transform.parent.parent; // CameraPivot (pitch); the controller is off
            pivot.localRotation = Quaternion.Euler(-60f, 0f, 0f);
            yield return null;
            yield return Pull(hanabi);
            yield return WaitFor(() => burstAt != Vector3.zero, 3f);
            Assert.Greater(burstAt.y, 10f, "air burst high above the plaza");
        }

        [UnityTest]
        public IEnumerator ShotsInFlightStillLandAfterTheWeaponRunsOut()
        {
            StartIsolated();
            int target = Spawn(0f, 24f);
            _arsenal.Duration = 0.3f;
            _arsenal.Give(WeaponKind.Rocket);
            yield return null;
            yield return Pull(_arsenal.CurrentWeapon);
            yield return WaitFor(() => _arsenal.Current == WeaponKind.MachineGun, 2f);
            Assert.AreEqual(WeaponKind.MachineGun, _arsenal.Current);
            yield return WaitFor(() => !_enemies.Swarm.IsAlive(target), 2f);
            Assert.IsFalse(_enemies.Swarm.IsAlive(target), "the rocket already in the air still hits");
        }

        [UnityTest]
        public IEnumerator EveryWeaponFiresSafelyWithNoEnemies()
        {
            StartIsolated();
            foreach (WeaponKind kind in new[] { WeaponKind.MachineGun, WeaponKind.Shotgun, WeaponKind.Rocket, WeaponKind.Laser, WeaponKind.Hanabi })
            {
                if (kind == WeaponKind.MachineGun) _arsenal.Loadout.Reset();
                else _arsenal.Give(kind);
                Weapon w = _arsenal.CurrentWeapon;
                int shots = w.ShotsFired;
                w.TriggerHeld = true;
                yield return new WaitForSeconds(0.7f);
                w.TriggerHeld = false;
                Assert.Greater(w.ShotsFired, shots, $"{kind} fires");
            }
            yield return WaitFor(() => _projectiles.ActiveCount == 0, 4f);
            Assert.AreEqual(0, _projectiles.ActiveCount, "every projectile ends");
            Assert.AreEqual(0, _game.Kills);
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator EveryViewmodelUsesItsModelsMuzzleAndEject()
        {
            StartIsolated();
            yield return null;
            foreach (WeaponKind kind in new[] { WeaponKind.MachineGun, WeaponKind.Shotgun, WeaponKind.Rocket, WeaponKind.Laser, WeaponKind.Hanabi })
            {
                Weapon w = _arsenal.Get(kind);
                Assert.IsNotNull(w, kind.ToString());
                Assert.AreEqual("Muzzle", w.Muzzle.name, kind.ToString());
                Assert.AreEqual("Eject", w.EjectionPort.name, kind.ToString());
                Assert.IsTrue(w.Muzzle.IsChildOf(w.transform));
                Assert.IsTrue(w.EjectionPort.IsChildOf(w.transform));
                Assert.IsNotNull(w.Muzzle.GetComponentInChildren<MuzzleFlash>(true), $"{kind} flash sits on the muzzle");
                Assert.Greater(w.GetComponentsInChildren<MeshRenderer>(true).Length, 1, $"{kind} has its model");
            }
        }
    }
}
