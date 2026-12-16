using BuppaFes.Core;
using UnityEngine;

namespace BuppaFes.Feedback
{
    /// <summary>
    /// Sound groups for the crate weapons, the weapon crate and the weapon timer. They play through
    /// the shared <see cref="SfxPlayer"/> voice pool so the per-group voice and rate limits apply.
    /// The laser's held beam is a looping source on the laser itself.
    /// </summary>
    public sealed class WeaponAudio : MonoBehaviour
    {
        public SfxGroup ShotgunShot = new SfxGroup { Volume = 0.45f, Pitch = new Vector2(0.96f, 1.04f), MinInterval = 0.05f, MaxVoices = 2 };
        public SfxGroup ShotgunPump = new SfxGroup { Volume = 0.7f, Pitch = new Vector2(0.97f, 1.03f), MinInterval = 0.1f, MaxVoices = 1 };
        public SfxGroup RocketLaunch = new SfxGroup { Volume = 0.45f, Pitch = new Vector2(0.95f, 1.05f), MinInterval = 0.05f, MaxVoices = 3 };
        public SfxGroup RocketBlast = new SfxGroup { Volume = 0.42f, Pitch = new Vector2(0.9f, 1.05f), MinInterval = 0.06f, MaxVoices = 4, SpatialBlend = 0.35f };
        public SfxGroup LaserStart = new SfxGroup { Volume = 0.5f, Pitch = new Vector2(0.97f, 1.03f), MinInterval = 0.08f, MaxVoices = 2 };
        public SfxGroup HanabiLaunch = new SfxGroup { Volume = 0.55f, Pitch = new Vector2(0.95f, 1.06f), MinInterval = 0.05f, MaxVoices = 3 };
        public SfxGroup HanabiBurst = new SfxGroup { Volume = 0.5f, Pitch = new Vector2(0.92f, 1.08f), MinInterval = 0.05f, MaxVoices = 4, SpatialBlend = 0.35f };
        public SfxGroup StarPop = new SfxGroup { Volume = 0.2f, Pitch = new Vector2(1.5f, 1.9f), MinInterval = 0.04f, MaxVoices = 3, SpatialBlend = 0.35f };
        public SfxGroup Pickup = new SfxGroup { Volume = 1f, Pitch = new Vector2(1f, 1f), MinInterval = 0.1f, MaxVoices = 1 };
        public SfxGroup Expire = new SfxGroup { Volume = 1f, Pitch = new Vector2(1f, 1f), MinInterval = 0.2f, MaxVoices = 1 };
        public SfxGroup ExpireWarn = new SfxGroup { Volume = 1f, Pitch = new Vector2(1f, 1f), MinInterval = 0.2f, MaxVoices = 2 };

        public void Play(SfxGroup group, float pitch = 1f)
        {
            SfxPlayer sfx = Game.Instance != null ? Game.Instance.Sfx : null;
            if (sfx != null) sfx.Play(group, null, pitch);
        }

        public void PlayAt(SfxGroup group, Vector3 position, float pitch = 1f)
        {
            SfxPlayer sfx = Game.Instance != null ? Game.Instance.Sfx : null;
            if (sfx != null) sfx.Play(group, position, pitch);
        }
    }
}
