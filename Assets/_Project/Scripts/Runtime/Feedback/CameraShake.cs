using BuppaFes.Core;
using UnityEngine;

namespace BuppaFes.Feedback
{
    /// <summary>
    /// Trauma-based camera shake (shake = trauma²) plus a sprung recoil kick. Lives on the
    /// transform between the pitch pivot and the camera. Runs on unscaled time so the shake
    /// keeps rattling through hit-stop, which sells the impact.
    /// </summary>
    public sealed class CameraShake : MonoBehaviour
    {
        [SerializeField] float maxAngle = 2.2f;
        [SerializeField] float maxOffset = 0.06f;
        [SerializeField] float frequency = 24f;
        [Tooltip("Trauma lost per second.")]
        [SerializeField] float recovery = 1.6f;
        [SerializeField] float kickStiffness = 320f;
        [SerializeField] float kickDamping = 26f;

        [Tooltip("The player's 画面の揺れ setting: scales the shake and the recoil kick alike.")]
        [Range(0f, 2f)] public float Intensity = 1f;

        public float Trauma { get; private set; }

        float _seed;
        float _kick;
        float _kickVel;

        void Awake()
        {
            _seed = Random.value * 100f;
        }

        public void AddTrauma(float amount)
        {
            Trauma = Mathf.Clamp01(Trauma + amount);
        }

        /// <summary>Recoil: pitches the view up by roughly <paramref name="degrees"/> then springs back
        /// (scaled by <see cref="Intensity"/>, so 揺れ 0% keeps the view still).</summary>
        public void Kick(float degrees)
        {
            _kickVel += degrees * 30f * Intensity;
        }

        /// <summary>Degrees the recoil kick is pitching the view up right now.</summary>
        public float KickAngle => _kick;

        void LateUpdate()
        {
            float dt = RealTime.Delta; // recoil decides where the next shot goes, so it follows fixed-step capture too
            Trauma = Mathf.Max(0f, Trauma - recovery * dt);

            _kickVel += (-_kick * kickStiffness - _kickVel * kickDamping) * dt;
            _kick += _kickVel * dt;

            float shake = Trauma * Trauma * Intensity;
            float t = Time.unscaledTime * frequency;
            float nx = Mathf.PerlinNoise(_seed, t) * 2f - 1f;
            float ny = Mathf.PerlinNoise(_seed + 10f, t) * 2f - 1f;
            float nz = Mathf.PerlinNoise(_seed + 20f, t) * 2f - 1f;
            float ox = Mathf.PerlinNoise(_seed + 30f, t) * 2f - 1f;
            float oy = Mathf.PerlinNoise(_seed + 40f, t) * 2f - 1f;

            transform.localRotation = Quaternion.Euler(nx * maxAngle * shake - _kick, ny * maxAngle * shake, nz * maxAngle * shake);
            transform.localPosition = new Vector3(ox, oy, 0f) * (maxOffset * shake);
        }
    }
}
