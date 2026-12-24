// Save a local souvenir on an explicit user action. No server or clipboard access.
mergeInto(LibraryManager.library, {
  NekoPrintAvailable: function () {
    var doc = Module['canvas'].ownerDocument;
    try {
      var frame = doc.defaultView.frameElement;
      if (frame && frame.hasAttribute('sandbox') && frame.sandbox &&
          !frame.sandbox.contains('allow-downloads')) return 0;
    } catch (_) {}
    return 'download' in doc.createElement('a') ? 1 : 0;
  },
  NekoPrintCard: function (png, length) {
    if (!png || length < 64) return 0;
    var doc = Module['canvas'].ownerDocument;
    try {
      var image = new Blob([HEAPU8.slice(png,png+length)], {type:'image/png'});
      var url = URL.createObjectURL(image);
      var link = doc.createElement('a');
      link.href = url;
      link.download = 'Shotgun-Neko-' + Date.now() + '.png';
      doc.body.appendChild(link);
      try { link.click(); }
      finally {
        link.remove();
        setTimeout(function () { URL.revokeObjectURL(url); }, 8000);
      }
      return 1;
    } catch (_) { return 0; }
  }
});
