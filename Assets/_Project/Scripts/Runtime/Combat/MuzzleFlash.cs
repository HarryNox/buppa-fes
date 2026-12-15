using UnityEngine;

namespace BuppaFes.Combat
{
    /// <summary>
    /// One- or two-frame muzzle flash: randomly rolled/scaled star sprites plus a point-light pop
    /// that lights up the gun and the nearby ground.
    /// </summary>
    public sealed class MuzzleFlash : MonoBehaviour
    {
        [SerializeField] Renderer[] sprites;
        [SerializeField] Light flashLight;
        [SerializeField] float duration = 0.04f;
        [SerializeField] Vector2 scaleRange = new Vector2(0.8f, 1.25f);
        [SerializeField] float lightIntensity = 6f;

        float _timer;
        Vector3[] _baseScales;

        void Awake()
        {
            _baseScales = new Vector3[sprites.Length];
            for (int i = 0; i < sprites.Length; i++) _baseScales[i] = sprites[i].transform.localScale;
            SetVisible(false);
        }

        public void Flash()
        {
            _timer = duration;
            float roll = Random.Range(0f, 360f);
            float s = Random.Range(scaleRange.x, scaleRange.y);
            for (int i = 0; i < sprites.Length; i++)
            {
                Transform t = sprites[i].transform;
                t.localScale = _baseScales[i] * s;
                // First sprite faces the camera (roll around Z); others are side planes rolled around Z too.
                Vector3 e = t.localEulerAngles;
                t.localEulerAngles = new Vector3(e.x, e.y, roll + i * 45f);
            }
            SetVisible(true);
        }

        void LateUpdate()
        {
            if (_timer <= 0f) return;
            _timer -= Time.unscaledDeltaTime;
            if (flashLight != null) flashLight.intensity = lightIntensity * Mathf.Clamp01(_timer / duration);
            if (_timer <= 0f) SetVisible(false);
        }

        void SetVisible(bool visible)
        {
            foreach (Renderer r in sprites) if (r != null) r.enabled = visible;
            if (flashLight != null)
            {
                flashLight.enabled = visible;
                flashLight.intensity = visible ? lightIntensity : 0f;
            }
        }
    }
}
