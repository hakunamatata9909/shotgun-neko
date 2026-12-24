// One Web Audio bus, independent from Unity's positional effects. Initiate playback
// only on a user gesture. All URLs are siblings of the packaged WebGL build.
mergeInto(LibraryManager.library, {
  NekoScoreInit: function (folder) {
    var canvas = Module['canvas'], doc = canvas.ownerDocument, win = doc.defaultView;
    var Context = win.AudioContext || win.webkitAudioContext;
    if (!Context || Module['nekoScore']) return;
    var base = UTF8ToString(folder);
    var state = Module['nekoScore'] = {};
    var context, master, current, disposed = false, paused = false, volume = 0;
    var desired = null, encoded = {}, decoded = {}, pending = {};
    var tracks = ['lantern','canal','press','dinner','retry'];

    function fadeOut() {
      if (!current) return;
      var old = current, t = context.currentTime;
      old.gain.gain.cancelScheduledValues(t);
      old.gain.gain.setValueAtTime(old.gain.gain.value, t);
      old.gain.gain.linearRampToValueAtTime(0, t + .26);
      old.node.stop(t + .28);
      current = null;
    }
    function start() {
      if (disposed || paused || !desired || !context || !decoded[desired.id] || current) return;
      var node = context.createBufferSource(), gain = context.createGain();
      node.buffer = decoded[desired.id];
      node.playbackRate.value = desired.rate;
      node.loop = desired.loop;
      node.connect(gain);
      gain.connect(master);
      var t = context.currentTime;
      gain.gain.setValueAtTime(desired.loop ? .02 : .57, t);
      gain.gain.linearRampToValueAtTime(1, t + (desired.loop ? .34 : .1));
      current = {node:node, gain:gain};
      node.onended = function () {
        if (current && current.node === node) { current = null; desired = null; }
        node.disconnect();
        gain.disconnect();
      };
      node.start();
    }
    function fetchSong(id) {
      var controller = new AbortController();
      var timer = win.setTimeout(function () { controller.abort(); }, 10000);
      return win.fetch(base + tracks[id] + '.mp3', { signal:controller.signal }).then(function (response) {
        if (!response.ok) throw Error('music ' + response.status);
        return response.arrayBuffer();
      }).finally(function () { win.clearTimeout(timer); });
    }
    function prepare(id, attempt) {
      if (disposed || pending[id] || decoded[id] || (encoded[id] && !context)) return;
      pending[id] = true;
      var data = encoded[id] ? Promise.resolve(encoded[id]) : fetchSong(id);
      data.then(function (bytes) {
        if (disposed) return;
        if (!context) { encoded[id] = bytes; return; }
        delete encoded[id];
        return context.decodeAudioData(bytes).then(function (buffer) {
          if (disposed) return;
          decoded[id] = buffer;
          // A late story request cannot interrupt the next district.
          if (desired && id === desired.id) start();
        });
      }).then(function () { delete pending[id]; }).catch(function () {
        if (disposed) return;
        if (!attempt) win.setTimeout(function () {
          delete pending[id];
          prepare(id, 1);
        }, 1000);
        else {
          delete pending[id];
          console.warn('Music unavailable for ' + tracks[id] + '. Gameplay continues.');
        }
      });
    }
    function unlock(event) {
      if (disposed || (event && !event.isTrusted)) return;
      if (!context) {
        try {
          context = new Context();
          master = context.createGain();
          master.gain.value = volume;
          master.connect(context.destination);
        } catch (_) { return; }
        Object.keys(encoded).forEach(function (id) { prepare(+id, 0); });
      }
      if (!paused && context.state !== 'running') context.resume().catch(function () {});
      start();
    }
    doc.addEventListener('pointerdown', unlock, true);
    doc.addEventListener('keydown', unlock, true);
    state.prepare = function (id) { prepare(id, 0); };
    state.change = function (id, loop, rate) {
      if (!context && win.navigator.userActivation && win.navigator.userActivation.isActive) unlock();
      if (current && loop && desired && desired.id === id && desired.rate === rate) return;
      fadeOut();
      if (id < 0) { desired = null; return; }
      desired = {id:id, loop:!!loop, rate:rate};
      prepare(id, 0);
      start();
    };
    state.mix = function (level, stopped) {
      volume = level;
      var changed = paused !== !!stopped;
      paused = !!stopped;
      if (!context) return;
      master.gain.setTargetAtTime(level, context.currentTime, .035);
      if (changed) {
        if (paused) context.suspend().catch(function () {});
        else {
          context.resume().catch(function () {});
          start();
        }
      }
    };
    state.dispose = function () {
      disposed = true;
      doc.removeEventListener('pointerdown', unlock, true);
      doc.removeEventListener('keydown', unlock, true);
      if (context) context.close().catch(function () {});
      delete Module['nekoScore'];
    };
  },
  NekoScorePrepare: function (id) {
    var score = Module['nekoScore'];
    if (score) score.prepare(id);
  },
  NekoScorePlay: function (id, loop, rate) {
    var score = Module['nekoScore'];
    if (score) score.change(id, loop, rate);
  },
  NekoScoreMix: function (volume, paused) {
    var score = Module['nekoScore'];
    if (score) score.mix(volume, paused);
  },
  NekoScoreDispose: function () {
    var score = Module['nekoScore'];
    if (score) score.dispose();
  }
});
