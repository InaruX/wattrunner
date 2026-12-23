'use strict';
/* Pestaña «Juegos»: el diario de partidas. El motor las detecta y apunta; aquí se suman por periodo y por juego. */
const ROW = ['id', 'start', 'end', 'secs', 'front', 'kwh', 'eur', 'ca', 'cm', 'ga', 'gm', 'days', 'fps'];   // mismo orden que GameLog.cs
let book = null, playing = [], gameSpan = '7', gameSort = '', gameOnly = '', gameDrawn = 0, fpsNow = null, gameChart = 'hours'; const fpsPast = [];
const session = r => Object.fromEntries(ROW.map((k, i) => [k, r[i]]));
const dayKey = d => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
const daysAgo = n => { const d = new Date(); d.setHours(12, 0, 0, 0); d.setDate(d.getDate() - n); return d; };
const hm = s => { const m = Math.round(s / 60); return m < 60 ? m + ' min' : m < 6000 ? `${Math.floor(m / 60)} h${m % 60 ? ` ${m % 60} min` : ''}` : num(m / 60) + ' h'; };
const euros = v => v > 0 && v < .01 ? T`menos de ${money(.01, 2)}` : money(v, 2);
const cap = t => t[0].toUpperCase() + t.slice(1);
function ago(unix) {
  const d = new Date(unix * 1000), days = Math.round((new Date().setHours(0, 0, 0, 0) - new Date(d).setHours(0, 0, 0, 0)) / 864e5), t = timeTx(d);
  return days <= 0 ? T`hoy, ${t}` : days === 1 ? T`ayer, ${t}` : days < 7 ? dateTx(d, { weekday: 'long' }) + ', ' + t : dateTx(d, { day: 'numeric', month: 'short', year: days > 300 ? 'numeric' : undefined });
}
const gameName = id => (book.games[id] || book.steam.find(g => g.id === id) || { name: T('Juego') }).name;
const gameImg = id => (book.games[id] || {}).img || (book.steam.find(g => g.id === id) || {}).img;
function thumb(id, cls) {
  const b = el('div', 'thumb ' + (cls || '')), src = gameImg(id);
  if (src) { const i = new Image(); i.alt = ''; i.src = src; i.draggable = false; if (!src.startsWith('data:image/jpeg')) b.classList.add('icon'); b.append(i); } else { b.classList.add('icon'); b.append(el('span', '', gameName(id)[0])); }
  return b;
}

/* Noticias de Steam por juego: [id, fecha, título, si es un parche], de la más nueva a la más antigua */
const gameNews = {}; let newsLate = 0;
const newsOf = id => cfg && cfg.gameNews && gameNews[id] || [];
const lastPlay = id => playing.some(s => s.id === id) ? Date.now() / 1000 : Math.max((book.steam.find(g => g.id === id) || {}).last || 0, ...book.sessions.filter(s => s.id === id).map(s => s.end));
/* Lo salido desde la última partida. Sin haber jugado nunca no se marca nada */
const newsFresh = id => { const t = lastPlay(id); return t ? newsOf(id).filter(n => n[1] > t) : []; };
function gameMessage(m) {
  if (m.type === 'gameLog') { book = { sessions: m.sessions.map(session), games: m.games, steam: m.steam }; playing = m.now.map(session); if (gameOnly && !book.games[gameOnly] && !book.steam.some(g => g.id === gameOnly)) gameOnly = ''; if (view === 'juegos') gamesDraw(); }
  else if (m.type === 'gameNews') { Object.assign(gameNews, m.items); clearTimeout(newsLate); newsLate = setTimeout(() => { if (book && view === 'juegos' && !document.hidden) gamesDraw(); }, 250); }
  else if (m.type === 'gameNow') { playing = m.now.map(session); fpsNow = m.fps; fpsDraw(); if (book && view === 'juegos' && !document.hidden) { gamesNow(); if (Date.now() - gameDrawn > 30000) gamesDraw(); } }
}
/* En el panel Gráfica, solo mientras hay un juego pintando */
function fpsDraw() {
  $('fps-box').hidden = $('fps-why').hidden = !fpsNow; if (!fpsNow) { fpsPast.length = 0; return; }
  put($('fps'), num(fpsNow.v)); put($('fps-low'), T`FPS, mín. ${num(fpsNow.low)}`);
  if (tick) fpsPast.push({ v: fpsNow.v, low: fpsNow.low, gpu: Math.max(0, ...tick.gpus.map(g => g.load || 0)), core: Math.max(0, ...tick.cpu.threads) }); if (fpsPast.length > 10) fpsPast.shift();
  put($('fps-why'), fpsPast.length < 5 ? T('Mirando qué lo frena…') : fpsWhy());
}
/* Estimación: una gráfica llena manda; si no, unos FPS muy parejos son un tope; si no, un núcleo lleno es el procesador */
function fpsWhy() {
  const m = k => fpsPast.reduce((a, x) => a + x[k], 0) / fpsPast.length, v = m('v');
  if (m('gpu') >= 93) return T('Te limita la gráfica. Bajar la calidad da más FPS.');
  if (m('low') >= v * .85) return T`Vas al tope que hay puesto, unos ${num(v)} FPS.`;
  if (m('core') >= 85) return T('Te limita el procesador. Bajar gráficos ayuda poco.');
  return T('No hay un límite claro ahora mismo.');
}
function watchGames() { if (view === 'juegos') send({ type: 'juegos', v: '' }); }

