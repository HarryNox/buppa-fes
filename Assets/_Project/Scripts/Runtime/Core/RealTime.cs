using UnityEngine;

namespace BuppaFes.Core
{
    /// <summary>
    /// Seconds of real time this frame, for timers that must run on through hit-stop.
    /// Unscaled time ignores <see cref="Time.captureDeltaTime"/>, so while frames are stepped at a fixed
    /// rate (frame capture, the difficulty bot) those timers would follow the machine's frame rate
    /// instead; then the fixed step is used.
    /// </summary>
    public static class RealTime
    {
        public static float Delta => Time.captureDeltaTime > 0f ? Time.captureDeltaTime : Time.unscaledDeltaTime;
    }
}
