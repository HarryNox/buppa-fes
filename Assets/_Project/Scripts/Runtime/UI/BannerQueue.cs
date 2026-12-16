using UnityEngine;

namespace BuppaFes.UI
{
    public enum BannerSize
    {
        /// <summary>The headline above the crosshair: one at a time.</summary>
        Big,
        /// <summary>The line below the crosshair: one at a time.</summary>
        Small,
    }

    public enum BannerStyle
    {
        Solid,
        /// <summary>Colour cycles (fever, the bomb).</summary>
        Rainbow,
    }

    /// <summary>One headline for the middle of the screen.</summary>
    public struct BannerRequest
    {
        public string Text;
        /// <summary>Higher wins the slot. See <see cref="BannerPriority"/>.</summary>
        public int Priority;
        public BannerSize Size;
        public float Seconds;
        /// <summary>A big headline that may drop to the small line when something more important takes the big one.</summary>
        public bool CanShrink;
        /// <summary>How long it may wait for a slot before it is no longer worth showing.</summary>
        public float MaxWait;
        public BannerStyle Style;
        public Color Color;
        public Color Outline;
        /// <summary>Font size on the big line (the small line has one size).</summary>
        public int FontSize;
    }

    /// <summary>What each kind of headline is worth. Equal or higher takes the slot; lower shrinks, waits or is dropped.</summary>
    public static class BannerPriority
    {
        public const int BossWarning = 100;
        public const int Fever = 90;
        public const int Bomb = 85;
        public const int WaveClear = 60;
        public const int WaveStart = 55;
        public const int Milestone = 40; // + tier (0..2)
        public const int Weapon = 30;
    }

    public struct BannerSlot
    {
        public bool Active;
        public BannerRequest Request;
        public float Elapsed;
        public float Length;
        /// <summary>Changes whenever the slot gets a new headline (the view restarts its animation).</summary>
        public int Serial;
        /// <summary>A big headline shown on the small line.</summary>
        public bool Shrunk;
        public float Remaining => Length - Elapsed;
        public float T => Length > 0f ? Mathf.Clamp01(Elapsed / Length) : 1f;
    }

    /// <summary>
    /// Who gets the middle of the screen. The bomb, fever, wave clear, combo milestones, the boss
    /// warning and weapon pickups often land in the same second; this keeps it to one big headline
    /// and one small line:
    /// <list type="bullet">
    /// <item>A big headline of equal or higher priority takes the big slot; the one it pushes out
    /// moves to the small line for what is left of it (if it may shrink).</item>
    /// <item>A lower one shrinks to the small line if it may, else waits. On the small line, news
    /// cuts short a line that has been up long enough to read.</item>
    /// <item>Waiting headlines go up when a slot frees, highest first, and are dropped once they
    /// have waited longer than their <see cref="BannerRequest.MaxWait"/> (news that is stale).</item>
    /// </list>
    /// Pure C#: no allocation after construction.
    /// </summary>
    public sealed class BannerQueue
    {
        /// <summary>Longest a big headline stays once it has moved to the small line.</summary>
        public const float ShrunkSeconds = 1.3f;
        /// <summary>A pushed-out headline with less left than this is not worth moving.</summary>
        public const float MinMove = 0.35f;
        /// <summary>Once a small line has been up this long it has been read: news, even less important, may take it.</summary>
        public const float MinRead = 0.7f;
        const int Capacity = 8;

        BannerSlot _big, _small;
        readonly BannerRequest[] _waiting = new BannerRequest[Capacity];
        readonly float[] _waited = new float[Capacity];
        int _count;
        int _serial;

        public BannerSlot Big => _big;
        public BannerSlot Small => _small;
        public int WaitingCount => _count;

        public void Show(in BannerRequest r)
        {
            if (!TryPlace(r)) Enqueue(r);
        }

        public void Clear()
        {
            _big.Active = false;
            _small.Active = false;
            _count = 0;
        }