/* ---------- Ahora ---------- */
function gamesNow() {
  const box = $('game-now'), s = playing.find(p => p.front === Math.max(...playing.map(x => x.front))) || null;
  const last = s ? null : book.sessions.reduce((a, b) => !a || b.end > a.end ? b : a, null);
  const old = book.steam.reduce((a, b) => b.last && (!a || b.last > a.last) ? b : a, null);
  const show = s || (last && (!old || last.end + 600 >= old.last) ? last : null), id = show ? show.id : old && old.id;
  put($('now-title'), s ? T('Jugando ahora') : T('Última partida'));
  $('guide-open').hidden = $('card-open').hidden = !id; $('game-now').hidden = !id; $('now-none').hidden = !!id; if (!id) return;
  if (box.dataset.id !== id) { box.dataset.id = id; box.firstElementChild.replaceWith(thumb(id, 'large')); put($('now-name'), gameName(id)); }
  put($('now-time'), show ? hm(show.secs) : cap(ago(old.last)));
  put($('now-when'), s ? T`desde las ${timeTx(new Date(s.start * 1000))}` : show ? cap(ago(show.start)) : last && old.last > last.start ? T('No está en el diario: las de menos de 2 minutos no cuentan.') : T('De antes del diario: solo se sabe la fecha.'));
  box.classList.toggle('live', !!s);
  const t = (a, b) => a == null ? T('Sin dato') : T`${num(a)} °C, máx. ${num(b)}`;
  $('now-facts').hidden = !show; if (show) facts($('now-facts'), [['FPS', (s && fpsNow && fpsNow.id === s.id ? T`${num(fpsNow.v)} ahora` : '') + (s && fpsNow && fpsNow.id === s.id && show.fps ? ', ' : '') + (show.fps ? T`media ${num(show.fps)}` : '') || T('Sin dato')], [T('Ha gastado'), euros(show.eur)], [T('Con el juego delante'), num(show.secs ? show.front / show.secs * 100 : 0) + ' %'], [T('Procesador'), t(show.ca, show.cm)], [T('Gráfica'), t(show.ga, show.gm)]]);
}

