'use strict';
/* Panel «Sonido»: lo que suena según Windows y el volumen de cada programa. */
const GLYPH = {
  play: 'M7 4.500v15l12.500-7.500z', pause: 'M6.500 5h3.800v14H6.500zM13.700 5h3.800v14h-3.800z', next: 'M5 5l9.500 7L5 19zM16 5h3v14h-3z', prev: 'M19 5l-9.500 7 9.500 7zM5 5h3v14H5z',
  on: 'M3 9h4l5-4.500v15L7 15H3zM14.500 8.200a5 5 0 0 1 0 7.600v-2.200a3 3 0 0 0 0-3.200zM14.500 4.500a8.500 8.500 0 0 1 0 15v-2.200a6.600 6.600 0 0 0 0-10.600z', off: 'M3 9h4l5-4.500v15L7 15H3zM14.500 9.800l1.300-1.300 2.400 2.400 2.400-2.400 1.300 1.300-2.400 2.400 2.400 2.400-1.300 1.300-2.400-2.400-2.400 2.400-1.300-1.300 2.400-2.400z' };
const glyph = (b, k) => { if (b.dataset.g === k) return; b.dataset.g = k; b.innerHTML = `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="${GLYPH[k]}"/></svg>`; };   // dibujos propios
let song = null, songAt = 0, seeking = 0; const volRows = new Map();
const mmss = s => { s = Math.floor(s); const h = Math.floor(s / 3600), m = Math.floor(s / 60) % 60, x = String(s % 60).padStart(2, '0'); return h ? `${h}:${String(m).padStart(2, '0')}:${x}` : `${m}:${x}`; };

function mediaMessage(m) {
  if (m.type === 'mediaState') { song = m.now; songAt = Date.now(); songDraw(m.error); }
  else if (m.type === 'mediaArt') { const a = $('song-art'); a.replaceChildren(); if (m.img) { const i = new Image(); i.alt = ''; i.src = m.img; i.draggable = false; a.append(i); } $('rest-art').replaceChildren(...[...a.children].map(i => i.cloneNode())); $('rest-art').hidden = !m.img; }
  else if (m.type === 'mediaVol') volumes(m);
}
function watchMedia(v) { if ((view === 'pc' || resting) && !document.hidden) send({ type: 'musica', v: v || '' }); }
function songDraw(error) {
  restDraw();
  $('song').hidden = !song; $('song-none').hidden = !!song;
  if (!song) { put($('song-none'), error ? T('Windows no deja leer lo que suena. Detalles en errores.log.') : T('No suena nada. Pon música o un vídeo en el navegador y saldrá aquí.')); return; }
  put($('song-title'), song.title || T('Sin título')); put($('song-by'), [song.artist, song.app].filter(Boolean).join(', '));
  glyph($('song-play'), song.playing ? 'pause' : 'play'); $('song-play').setAttribute('aria-label', song.playing ? T('Pausar') : T('Reproducir'));
  $('song-play').disabled = !song.toggle; $('song-next').disabled = !song.next; $('song-prev').disabled = !song.prev;
  songTime();
}
function songTime() {
  if (!song) return; const box = $('song-line'); box.hidden = !song.dur; if (!song.dur || Date.now() - seeking < 1500) return;
  const pos = Math.min(song.dur, song.pos + (song.playing ? (Date.now() - songAt) / 1000 : 0)), r = $('song-seek');
  r.max = Math.floor(song.dur); r.value = pos; r.disabled = !song.seek; fill(r); put($('song-pos'), mmss(pos)); put($('song-dur'), mmss(song.dur)); r.setAttribute('aria-valuetext', T`${mmss(pos)} de ${mmss(song.dur)}`);
}
const fill = r => r.style.setProperty('--p', (r.max > 0 ? r.value / r.max * 100 : 0) + '%');

function volRow(key) {
  let r = volRows.get(key); if (r) return r;
  const li = el('li', key === 'master' || key === 'sistema' ? key : ''), b = el('button', 'mute'), box = el('div', 'name'), s = el('input'), v = el('output'); b.type = 'button'; s.type = 'range'; s.min = 0; s.max = 100;
  box.append(el('u'), el('span')); if (key === 'master') box.firstChild.remove(); li.append(b, box, s, v); r = { li, b, box, s, v, held: 0, sent: 0, late: 0 };
  const go = () => { r.sent = Date.now(); send({ type: 'volumen', v: `${key}-${s.value}` }); };
  s.addEventListener('input', () => { r.held = Date.now(); fill(s); put(v, s.value + ' %'); clearTimeout(r.late); if (Date.now() - r.sent > 90) go(); else r.late = setTimeout(go, 90); });
  b.addEventListener('click', () => { r.held = 0; send({ type: 'volumen', v: key + '-m' }); });
  volRows.set(key, r); return r;
}
function volumes(m) {
  const list = m.master ? [{ key: 'master', name: T('General'), v: m.master.v, mute: m.master.mute, on: true }, ...m.apps] : [], box = $('vols');
  const rows = list.map(a => {
    const r = volRow(a.key); if (a.id) setIcon(r, a.id); put(r.box.lastChild, a.name); r.li.classList.toggle('muted', a.mute); r.li.classList.toggle('quiet', !a.on);
    glyph(r.b, a.mute ? 'off' : 'on'); r.b.setAttribute('aria-label', a.mute ? T`Quitar el silencio: ${a.name}` : T`Silenciar: ${a.name}`); r.s.setAttribute('aria-label', T`Volumen: ${a.name}`);
    if (Date.now() - r.held > 1500) { r.s.value = a.v; fill(r.s); put(r.v, a.v + ' %'); } return r.li;
  });
  // Mientras se arrastra no se recoloca nada: se perdería el control que tienes cogido
  const now = [...box.children]; if (![...volRows.values()].some(r => Date.now() - r.held < 1500) && !(now.length === rows.length && now.every((x, i) => x === rows[i]))) box.replaceChildren(...rows);
  const alive = new Set(list.map(a => a.key)); for (const k of volRows.keys()) if (!alive.has(k)) volRows.delete(k);
  $('vols-none').hidden = rows.length > 0;
}
function buildMedia() {
  glyph($('song-prev'), 'prev'); glyph($('song-next'), 'next'); glyph($('song-play'), 'play');
  for (const k of ['prev', 'play', 'next']) $('song-' + k).addEventListener('click', () => { if (k === 'play' && song) { song.pos += song.playing ? (Date.now() - songAt) / 1000 : 0; songAt = Date.now(); song.playing = !song.playing; songDraw(); } send({ type: 'musica', v: k }); });
  $('song-seek').addEventListener('input', e => { seeking = Date.now(); fill(e.target); put($('song-pos'), mmss(+e.target.value)); });
  $('song-seek').addEventListener('change', e => { send({ type: 'musica', v: 'seek-' + Math.round(e.target.value) }); });
  $('song').addEventListener('pointermove', e => { if (song && !e.target.closest('button,input')) Tip.show(e.clientX, e.clientY, song.title || T('Sin título'), []); else Tip.hide(); });
  $('song').addEventListener('pointerleave', () => Tip.hide());
  setInterval(() => { if (view === 'pc' && !document.hidden) songTime(); }, 500);
}