        public void Tick(float dt)
        {
            Advance(ref _big, dt);
            Advance(ref _small, dt);

            // Age the waiting list and drop what is stale.
            for (int i = _count - 1; i >= 0; i--)
            {
                _waited[i] += dt;
                if (_waited[i] > _waiting[i].MaxWait) RemoveAt(i);
            }
            // Free slots go to the most important waiting headline.
            while (_count > 0)
            {
                int best = 0;
                for (int i = 1; i < _count; i++)
                    if (_waiting[i].Priority > _waiting[best].Priority) best = i;
                if (!TryPlaceWaiting(_waiting[best])) break;
                RemoveAt(best);
            }
        }

        bool TryPlace(in BannerRequest r)
        {
            if (r.Size == BannerSize.Big)
            {
                if (!_big.Active || r.Priority >= _big.Request.Priority)
                {
                    if (_big.Active && _big.Request.CanShrink && _big.Remaining > MinMove)
                    {
                        BannerRequest old = _big.Request;
                        PlaceSmall(old, Mathf.Min(_big.Remaining, ShrunkSeconds), true, true);
                    }
                    Set(ref _big, r, r.Seconds, false);
                    return true;
                }
                return r.CanShrink && PlaceSmall(r, Mathf.Min(r.Seconds, ShrunkSeconds), true, false);
            }
            return PlaceSmall(r, r.Seconds, false, false);
        }

        /// <summary>From the waiting list: only into a free slot, so two equals don't keep swapping.</summary>
        bool TryPlaceWaiting(in BannerRequest r)
        {
            if (r.Size == BannerSize.Big && !_big.Active)
            {
                Set(ref _big, r, r.Seconds, false);
                return true;
            }
            if (r.Size == BannerSize.Big && !r.CanShrink) return false;
            bool shrunk = r.Size == BannerSize.Big;
            return PlaceSmall(r, shrunk ? Mathf.Min(r.Seconds, ShrunkSeconds) : r.Seconds, shrunk, false);
        }

        /// <param name="leftover">A big headline pushed down: it only takes the line from something less important.</param>
        bool PlaceSmall(in BannerRequest r, float seconds, bool shrunk, bool leftover)
        {
            if (!SmallTakes(r, leftover)) return false;
            Set(ref _small, r, seconds, shrunk);
            return true;
        }

        /// <summary>
        /// The small line goes to the more important headline; news also takes it from anything
        /// that has been up long enough to read (that one is cut short).
        /// </summary>
        bool SmallTakes(in BannerRequest r, bool leftover)
        {
            if (!_small.Active || r.Priority >= _small.Request.Priority) return true;
            return !leftover && _small.Elapsed >= MinRead;
        }

        void Set(ref BannerSlot slot, in BannerRequest r, float seconds, bool shrunk)
        {
            slot.Active = true;
            slot.Request = r;
            slot.Elapsed = 0f;
            slot.Length = Mathf.Max(0.05f, seconds);
            slot.Shrunk = shrunk;
            slot.Serial = ++_serial;
        }

        static void Advance(ref BannerSlot slot, float dt)
        {
            if (!slot.Active) return;
            slot.Elapsed += dt;
            if (slot.Elapsed >= slot.Length) slot.Active = false;
        }

        void Enqueue(in BannerRequest r)
        {
            if (r.MaxWait <= 0f) return;
            if (_count == Capacity)
            {
                // Full: the new one replaces the least important waiting one, if it beats it.
                int worst = 0;
                for (int i = 1; i < _count; i++)
                    if (_waiting[i].Priority < _waiting[worst].Priority) worst = i;
                if (_waiting[worst].Priority > r.Priority) return;
                RemoveAt(worst);
            }
            _waiting[_count] = r;
            _waited[_count] = 0f;
            _count++;
        }

        void RemoveAt(int i)
        {
            _count--;
            _waiting[i] = _waiting[_count];
            _waited[i] = _waited[_count];
            _waiting[_count] = default;
        }
    }
}