/* ---------- Todo lo demás, según periodo y juego ---------- */
function gamesDraw() {
  if (!book) return; gameDrawn = Date.now(); gamesNow();
  const n = +gameSpan || 0, from = n ? dayKey(daysAgo(n - 1)) : '';
  const all = [...book.sessions, ...playing].map(s => ({ ...s, live: playing.includes(s), secsIn: Object.entries(s.days).reduce((a, [d, v]) => a + (d >= from ? v : 0), 0) })).filter(s => s.secsIn > 0);
  for (const s of all) s.part = s.secs ? Math.min(1, s.secsIn / s.secs) : 1;      // de una partida a caballo entre periodos cuenta solo su parte
  const list = gameOnly ? all.filter(s => s.id === gameOnly) : all;
  const chip = $('game-chip'); chip.hidden = !gameOnly; if (gameOnly) put(chip.firstElementChild, gameName(gameOnly));
  $('game-chart').hidden = $('guide-this').hidden = !gameOnly; summary(list, n); if (gameOnly && gameChart !== 'hours') trend(list); else bars(list, n); sessionsTable(list); ranking(all); if ($('gcard').open) cardGame();
}
function summary(list, n) {
  const secs = list.reduce((a, s) => a + s.secsIn, 0), kwh = list.reduce((a, s) => a + s.kwh * s.part, 0), eur = list.reduce((a, s) => a + s.eur * s.part, 0);
  const played = new Set(list.flatMap(s => Object.keys(s.days))).size, longest = list.reduce((a, s) => Math.max(a, s.secs), 0);
  const h = secs / 3600; put($('sum-h'), h < 10 ? num(h, 1) : num(h));
  put($('sum-sub'), gameOnly ? T`jugando a ${gameName(gameOnly)}` : n ? T`en los últimos ${n} días` : T('desde que existe el diario'));
  facts($('sum-facts'), [[T('Partidas'), num(list.length)], [T('Duración media'), list.length ? hm(list.reduce((a, s) => a + s.secs, 0) / list.length) : '–'], [T('La más larga'), longest ? hm(longest) : '–'], [T('Días con juego'), n ? T`${Math.min(played, n)} de ${n}` : num(played)], [T('Gasto de luz'), euros(eur)], [T('Energía'), num(kwh, 2) + ' kWh']]);
}
function bars(list, n) {
  const slots = [];
  if (n) for (let i = n - 1; i >= 0; i--) { const d = daysAgo(i); slots.push({ k: dayKey(d), t: n > 7 ? String(d.getDate()) : cap(dateTx(d, { weekday: 'short' })), full: cap(dateTx(d, { weekday: 'long', day: 'numeric', month: 'long' })) }); }
  else for (let i = 11; i >= 0; i--) { const d = new Date(); d.setDate(1); d.setMonth(d.getMonth() - i); slots.push({ k: dayKey(d).slice(0, 7), t: cap(dateTx(d, { month: 'short' })), full: cap(dateTx(d, { month: 'long', year: 'numeric' })) }); }
  put($('h-bars-t'), n ? T('Horas por día') : T('Horas por mes'));
  for (const s of slots) { s.by = new Map(); s.v = 0; }
  const at = new Map(slots.map(s => [s.k, s]));
  for (const s of list) for (const [d, v] of Object.entries(s.days)) { const x = at.get(n ? d : d.slice(0, 7)); if (x) { x.v += v; x.by.set(s.id, (x.by.get(s.id) || 0) + v); } }
  const max = Math.max(...slots.map(s => s.v)) / 3600, step = [.25, .5, 1, 2, 3, 4, 6, 8, 12, 25, 50, 100, 200].find(x => x * 4 >= max) || 300, top = Math.max(1, Math.ceil(max / step - 1e-9)) * step;
  const box = $('bars'), axis = el('div', 'axis'), cols = el('div', 'cols');
  if (max > 0) for (let v = 0; v <= top + 1e-9; v += step) { const l = el('span', '', step < 1 ? num(v * 60) + ' min' : num(v) + ' h'); l.style.bottom = v / top * 100 + '%'; axis.append(l); }
  slots.forEach((s, i) => {
    const c = el('div', 'col'), b = el('i'); b.style.height = max > 0 ? s.v / 3600 / top * 100 + '%' : 0; c.append(b, el('em', '', n > 7 && (slots.length - 1 - i) % 3 ? '' : s.t));
    c.addEventListener('pointermove', e => Tip.show(e.clientX, e.clientY, s.full, s.v ? [...s.by].sort((a, b) => b[1] - a[1]).slice(0, 6).map(([id, v]) => ({ v: hm(v), t: gameName(id) })) : [{ v: T('Sin jugar'), t: '' }]));
    c.addEventListener('pointerleave', () => Tip.hide()); cols.append(c);
  });
  box.replaceChildren(axis, cols); $('bars-empty').hidden = max > 0;
  put($('bars-empty'), book.sessions.length + playing.length ? T('No hay partidas en este periodo.') : T('El diario empieza con tu próxima partida. Abre cualquier juego y se apuntará solo.'));
}
/* Un punto por partida del juego elegido, de la más antigua a la última */
function trend(all, o = { id: gameOnly, kind: gameChart, box: 'bars', title: 'h-bars-t', none: 'bars-empty' }) {
  const fps = o.kind === 'fps', series = fps ? [['fps', 'FPS', '--volt', '']] : [['ca', T('Procesador'), '--cpu', ' °C'], ['ga', T('Gráfica'), '--gpu', ' °C']];
  const list = all.filter(s => series.some(([k]) => s[k] != null)).sort((a, b) => a.start - b.start).slice(-40), box = $(o.box), none = $(o.none);
  put($(o.title), fps ? T('FPS por partida') : T('Grados por partida')); none.hidden = !!list.length;
  put(none, fps ? T('Aún no hay partidas con FPS en este periodo. Se apuntan si Wattrunner tiene permisos de administrador.') : T('No hay partidas con temperaturas en este periodo.'));
  if (!list.length) { box.replaceChildren(); return; }
  const top = fps ? (m => { const s = [15, 30, 60, 120, 250].find(x => x * 4 >= m) || 500; return Math.ceil(m / s) * s; })(Math.max(...list.map(s => s.fps))) : 100, low = fps ? 0 : 20, step = fps ? top / 4 : 20;
  const axis = el('div', 'axis'), area = el('div', 'cols'); for (let v = low; v <= top + .01; v += step) { const l = el('span', '', num(v) + (fps ? '' : ' °C')); l.style.bottom = (v - low) / (top - low) * 100 + '%'; axis.append(l); }
  const W = Math.max(100, box.clientWidth), H = Math.max(60, box.clientHeight - parseFloat(getComputedStyle(document.documentElement).fontSize) * 1.5), w = W / list.length, x = i => (i + .5) * w, y = v => H - (Math.max(low, Math.min(top, v)) - low) / (top - low) * H;
  const N = 'http://www.w3.org/2000/svg', mk = (t, a, css, c) => { const e = document.createElementNS(N, t); for (const k in a) e.setAttribute(k, a[k]); if (css) e.style[css] = `var(${c})`; return e; }, svg = mk('svg', { class: 'trend', viewBox: `0 0 ${W} ${H}`, preserveAspectRatio: 'none', role: 'img', 'aria-label': $(o.title).textContent + ', ' + gameName(o.id) });
  for (const [k, , c] of series) {
    const p = list.map((s, i) => [i, s[k]]).filter(q => q[1] != null); svg.append(mk('path', { d: 'M' + p.map(([i, v]) => `${x(i).toFixed(1)} ${y(v).toFixed(1)}`).join('L') }, 'stroke', c));
    for (const [i, v] of p) svg.append(mk('circle', { cx: x(i), cy: y(v), r: 5 }, 'fill', c));
  }
  let said = '';
  list.forEach((s, i) => {
    const h = mk('rect', { class: 'hit', x: i * w, y: 0, width: w, height: H });
    h.addEventListener('pointermove', e => Tip.show(e.clientX, e.clientY, s.live ? T('Ahora') : cap(ago(s.start)), [...series.filter(([k]) => s[k] != null).map(([k, t, c, u]) => ({ c: `var(${c})`, v: num(s[k]) + u, t })), { v: hm(s.secs), t: T('de partida') }]));
    h.addEventListener('pointerleave', () => Tip.hide()); svg.append(h);
    const day = dateTx(new Date(s.start * 1000), { day: 'numeric', month: 'short' });
    if (i % Math.ceil(list.length / 8) === 0 && day !== said) { said = day; const t = el('em', '', day); t.style.cssText = `position:absolute;top:calc(100% + .35rem);left:${x(i) / W * 100}%;transform:translateX(-50%);font-style:normal;font-size:.78rem;color:var(--tx2);white-space:nowrap`; area.append(t); }
  });
  area.prepend(svg); box.replaceChildren(axis, area);
  if (!fps) { const k = el('div', 'trendkey'); for (const [, t, c] of series) { const s = el('span'), i = el('i'); i.style.setProperty('--c', `var(${c})`); s.append(i, t); k.append(s); } box.append(k); }
}
function sessionsTable(list) {
  const rows = list.sort((a, b) => b.end - a.end).slice(0, 100).map(s => {
    const tr = el('tr'), g = el('td'), n = el('div', 'name'); n.append(thumb(s.id), el('span', '', gameName(s.id))); g.append(n);
    tr.append(g, el('td', '', s.live ? T('Ahora') : cap(ago(s.start))), el('td', 'main', hm(s.secs)), el('td', '', s.eur > 0 && s.eur < .01 ? '< ' + money(.01, 2) : euros(s.eur)), el('td', '', s.fps ? num(s.fps) : '–'), el('td', '', s.cm == null ? '–' : num(s.cm) + ' °C'), el('td', '', s.gm == null ? '–' : num(s.gm) + ' °C')); return tr;
  });
  $('game-rows').replaceChildren(...rows); $('game-table').hidden = !rows.length; $('rows-empty').hidden = !!rows.length;
}
function ranking(all) {
  const mode = gameSort || (all.length ? 'secs' : 'steam'), by = new Map();
  for (const b of $('game-sort').children) b.setAttribute('aria-pressed', b.dataset.v === mode);
  if (mode === 'steam') for (const g of book.steam) by.set(g.id, { secs: (g.minutes || 0) * 60, eur: 0, none: g.minutes == null, last: g.last });
  else for (const s of all) { const x = by.get(s.id) || { secs: 0, eur: 0, n: 0 }; x.secs += s.secsIn; x.eur += s.eur * s.part; x.n++; by.set(s.id, x); }
  const key = mode === 'eur' ? 'eur' : 'secs', rows = [...by].sort((a, b) => b[1][key] - a[1][key]), top = rows.length ? rows[0][1][key] : 0;
  $('game-list').replaceChildren(...rows.map(([id, x]) => {
    const b = el('button', 'grow'), t = el('div', 'gtext'), r = el('div', 'row'), m = el('div', 'meter'), i = el('i'); b.type = 'button'; b.setAttribute('aria-haspopup', 'dialog'); b.classList.toggle('on', id === gameOnly);
    r.append(el('b', '', gameName(id)), el('strong', '', x.none ? T('Sin datos') : mode === 'eur' ? euros(x.eur) : hm(x.secs))); i.style.width = top ? x[key] / top * 100 + '%' : 0; m.append(i);
    t.append(r, m, el('span', 'note', mode === 'steam' ? (x.last ? T`Última vez: ${ago(x.last)}` : T('Sin jugar')) : (x.n === 1 ? T('1 partida') : T`${x.n} partidas`) + ', ' + (mode === 'eur' ? hm(x.secs) : euros(x.eur))));
    const fresh = newsFresh(id); if (fresh.length) { const p = fresh.some(n => n[3]), f = el('b', 'fresh', p ? T('Parche nuevo') : T('Novedades')); f.classList.toggle('patch', p); t.lastChild.append(f); }
    b.append(thumb(id), t); b.addEventListener('click', () => gameCard(id)); return b;
  }));
  $('list-empty').hidden = rows.length > 0;
  put($('list-note'), mode === 'steam' ? T('Horas totales que Steam tiene apuntadas de los juegos instalados, también de antes del diario.') : T('Pulsa un juego para ver su ficha.'));
}

