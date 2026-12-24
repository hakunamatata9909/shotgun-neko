// Starting, picking a card or resuming normally leaves transient activation until
// the next Unity frame. Reuse it when possible. Keep an in-frame mouse fallback.
mergeInto(LibraryManager.library, {
  NekoFirstFrame: function (moved) {
    var win = Module['canvas'].ownerDocument.defaultView;
    var key = moved ? 'nekoMoved' : 'nekoInteractive';
    if (win[key]) return;
    win[key] = true;
    if (win.performance && win.performance.mark)
      win.performance.mark(moved ? 'neko-first-move' : 'neko-menu-ready');
  },
  NekoPointerCombat: function (enabled) {
    var canvas = Module['canvas'];
    if (!canvas || !canvas.ownerDocument || !canvas.addEventListener) return;
    var state = Module['nightPointer'];
    if (!state) {
      var doc = canvas.ownerDocument;
      state = { canvas: canvas, doc: doc, enabled: false, fire: false, pending: false,
                aiming: false, locked: false, dx: 0, dy: 0, lastX: null, lastY: null };
      state.clear = function () {
        state.dx = state.dy = 0;
        state.lastX = state.lastY = null;
      };
      state.release = function () {
        state.aiming = false;
        state.fire = false;
        state.clear();
        if (doc.pointerLockElement !== canvas || !doc.exitPointerLock) return;
        try {
          var exitResult = doc.exitPointerLock();
          if (exitResult && exitResult.catch) exitResult.catch(function () {});
        } catch (_) {}
      };
      state.onChange = function () {
        state.pending = false;
        var locked = doc.pointerLockElement === canvas;
        // Escape or a focus change may release the browser pointer on its own.
        if (state.locked && !locked) state.aiming = false;
        state.locked = locked;
        state.clear();
        if (!state.enabled || !state.aiming) state.release();
      };
      state.onError = function () { state.pending = false; };
      // A same-origin sandbox can explicitly disable capture. Respect that
      // restriction and leave ordinary in-frame mouse and keyboard input live.
      // Cross-origin hosts may conceal the embedding element.
      state.canLock = !!canvas.requestPointerLock;
      try {
        var frame = doc.defaultView.frameElement;
        if (frame && frame.hasAttribute('sandbox') && frame.sandbox &&
            !frame.sandbox.contains('allow-pointer-lock')) state.canLock = false;
      } catch (_) {}
      state.capture = function (event) {
        if (!canvas.isConnected || doc.visibilityState !== 'visible') return;
        state.aiming = true;
        state.clear();
        if (event) {
          state.lastX = event.clientX;
          state.lastY = event.clientY;
        }
        if (!doc.hasFocus() && canvas.focus) canvas.focus({ preventScroll: true });
        if (state.pending || !state.canLock || doc.pointerLockElement) return;
        try {
          state.pending = true;
          var result = canvas.requestPointerLock();
          if (result && result.catch) result.catch(state.onError);
        } catch (_) { state.onError(); }
      };
      state.onDown = function (event) {
        if (!state.enabled || !event.isTrusted || event.button !== 0 ||
            (event.pointerType && event.pointerType !== 'mouse')) return;
        if (state.aiming) state.fire = true;
        else state.capture(event);
      };
      state.onMove = function (event) {
        if (!state.aiming || !event.isTrusted) return;
        if (doc.pointerLockElement === canvas) {
          state.dx += event.movementX || 0;
          state.dy -= event.movementY || 0;
        } else if (event.target === canvas) {
          if (state.lastX !== null) {
            state.dx += event.clientX - state.lastX;
            state.dy -= event.clientY - state.lastY;
          }
          state.lastX = event.clientX;
          state.lastY = event.clientY;
        }
      };
      state.onLeave = function () {
        if (doc.pointerLockElement !== canvas) state.clear();
      };
      state.onBlur = function () {
        state.release();
      };
      state.onVisibility = function () {
        if (doc.hidden) state.onBlur();
      };
      doc.addEventListener('visibilitychange', state.onVisibility);
      canvas.addEventListener('pointerdown', state.onDown, true);
      canvas.addEventListener('mouseleave', state.onLeave);
      doc.addEventListener('mousemove', state.onMove, true);
      doc.addEventListener('pointerlockchange', state.onChange);
      doc.addEventListener('pointerlockerror', state.onError);
      doc.defaultView.addEventListener('blur', state.onBlur);
      Module['nightPointer'] = state;
    }
    var entering = enabled && !state.enabled;
    if (!!enabled !== !!state.enabled) {
      if (enabled) canvas.setAttribute('data-combat', '');
      else canvas.removeAttribute('data-combat');
    }
    state.enabled = !!enabled;
    if (!state.enabled) {
      state.release();
    } else if (entering) {
      state.fire = false;
      var activation = state.doc.defaultView.navigator.userActivation;
      if (!activation || activation.isActive) state.capture(null);
    }
  },
  NekoPointerLocked: function () {
    var state = Module['nightPointer'];
    return state && state.doc.pointerLockElement === state.canvas ? 1 : 0;
  },
  NekoPointerAiming: function () {
    var state = Module['nightPointer'];
    return state && state.enabled && state.aiming ? 1 : 0;
  },
  NekoPointerReadDelta: function (x, y) {
    var state = Module['nightPointer'];
    HEAPF32[x >> 2] = state ? state.dx : 0;
    HEAPF32[y >> 2] = state ? state.dy : 0;
    if (state) state.dx = state.dy = 0;
  },
  NekoPointerTakeFire: function () {
    var state = Module['nightPointer'];
    if (!state || !state.fire) return 0;
    state.fire = false;
    return 1;
  },
  NekoPointerRelease: function () {
    var state = Module['nightPointer'];
    if (state) state.release();
  },
  NekoPointerDispose: function () {
    var state = Module['nightPointer'];
    if (!state) return;
    state.enabled = false;
    state.canvas.removeAttribute('data-combat');
    state.release();
    state.canvas.removeEventListener('pointerdown', state.onDown, true);
    state.canvas.removeEventListener('mouseleave', state.onLeave);
    state.doc.removeEventListener('mousemove', state.onMove, true);
    state.doc.removeEventListener('pointerlockchange', state.onChange);
    state.doc.removeEventListener('pointerlockerror', state.onError);
    state.doc.removeEventListener('visibilitychange', state.onVisibility);
    state.doc.defaultView.removeEventListener('blur', state.onBlur);
    delete Module['nightPointer'];
  }
});
