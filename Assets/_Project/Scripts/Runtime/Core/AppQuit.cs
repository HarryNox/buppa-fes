using System;
using UnityEngine;

namespace BuppaFes.Core
{
    /// <summary>
    /// Closing the game. Only the desktop players can: a browser tab is closed by the browser, so
    /// the WebGL build shows no "quit" anywhere. Tests replace both the check and the action.
    /// </summary>
    public static class AppQuit
    {
        /// <summary>Tests: pretend to be (false) or not be (true) the browser build. Null = the real platform.</summary>
        public static bool? AvailableOverride;

        /// <summary>Tests: called instead of <see cref="Application.Quit()"/>. Null = really quit.</summary>
        public static Action QuitOverride;

        public static bool Available => AvailableOverride ?? Application.platform != RuntimePlatform.WebGLPlayer;

        public static void Quit()
        {
            if (!Available) return;
            if (QuitOverride != null)
            {
                QuitOverride();
                return;
            }
            Debug.Log("[AppQuit] quit");
            Application.Quit();
        }
    }
}