/* ---------- Ficha de un juego: todo lo suyo, sin mirar el periodo elegido ---------- */
let cardId = '', cardKind = 'fps', cardLate = 0;
const CARD_MIN = 600, CARD_PAST = 3;      // para comparar: partidas de 10 minutos o más, y al menos 3 anteriores
const median = l => { const s = [...l].sort((a, b) => a - b), m = s.length >> 1; return s.length % 2 ? s[m] : (s[m - 1] + s[m]) / 2; };
/* La última partida contra la mediana de las 10 anteriores. Solo dice lo que se sale de lo normal */
function gameVerdict(list) {
  const l = list.filter(s => s.secs >= CARD_MIN).sort((a, b) => a.start - b.start), last = l.pop(), r = { last, lack: Math.max(0, CARD_PAST - l.length), notes: [], seen: 0 };
  if (!last || r.lack) { if (!last) r.lack = CARD_PAST + 1; return r; }
  const past = f => { const v = l.map(f).filter(x => x != null).slice(-10); return v.length >= CARD_PAST && f(last) != null ? { now: f(last), was: median(v) } : null; }, pct = c => Math.round((c.now / c.was - 1) * 100);
  const f = past(s => s.fps || null), g = past(s => s.ga), c = past(s => s.ca), w = past(s => s.kwh > 0 ? s.kwh * 36e5 / s.secs : null); r.seen = [f, g, c, w].filter(Boolean).length;
  if (f && Math.abs(pct(f)) >= 10) { const p = pct(f), n = Math.abs(p); r.notes.push({ bad: p < 0, t: p < 0 ? T`${n} % menos de FPS que de costumbre: ${num(f.now)} de media, y lo normal son ${num(f.was)}.` : T`${n} % más de FPS que de costumbre: ${num(f.now)} de media, y lo normal son ${num(f.was)}.` }); }
  const deg = (x, hot, cool) => { if (!x) return; const d = Math.round(x.now - x.was); if (Math.abs(d) >= 5) r.notes.push({ bad: d > 0, t: d > 0 ? hot(num(d)) : cool(num(-d)) }); };
  deg(g, d => T`La gráfica ha ido ${d} °C más caliente.`, d => T`La gráfica ha ido ${d} °C más fresca.`); deg(c, d => T`El procesador ha ido ${d} °C más caliente.`, d => T`El procesador ha ido ${d} °C más fresco.`);
  if (w && Math.abs(pct(w)) >= 15) { const p = pct(w), n = Math.abs(p); r.notes.push({ bad: p > 0, t: p > 0 ? T`El PC ha gastado un ${n} % más por hora.` : T`El PC ha gastado un ${n} % menos por hora.` }); }
  return r;
}
function gameCard(id) { if (!book || !id) return; cardId = id; Tip.hide(); if (!$('gcard').open) { $('gcard').showModal(); $('gcard-close').focus(); } cardGame(); cardWait(); chatPlace(); }
/* Olvidada en el fondo, se quita sola */
function cardWait() { clearTimeout(cardLate); if (wallpaper) cardLate = setTimeout(() => $('gcard').close(), 180000); }
function cardGame() {
  const id = cardId, past = book.sessions.filter(s => s.id === id), live = playing.find(s => s.id === id), all = live ? [...past, live] : past, st = book.steam.find(g => g.id === id);
  const sum = k => all.reduce((a, s) => a + (s[k] || 0), 0), mean = k => { const l = all.filter(s => s[k] != null), t = l.reduce((a, s) => a + s.secs, 0); return t ? l.reduce((a, s) => a + s[k] * s.secs, 0) / t : null; }, max = k => Math.max(...all.map(s => s[k] == null ? -1 : s[k])), secs = sum('secs'), lastT = Math.max(st && st.last || 0, ...past.map(s => s.start));
  $('gcard').querySelector('.thumb').replaceWith(thumb(id, 'large')); put($('gcard-name'), gameName(id)); put($('gcard-when'), live ? T('Jugando ahora') : lastT ? T`Última vez: ${ago(lastT)}` : T('Sin jugar'));
  const say = $('gcard-say'), v = gameVerdict(past), li = (t, c) => el('li', c || '', t);
  put($('gcard-last'), v.last ? T`Última partida de 10 minutos o más: ${ago(v.last.start)}` : T('Última partida')); say.replaceChildren(...(v.lack ? [li(v.lack === 1 ? T('Falta una partida de 10 minutos o más para poder compararla con las anteriores.') : T`Faltan ${v.lack} partidas de 10 minutos o más para poder compararla con las anteriores.`)]
    : v.notes.length ? v.notes.map(n => li(n.t, n.bad ? 'bad' : 'good')) : [li(v.seen ? T('Ha ido como siempre.') : T('No hay datos bastantes para compararla.'))]));
  const deg = (k, m) => mean(k) == null ? T('Sin dato') : T`${num(mean(k))} °C, máx. ${num(max(m))}`, fps = mean('fps'), rows = [];
  if (st) rows.push([T('Horas en Steam'), st.minutes == null ? T('Sin datos') : hm(st.minutes * 60)]);
  if (all.length) rows.push([T('En el diario'), hm(secs)], [T('Partidas'), num(all.length)], [T('Duración media'), hm(secs / all.length)], [T('La más larga'), hm(max('secs'))], [T('FPS de media'), fps == null ? T('Sin dato') : T`${num(fps)}, la mejor ${num(max('fps'))}`], [T('Procesador'), deg('ca', 'cm')], [T('Gráfica'), deg('ga', 'gm')], [T('Gasto de luz'), euros(sum('eur'))], [T('Cada hora de juego'), euros(secs ? sum('eur') / secs * 3600 : 0)]);
  facts($('gcard-facts'), rows); $('gcard-diary').hidden = $('gcard-news').hidden = !all.length; $('gcard-none').hidden = !!all.length; $('gcard-only').hidden = !all.length; put($('gcard-only'), gameOnly === id ? T('Ver las de todos') : T('Ver solo sus partidas'));
  $('gcard-run').hidden = !(launchApps || []).some(a => a.id === id); for (const b of $('gcard-kind').children) b.setAttribute('aria-pressed', b.dataset.v === cardKind);
  cardNews(id);
  if (all.length) trend(all, { id, kind: cardKind, box: 'gcard-bars', title: 'gcard-chart', none: 'gcard-empty' });
}
/* Las tres últimas. Si ninguna es un parche y lo hay más atrás, la tercera deja su sitio al parche más nuevo */
function cardNews(id) {
  const all = newsOf(id), l = all.slice(0, 3), patch = all.find(n => n[3]), fresh = new Set(newsFresh(id)); if (patch && !l.some(n => n[3])) l[2] = patch;
  $('gcard-news-box').hidden = !l.length; put($('gcard-news-t'), fresh.size === 1 ? T('Novedades: una desde tu última partida') : fresh.size ? T`Novedades: ${fresh.size >= 15 ? '15+' : fresh.size} desde tu última partida` : T('Novedades'));
  const key = JSON.stringify([id, l, l.map(n => fresh.has(n))]), box = $('gcard-news-list'); if (box.dataset.key === key) return; box.dataset.key = key;      // no se rehace con el ratón encima
  box.replaceChildren(...l.filter(Boolean).map(n => {
    const li = el('li'), b = el('button', fresh.has(n) ? 'on' : ''); b.type = 'button'; b.title = n[2]; b.append(el('span', '', dateTx(new Date(n[1] * 1000), { day: 'numeric', month: 'short', year: Date.now() / 1000 - n[1] > 25e6 ? 'numeric' : undefined })), el('b', '', n[2])); if (n[3]) b.append(el('em', '', T('Parche')));
    b.addEventListener('click', () => send({ type: 'noticia', v: id + '-' + n[0] })); li.append(b); return li;
  }));
}
function buildGameCard() {
  const d = $('gcard'), shut = f => () => { d.close(); f(cardId); };
  $('card-open').addEventListener('click', () => gameCard($('game-now').dataset.id)); $('gcard-close').addEventListener('click', () => d.close()); d.addEventListener('click', e => { cardWait(); if (e.target === d) d.close(); }); d.addEventListener('close', () => { clearTimeout(cardLate); Tip.hide(); chatPlace(); });
  $('gcard-kind').addEventListener('click', e => { const b = e.target.closest('button'); if (b) { cardKind = b.dataset.v; cardGame(); } });
  $('gcard-guide').addEventListener('click', shut(id => guideOpen(id))); $('gcard-run').addEventListener('click', shut(id => { const b = $('launch').querySelector(`[data-id="${CSS.escape(id)}"]`); if (b) b.click(); }));
  $('gcard-only').addEventListener('click', shut(id => {
    gameOnly = gameOnly === id ? '' : id; const from = dayKey(daysAgo((+gameSpan || 1) - 1));
    if (gameOnly && +gameSpan && ![...book.sessions, ...playing].some(s => s.id === id && Object.keys(s.days).some(x => x >= from))) $('game-span').querySelector('[data-v=all]').click(); else gamesDraw();      // sin partidas en el periodo, se pasa a todo
  }));
}
