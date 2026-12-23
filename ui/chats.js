'use strict';
/* Huecos de WhatsApp, Telegram y Claude en el panel PC, y de YouTube en Cine. Cada uno es una ventana aparte que el motor coloca justo encima:
   esta página solo dice dónde está el hueco y cuál toca, y no ve nada de los chats. Empieza siempre tapado. */
const CHATS = { wa: { name: 'WhatsApp', on: null, unread: 0, told: '' }, tg: { name: 'Telegram', on: null, unread: 0, told: '' }, cl: { name: 'Claude', on: null, unread: 0, told: '' }, yt: { name: 'YouTube', on: null, unread: 0, told: '' }, gu: { name: T('La guía'), on: null, unread: 0, told: '' } };
let chat = '', chatShown = false, ytShown = false, guideFor = '';
function chatMessage(m) {
  if (m.type === 'chatCover') { chatShown = false; chatDraw(); chatPlace(true); return; }      // se ha bloqueado el PC o nadie lo usa
  const c = CHATS[m.site]; if (!c) return;
  if (m.site === 'yt') { if (m.type === 'chatError') { ytShown = false; ytDraw(); put($('cine-count'), T('YouTube no se ha podido abrir. Detalles en errores.log.')); } else { if (c.on && !m.on) ytShown = false; c.on = m.on; ytDraw(); } return; }
  if (m.site === 'gu') { const failed = m.type === 'chatError'; if (failed || (c.on && !m.on)) guideFor = ''; if (!failed) c.on = m.on; guideDraw(); if (failed) put($('now-when'), T('La guía no se ha podido abrir. Detalles en errores.log.')); return; }
  if (m.type === 'chatError') { if (m.site === chat) { chatShown = false; chatDraw(T`${c.name} no se ha podido abrir. Detalles en errores.log.`); } return; }
  if (c.on && !m.on && chatShown && m.site === chat) chatShown = false;      // se ha cerrado
  c.on = m.on; c.unread = m.unread; chatDraw();
}
/* Qué chats hay, según Ajustes. El primero elegido es el que sale */
function chatsSet() {
  const on = ['wa', 'tg', 'cl'].filter(k => cfg.chats.includes(k)); for (const b of $('chat-tabs').children) b.style.display = on.includes(b.dataset.v) ? '' : 'none';
  if (!on.includes(chat)) { chat = on[0] || ''; chatShown = false; } if (!cfg.chats.includes('yt')) ytShown = false; if (!cfg.guide) guideFor = ''; if (chat) chatDraw(); ytDraw(); guideDraw();
}
function chatDraw(text) {
  if (!chat) return;
  const name = CHATS[chat].name;
  for (const b of $('chat-tabs').children) {
    const c = CHATS[b.dataset.v], n = c.on ? c.unread : 0, mark = b.querySelector('b'); b.setAttribute('aria-pressed', b.dataset.v === chat);
    mark.hidden = !n; put(mark, n); b.title = n ? T`${n} sin leer` : '';
  }
  $('chat-big').hidden = !wallpaper; $('chat-hide').hidden = !wallpaper || !chatShown; $('chat-go').hidden = chatShown; put($('chat-go'), wallpaper ? T('Mostrar chats') : T`Abrir ${name}`);
  put($('chat-text'), text || (chatShown ? T`Abriendo ${name}…` : wallpaper ? T('Chats tapados') : T('Los chats se ven en el fondo de pantalla. También puedes abrirlos aquí en grande.')));
  pcSide.classList.toggle('chats', wallpaper && chatShown);
  chatPlace();
}
function ytDraw() { $('yt').hidden = !ytShown; $('cnew').hidden = ytShown; put($('yt-text'), T('Abriendo YouTube…')); chatPlace(); restSet(); }
/* Guía del juego: ocupa el centro de la pestaña Juegos. La página la elige el motor según el juego */
function guideDraw() {
  $('guide').hidden = !guideFor; for (const e of document.querySelectorAll('.gbars,.gplays')) e.hidden = !!guideFor;
  if (guideFor) { put($('guide-name'), T`Guía de ${gameName(guideFor)}`); put($('guide-text'), T('Abriendo la guía…')); } else if (book && view === 'juegos') gamesDraw();
  chatPlace();
}
function guideOpen(id, search) {
  if (!id) return; send({ type: 'chat', v: `gu-${search ? 'buscar' : 'ir'}-${id}` });
  if (wallpaper) { guideFor = id; guideDraw(); } else send({ type: 'chat', v: 'gu-grande' });
}
/* Avisa al motor solo cuando cambia el sitio, la pestaña o si está tapado */
function chatPlace(again) {
  if (!wallpaper || !cfg) return;
  for (const k of Object.keys(CHATS).sort((a, b) => (a === chat) - (b === chat))) {      // primero se quita el que no toca
    const yt = k === 'yt', gu = k === 'gu'; let v = gu && !guideFor ? 'cerrar' : yt && !ytShown ? 'parar' : 'quitar';      // al cerrar el vídeo se pausa; al cambiar de pestaña sigue sonando
    if (gu ? guideFor && view === 'juegos' : yt ? ytShown && view === 'cine' : chatShown && k === chat && view === 'pc') { const r = $(gu ? 'guide-hole' : yt ? 'yt-hole' : 'chat-hole').getBoundingClientRect(), d = devicePixelRatio || 1; if (!wxOver(r) && !edit && !resting && ![...document.querySelectorAll('dialog[open]')].some(x => { const a = x.getBoundingClientRect(); return a.left < r.right && a.right > r.left && a.top < r.bottom && a.bottom > r.top; })) v = 'poner-' + [r.left, r.top, r.width, r.height, innerWidth, innerHeight].map(x => Math.max(0, Math.round(x * d))).join('-'); }
    if (v !== CHATS[k].told || again) { CHATS[k].told = v; send({ type: 'chat', v: k + '-' + v }); }
  }
}
function buildChats() {
  seg('game-chart', v => { gameChart = v; gamesDraw(); });
  const big = () => send({ type: 'chat', v: chat + '-grande' });
  $('chat-tabs').addEventListener('click', e => { const b = e.target.closest('button'); if (b) { chat = b.dataset.v; chatDraw(); } });
  $('chat-go').addEventListener('click', () => { if (wallpaper) { chatShown = true; chatDraw(); } else big(); });
  $('chat-hide').addEventListener('click', () => { chatShown = false; chatDraw(); });
  $('chat-big').addEventListener('click', big);
  $('yt-open').addEventListener('click', () => { if (wallpaper) { ytShown = true; ytDraw(); } else send({ type: 'chat', v: 'yt-grande' }); });
  $('yt-close').addEventListener('click', () => { ytShown = false; ytDraw(); });
  $('guide-open').addEventListener('click', () => guideOpen($('game-now').dataset.id));
  $('guide-this').addEventListener('click', () => guideOpen(gameOnly));
  $('guide-home').addEventListener('click', () => guideOpen(guideFor)); $('guide-find').addEventListener('click', () => guideOpen(guideFor, true));
  $('guide-back').addEventListener('click', () => send({ type: 'chat', v: 'gu-atras' }));
  $('guide-close').addEventListener('click', () => { guideFor = ''; guideDraw(); });
  setInterval(() => chatPlace(), 1000);
}
