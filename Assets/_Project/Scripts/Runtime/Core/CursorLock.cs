using System.Runtime.InteropServices;
using UnityEngine;

namespace BuppaFes.Core
{
    /// <summary>
    /// Pointer-lock helper. The cursor is only captured in response to a real click, so automated
    /// runs (tests, scripted play sessions) never grab the desktop mouse.
    /// </summary>
    public static class CursorLock
    {
        static bool _wantLocked;
        static bool _gotLock;

#if UNITY_WEBGL && !UNITY_EDITOR
        // Cursor.lockState stays Locked after the browser releases the mouse (Esc), so a browser
        // player would never notice the loss: ask the page (CursorLock.jslib).
        [DllImport("__Internal")] static extern int BuppaFes_IsPointerLocked();
        public static bool IsLocked => BuppaFes_IsPointerLocked() != 0;
#else
        public static bool IsLocked => Cursor.lockState == CursorLockMode.Locked;
#endif

        public static void Acquire()
        {
            _wantLocked = true;
            _gotLock = false;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        public static void Release()
        {
            _wantLocked = false;
            _gotLock = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        /// <summary>
        /// True once when the browser/OS released the lock on its own (e.g. Esc in WebGL, where the
        /// key never reaches the game). In the Editor the Game view releases it whenever focus moves,
        /// so we don't treat that as a pause request there. A browser grants the lock a frame or more
        /// after the request (or refuses it, e.g. right after the player left it with Esc), so only a
        /// lock that was actually held counts as lost; a refused request just leaves the cursor free.
        /// </summary>
        public static bool WasLostOutsideEditor()
        {
            if (Application.isEditor || !_wantLocked) return false;
            if (IsLocked)
            {
                _gotLock = true;
                return false;
            }
            if (!_gotLock) return false;
            _wantLocked = false;
            _gotLock = false;
            return true;
        }
    }
}
