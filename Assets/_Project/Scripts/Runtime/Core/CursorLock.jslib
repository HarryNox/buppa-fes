// The browser's own pointer-lock state. In a WebGL player Cursor.lockState keeps saying Locked
// after the browser has let the mouse go (Esc, switching tabs), so CursorLock asks the page.
mergeInto(LibraryManager.library, {
  BuppaFes_IsPointerLocked: function () {
    return document.pointerLockElement ? 1 : 0;
  },
});
