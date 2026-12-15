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

        public static bool IsLocked => Cursor.lockState == CursorLockMode.Locked;

        public static void Acquire()
        {
            _wantLocked = true;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        public static void Release()
        {
            _wantLocked = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        /// <summary>
        /// True once when the browser/OS released the lock on its own (e.g. Esc in WebGL, where the
        /// key never reaches the game). In the Editor the Game view releases it whenever focus moves,
        /// so we don't treat that as a pause request there.
        /// </summary>
        public static bool WasLostOutsideEditor()
        {
            if (Application.isEditor || !_wantLocked || IsLocked) return false;
            _wantLocked = false;
            return true;
        }
    }
}
