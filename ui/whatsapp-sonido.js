'use strict';
/* WhatsApp Web toca un sonido con cada mensaje aunque los avisos estén denegados. La ventana está siempre en silencio y
   esto pide el sonido solo mientras suena algo que has puesto tú (audios, vídeos) o hay una llamada. No lee ni envía nada. */
(() => {
  if (top !== self || location.host !== 'web.whatsapp.com' || !window.chrome?.webview) return;
  const mine = new Set(), hushed = new WeakSet(), mics = [], play = HTMLMediaElement.prototype.play; let touched = -1e9, ended = -1e9, told = null;
  for (const k of ['pointerdown', 'keydown']) addEventListener(k, e => { if (e.isTrusted) touched = performance.now(); }, true);
  const tell = () => {
    for (const m of mine) if (m.paused || m.ended) { mine.delete(m); ended = performance.now(); }
    for (let i = mics.length; i--;) if (mics[i].readyState !== 'live') mics.splice(i, 1);
    const on = mine.size > 0 || mics.length > 0; if (on !== told) { told = on; chrome.webview.postMessage(on ? 'sonido:1' : 'sonido:0'); }
  };
  /* Un aviso es un archivo de audio fijo de la web; un audio de un chat llega como blob. El siguiente audio de una tanda empieza solo */
  const asked = m => {
    const now = performance.now(), src = m.currentSrc || m.src || '', chat = m instanceof HTMLVideoElement || m.srcObject || src.startsWith('blob:') || src.startsWith(location.origin + '/stream/');
    return chat && (now - touched < 5000 || now - ended < 3000 || mine.has(m));
  };
  const check = m => {
    if (asked(m)) { if (hushed.delete(m)) m.muted = false; mine.add(m); }
    else if (!m.muted) { m.muted = true; hushed.add(m); }
  };
  HTMLMediaElement.prototype.play = function () { check(this); const r = play.apply(this, arguments); tell(); return r; };
  addEventListener('play', e => { if (e.target instanceof HTMLMediaElement && !mine.has(e.target)) { check(e.target); tell(); } }, true);
  const md = navigator.mediaDevices, gum = md?.getUserMedia;
  if (gum) md.getUserMedia = async function () { const s = await gum.apply(md, arguments); mics.push(...s.getAudioTracks()); tell(); return s; };
  tell(); setInterval(tell, 400);
})();
