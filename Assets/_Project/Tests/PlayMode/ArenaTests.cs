using System.Collections;
using BuppaFes.Arena;
using BuppaFes.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BuppaFes.Tests
{
    /// <summary>
    /// The production arena in the Game scene: the art and the markers are there, the player stays
    /// inside the boundary whichever way they run or jump, walks out to the gates without snagging,
    /// and the boundary never stops a shot.
    /// </summary>
    public class ArenaTests
    {
        Game _game;
        ArenaLayout _layout;
        CharacterController _cc;

        const float Gravity = 26f;
        const float Speed = 8f;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            SceneManager.LoadScene("Game");
            yield return null;
            yield return null;
            _game = Game.Instance;
            _layout = ArenaLayout.Instance;
            Assert.IsNotNull(_layout, "the Game scene has an ArenaLayout");
            _game.BeginPlay();
            _game.Waves.Stop();
            _game.Enemies.ClearAll();
            _game.PlayerController.enabled = false; // drive the character directly
            _cc = _game.PlayerController.GetComponent<CharacterController>();
            Physics.SyncTransforms();
        }

        [TearDown]
        public void ResetTime() => Time.timeScale = 1f;

        [Test]
        public void ProductionArtAndMarkersArePresent()
        {
            Assert.IsNotNull(GameObject.Find("Arena/Arena_Ground"));
            Assert.IsNotNull(GameObject.Find("Arena/Arena_Sky"));
            for (int i = 0; i < 8; i++) Assert.IsNotNull(GameObject.Find($"Arena/Arena_Sector_{i:00}"));

            Assert.AreEqual(8, _layout.GateCount);
            Assert.AreEqual(8, _layout.SpawnCount);
            for (int i = 0; i < 8; i++)
            {
                Pose s = _layout.Spawn(i);
                Assert.AreEqual(46f, new Vector2(s.position.x, s.position.z).magnitude, 0.1f, $"spawn {i} radius");
                Vector3 toCentre = -new Vector3(s.position.x, 0f, s.position.z).normalized;
                Assert.Greater(Vector3.Dot(s.forward, toCentre), 0.99f, $"spawn {i} faces the plaza");
                Assert.AreEqual(31.1f, new Vector2(_layout.Gate(i).position.x, _layout.Gate(i).position.z).magnitude, 0.1f, $"gate {i} radius");
            }
            Assert.AreEqual(4, _layout.NearestSpawn(-90f + 180f), "the spawn towards +X");
            Assert.Less(_layout.PlayerStart.position.magnitude, 0.01f, "player starts in the centre");
        }

        [UnityTest]
        public IEnumerator RunningOutEveryWayStopsAtTheBoundary([Values(0f, 22.5f, 45f, 67.5f, 90f, 135f, 180f, 202.5f, 270f, 315f)] float degrees)
        {
            Warp(Vector3.zero);
            yield return null;
            Vector3 dir = Direction(degrees);
            float maxR = Run(dir, 7f, jumpEvery: 0.6f);
            Assert.Less(maxR, _layout.BoundaryRadius, $"escaped at {degrees}°");
            yield return null;
        }

        [UnityTest]
        public IEnumerator WalkingThroughAGateReachesTheGateWithoutSnagging([Values(0, 1, 2, 3, 4, 5, 6, 7)] int gate)
        {
            Warp(Vector3.zero);
            yield return null;
            Vector3 g = _layout.Gate(gate).position;
            Vector3 dir = new Vector3(g.x, 0f, g.z).normalized;
            float maxR = Run(dir, 6f, jumpEvery: 0f);
            Assert.Greater(maxR, 32.2f, $"stopped short of gate {gate} (snagged at r = {maxR:F2})");
            Assert.Less(maxR, _layout.BoundaryRadius);
            yield return null;
        }

        [UnityTest]
        public IEnumerator JumpingOffAStallRoofCannotClearTheBoundary([Values(22.5f, 112.5f, 202.5f, 292.5f)] float degrees)
        {
            Vector3 dir = Direction(degrees);
            // Stand on top of the stall (roof about 3.3 m high, front at r = 30 m).
            Warp(dir * 31f + Vector3.up * 3.6f);
            yield return null;
            float maxR = Run(dir, 4f, jumpEvery: 0.3f, jumpSpeed: 12f);
            Assert.Less(maxR, _layout.BoundaryRadius, "jumped out over the boundary from a stall");
            yield return null;
        }

        [Test]
        public void TheBoundaryDoesNotStopShots()
        {
            // The weapons' world raycasts use the Default layer only.
            var from = new Vector3(0f, 1.4f, 0f);
            foreach (float deg in new[] { 0f, 45f, 90f })
            {
                Vector3 dir = Direction(deg);
                bool hit = Physics.Raycast(from, dir, out RaycastHit h, 60f, 1, QueryTriggerInteraction.Ignore);
                if (hit) Assert.AreNotEqual("COL_PlayerBoundary", h.collider.name, "the player-only wall blocked a shot");
            }
            Assert.IsTrue(Physics.Raycast(new Vector3(5f, 3f, 5f), Vector3.down, 10f, 1), "the floor takes shots");
        }

        // ------------------------------------------------------------------ helpers

        void Warp(Vector3 p)
        {
            _cc.enabled = false;
            _cc.transform.position = p;
            _cc.enabled = true;
            Physics.SyncTransforms();
        }

        static Vector3 Direction(float degrees)
        {
            float r = degrees * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(r), 0f, Mathf.Cos(r));
        }

        /// <summary>Run along <paramref name="dir"/> for a while with gravity (and optional
        /// jumps), stepping the CharacterController in fixed 1/60 s steps. Returns the farthest
        /// horizontal distance from the centre.</summary>
        float Run(Vector3 dir, float seconds, float jumpEvery, float jumpSpeed = 7f)
        {
            const float dt = 1f / 60f;
            float vy = 0f, maxR = 0f, sinceJump = 0f;
            for (float t = 0f; t < seconds; t += dt)
            {
                sinceJump += dt;
                if (_cc.isGrounded)
                {
                    vy = -2f;
                    if (jumpEvery > 0f && sinceJump >= jumpEvery)
                    {
                        vy = jumpSpeed;
                        sinceJump = 0f;
                    }
                }
                vy -= Gravity * dt;
                _cc.Move((dir * Speed + Vector3.up * vy) * dt);
                Vector3 p = _cc.transform.position;
                maxR = Mathf.Max(maxR, new Vector2(p.x, p.z).magnitude);
            }
            return maxR;
        }
    }
}
