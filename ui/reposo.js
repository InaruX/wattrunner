'use strict';
/* Fondo en reposo: tras un rato sin usar el PC, los paneles dejan paso a la hora, el tiempo y lo que suena. Cuándo, lo dice el motor */
let resting = false, restWant = false, restHold = 0;
const RAISED = 15;      // la vista se mueve un poco cada minuto, para no marcar la pantalla
function restMessage(m) { restWant = m.on; restHold = 0; restSet(); }
/* Un vídeo de YouTube puesto en el fondo no se tapa */
function restSet() { restShow(wallpaper && restWant && !restHold && !(ytShown && view === 'cine') && !edit); }
function restShow(on) {
  if (on === resting) return; resting = on; document.body.classList.toggle('resting', on); $('rest').hidden = !on;
  if (on) { for (const d of document.querySelectorAll('dialog[open]')) d.close(); if (wxOpen) wxShow(false); Tip.hide(); watchMedia('abrir'); restDraw(); }
  else { if (tick) render(tick); if (view === 'juegos' && book) gamesDraw(); watchMedia('abrir'); }
  chatPlace();
}
function restDraw() {
  if (!resting) return; const now = new Date(), d = wx && wx.data, ok = d && Date.now() / 1000 - d.at < 7200;
  put($('rest-clock'), timeTx(now)); put($('rest-date'), cap(dateTx(now, { weekday: 'long', day: 'numeric', month: 'long' })));
  $('rest-wx').hidden = !ok; if (ok) { const i = $('rest-wxi'), k = d.code + '-' + d.day; if (i.dataset.k !== k) { i.dataset.k = k; i.replaceChildren(wxIcon(d.code, d.day)); } put($('rest-t'), wxDeg(d.t)); put($('rest-text'), WX_TEXT[d.code] || ''); put($('rest-rain'), wxRain()); }
  const play = song && song.playing; $('rest-song').hidden = !play; if (play) { put($('rest-title'), song.title || T('Sin título')); put($('rest-by'), song.artist || song.app || ''); }
  const bad = Object.values(alertsOf).flat().sort((a, b) => b.level - a.level)[0], w = $('rest-alert'); w.hidden = !bad; if (bad) { put(w, alertText(bad)); w.classList.toggle('crit', bad.level > 1); }
  const m = Math.floor(now / 6e4), box = $('rest').firstElementChild; box.style.transform = `translate(${m * 7 % (RAISED * 2 + 1) - RAISED}px,${m * 11 % (RAISED * 2 + 1) - RAISED}px)`;
}
function buildRest() {
  // Al tocar el fondo se vuelve al momento, sin esperar al motor. La primera posición no cuenta: puede llegar sin que nadie mueva nada
  let at = null; const back = e => { if (!resting) { at = null; return; } if (e.type === 'pointermove') { if (!at) { at = [e.clientX, e.clientY]; return; } if (Math.abs(e.clientX - at[0]) + Math.abs(e.clientY - at[1]) < 4) return; } at = null; restHold = 1; restSet(); };
  for (const t of ['pointermove', 'pointerdown']) document.addEventListener(t, back, true);
}
