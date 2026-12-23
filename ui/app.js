'use strict';
const $ = id => document.getElementById(id);
/* En la ventana habla con WebView2; en Wallpaper Engine, fondo.js pone aquí su propio puente. */
const wallpaper = !!window.wrHost;
const host = window.wrHost || (window.chrome && chrome.webview);
const nf = d => new Intl.NumberFormat(LOC, { minimumFractionDigits: d, maximumFractionDigits: d, useGrouping: true });
const F = [nf(0), nf(1), nf(2), nf(3)];
const num = (v, d = 0) => v == null ? '–' : F[d].format(v);
const el = (tag, cls, text) => { const e = document.createElement(tag); if (cls) e.className = cls; if (text != null) e.textContent = text; return e; };
const put = (e, t) => { if (e.textContent !== t) e.textContent = t; };
const send = m => host && host.postMessage(m);

/* ---------- Ayuda flotante ---------- */
var Tip = {
  box: $('tip'),
  show(x, y, title, rows) {
    const b = this.box, home = document.querySelector('dialog[open]') || document.body; if (b.parentNode !== home) home.append(b);      // una ventana abierta tapa todo lo de fuera
    b.replaceChildren(el('b', '', title));
    for (const r of rows) { const d = el('div'); if (r.c) { const i = el('i'); i.style.setProperty('--c', r.c); d.append(i); } d.append(el('strong', '', r.v), el('span', '', r.t)); b.append(d); }
    b.hidden = false;
    const w = b.offsetWidth, h = b.offsetHeight, lim = home === document.body ? { right: innerWidth, bottom: innerHeight } : home.getBoundingClientRect();      // la ventana recorta lo que se sale
    b.style.transform = `translate(${Math.round(x + 16 + w > lim.right ? x - w - 12 : x + 16)}px,${Math.round(Math.min(lim.bottom - h - 8, y + 14))}px)`;
  },
  hide() { this.box.hidden = true; }
};

/* ---------- Estado ---------- */
const toMbit = v => v == null ? null : v * 8.388608;      // de MB/s (binario) a Mb/s
let info = null, cfg = null, tick = null;
const hist = [], KEEP = 3600, HIST = ['w', 'cw', 'gw', 'ct', 'gt', 'st', 'bt', 'cu', 'gu', 'ru', 'nd', 'nu', 'mt', 'lt', 'pt'];   // mismo orden que Monitor.cs
const ui = { metric: 't', range: 120, scope: 'open', sort: 'w', dir: -1, q: '' };

const PARTS = [
  { k: 'cpu', t: T('Procesador'), c: '--cpu' }, { k: 'gpu', t: T('Gráfica'), c: '--gpu' },
  { k: 'board', t: T('Placa y ventiladores'), c: '--board' }, { k: 'ssd', t: T('Discos SSD'), c: '--ssd', dark: true },
  { k: 'ram', t: T('Memoria RAM'), c: '--ram' }, { k: 'loss', t: T('Calor de la fuente'), c: '--loss' }, { k: 'charge', t: T('Cargar la batería'), c: '--liquid' }, { k: 'monitors', t: T('Monitores'), c: '--mon' }];
const METRICS = {
  w: { unit: 'W', floor: 80, format: v => num(v) + ' W', series: [{ k: 'w', t: T('Total del enchufe'), c: '--volt', fill: true }, { k: 'cw', t: T('Procesador'), c: '--cpu' }, { k: 'gw', t: T('Gráfica'), c: '--gpu' }] },
  t: { unit: '°C', min: 20, max: 100, format: v => num(v) + ' °C', series: [{ k: 'ct', t: T('Procesador'), c: '--cpu' }, { k: 'gt', t: T('Gráfica'), c: '--gpu' }, { k: 'st', t: T('SSD más caliente'), c: '--ssd' }, { k: 'bt', t: T('Placa base'), c: '--board' }, { k: 'mt', t: T('Memoria RAM'), c: '--ram', dash: true }, { k: 'lt', t: T('Líquido'), c: '--liquid', dash: true }, { k: 'pt', t: T('Fuente'), c: '--volt', dash: true }] },
  u: { unit: '%', max: 100, format: v => num(v) + ' %', series: [{ k: 'cu', t: T('Procesador'), c: '--cpu' }, { k: 'gu', t: T('Gráfica'), c: '--gpu' }, { k: 'ru', t: T('Memoria RAM'), c: '--ram' }] }
};

/* ---------- Mensajes del motor ---------- */
function handle(m) {
  if ((m.type === 'hello' || m.type === 'config') && relang(m.lang)) return;
  if (m.ready !== undefined) ready = m.ready;
  if (m.type === 'hello') { safe('Saludo', () => hello(m)); watchGames(); watchMedia('abrir'); watchCinema('abrir'); chatPlace(true); if (setWait !== null) { const p = setWait; setWait = null; openSettings(p); } else if (!startAgain() && m.first && !wallpaper) startGuide(); }
  else if (m.type === 'fanTest') fanTestDone(m);
  else if (m.type === 'icons') { Object.assign(icons, m.icons); for (const id in m.icons) { const r = rowCache.get(id); if (r) setIcon(r, id); } }
  else if (m.type === 'history') { hist.length = 0; for (const r of m.rows) hist.push(Object.fromEntries(HIST.map((k, i) => [k, k[0] === 'n' ? toMbit(r[i]) : r[i]]))); }
  else if (m.type === 'config') { cfg = m.config; applyConfig(); if (tick) render(tick); }
  else if (m.type === 'ready') { if (cfg) { applyConfig(); if (dlg.open) settingsNeeds(); } }
  else if (m.type === 'autostart') autoStart(m);
  else if (m.type === 'openSettings') openSettings(m.v);
  else if (m.type === 'offline') { document.body.classList.add('booting'); $('pads').hidden = $('gear').hidden = true; put($('spec'), T('Abre Wattrunner para que lleguen los datos.')); }
  else if (m.type === 'pads') padMessage(m);
  else if (m.type === 'gear') gearMessage(m);
  else if (m.type.startsWith('chat')) chatMessage(m);
  else if (m.type === 'powerState') powerMessage(m);
  else if (m.type === 'alerts') alertsMessage(m);
  else if (m.type === 'rest') restMessage(m);
  else if (m.type === 'price') lightMessage(m);
  else if (m.type === 'weather') wxMessage(m);
  else if (m.type === 'energyDays') calMessage(m);
  else if (m.type === 'speedTest') testMessage(m);
  else if (m.type === 'eco') {
    for (const b of $('eco').children) { b.disabled = false; b.setAttribute('aria-pressed', b.dataset.m === m.mode); } $('eco-note').hidden = m.mode === 'normal' && !m.note;
    const cap = m.cap ? ' ' + T`Gráfica a ${num(m.cap)} W como mucho.` : '';
    put($('eco-note'), m.note || (m.light ? T('En Silencio con el juego.') + cap : m.mode === 'silencio' ? (m.was ? T`En Silencio. Antes gastaba ${num(m.was)} W.` : T('En Silencio.')) + cap : T('Al máximo.') + cap));
  }
  else if (m.type.startsWith('net')) netMessage(m);
  else if (m.type.startsWith('cine')) cineMessage(m);
  else if (m.type.startsWith('media')) mediaMessage(m);
  else if (m.type.startsWith('game')) gameMessage(m);
  else if (m.type.startsWith('launch')) launchMessage(m);
  else if (m.type.startsWith('srv')) srvMessage(m);
  else if (m.type === 'haList') homeList(m);
  else if (m.type === 'wallInstalled') wallDone(m);
  else if (m.type.startsWith('ha')) homeMessage(m);
  else if (m.type === 'fatal') put($('spec'), T`El motor de lectura se ha detenido: ${m.text}. Se vuelve a intentar solo.`);
  else if (m.type === 'tick') { const first = !tick; tick = m; if (dlg.open) { if (first) settingsFans(); ramDraw(); safe('Curvas', () => curvesDraw()); } safe('Historial', () => remember(m)); safe('Avisos', () => alertsTick(m)); if (!document.hidden) render(m); }
}
const short = s => s.replace(/\d+th Gen |Intel\(?R?\)? ?|Core\(?(TM)?\)? |NVIDIA |GeForce |\(TM\)|™/g, '').trim();
function hello(m) {
  info = m; cfg = m.config; if (m.laptop) METRICS.w.series[0].t = T('Total'); applyConfig();
  put($('spec'), [short(m.cpu), short(m.gpu), m.ram, m.board].filter(Boolean).join('  /  '));
  $('locked').hidden = m.admin;
  buildCores(m.cores);
  document.body.classList.remove('booting');
}
/* Casa, Cine y Servidor necesitan algo de fuera: no salen hasta que está conectado. ready lo manda el motor */
let ready = null;
const tabReady = t => !ready || (t === 'casa' ? ready.casa : t === 'servidor' ? ready.servidor : t !== 'cine' || ready.jelly || cfg.chats.includes('yt'));
const tabOn = t => t === 'pc' || (cfg.tabs.includes(t) && tabReady(t));
function applyConfig() {
  themeShow(cfg);
  rainLevel(); const no = (k, on) => document.body.classList.toggle('no-' + k, !on);
  no('media', cfg.media); no('power', cfg.powerButtons); no('guide', cfg.guide); no('chats', cfg.chats.some(k => k !== 'yt')); no('yt', cfg.chats.includes('yt')); no('dns', cfg.adguardUrl && (!ready || ready.dns)); no('jelly', !ready || ready.jelly); no('wx', cfg.city); no('srvweb', cfg.serverUrl);
  for (const b of $('view').children) b.hidden = !tabOn(b.dataset.v); $('view').hidden = [...$('view').children].filter(b => !b.hidden).length < 2;
  layApply(); buildHome(); chatsSet(); tiles.clear(); lightKey = ''; cineJelly(); if (!tabOn(view)) setView('pc'); else { watchHome(); alertsDraw(); }
}
/* El fondo puede fijar su propia lluvia desde Wallpaper Engine. */
function rainLevel() { Rain.level = window.wrRain ?? (cfg ? cfg.rain : 2); }
/* La gráfica principal es la primera. Con varias, cada una se llama por su modelo */
const gpu0 = m => m.gpus[0] || {}, gpuName = (m, g) => m.gpus.length > 1 ? short(g.name).replace(/AMD |^Radeon (?=RX)| Graphics$| Laptop GPU$/g, '').trim() : T('Gráfica');
function remember(m) {
  const st = m.disks.map(d => d.temp).filter(v => v != null);
  hist.push({ w: m.power.wall, cw: m.power.cpu, gw: m.power.gpuReal ? m.power.gpu : null, ct: m.cpu.temp, gt: gpu0(m).temp, st: st.length ? Math.max(...st) : null, bt: m.board, cu: m.cpu.load, gu: gpu0(m).load, ru: m.ram.used / m.ram.total * 100, nd: toMbit(m.net.down), nu: toMbit(m.net.up) });
  const last = hist[hist.length - 1], top = l => (top1(l) || {}).v ?? null; last.mt = top(m.ram.sticks); last.lt = top(m.probes.filter(p => p.liquid)); last.pt = top(m.psus.filter(p => p.temp != null).map(p => ({ v: p.temp })));
  if (hist.length > KEEP) hist.shift();
  Rain.heat = (m.power.wall - m.power.monitors - 85) / 260;
}
/* El modelo, debajo del título. Con varias gráficas cada tarjeta ya lleva el suyo. */
const model = s => (s || '').replace(/\((R|TM|C)\)|[®™]/gi, '').replace(/\d+th Gen /i, '').replace(/ (CPU )?@.*$| CPU$| \d+-Core Processor$| Processor$/i, '').replace(/^(NVIDIA|Intel|AMD) (?=GeForce|Core|Ryzen|Radeon|Arc)/i, '').replace(/\s+/g, ' ').trim();
function modelLine(id, full) { const e = $(id), t = model(full); put(e, t); e.title = full || ''; e.hidden = !t; }
function models(m) { modelLine('cpu-model', info && info.cpu); modelLine('gpu-model', m.gpus.length === 1 ? m.gpus[0].name : ''); }
/* Cada panel por su cuenta: si uno falla, los demás siguen */
function render(m) { if (resting) return; if (view === 'red') safe('Internet', netRender); if (view !== 'pc') return; for (const f of [power, models, chips, cpuNote, fans, store, apps, chart]) safe('Panel ' + f.name, () => f(m)); }

/* ---------- Consumo ---------- */
let lastWall = null; const BIG_PARTS = ['cpu', 'gpu', 'board'];
/* El desglose entero, con la fuente, sale al pasar el ratón por el consumo */
function powerTip(e) {
  const p = tick.power, unit = tick.psus.length === 1 ? tick.psus[0] : null, tier = { white: '80 Plus', bronze: 'Bronze', silver: 'Silver', gold: 'Gold', platinum: 'Platinum', titanium: 'Titanium' }[p.psuTier];
  Tip.show(e.clientX, e.clientY, T('Desglose del consumo'), [...PARTS.filter(x => p[x.k]).map(x => ({ c: `var(${x.c})`, v: num(p[x.k], 1) + ' W', t: x.t })),
    ...(p.loose ? [] : [{ v: num(p.psu) + ' %', t: T`de carga de la fuente, ${num(p.psuMax)} W ${tier}` }, { v: num(p.eff) + ' %', t: T('es lo que aprovecha a esta carga') }]), ...(p.psuReal && unit && !p.loose ? [{ v: num(p.dc) + ' W', t: T`medidos por la ${unit.name}` }] : [])]);
}
function power(m) {
  const p = m.power, sum = PARTS.reduce((a, x) => a + (p[x.k] || 0), 0) || 1;
  put($('wall'), num(p.wall));
  if (lastWall != null && Math.abs(p.wall - lastWall) > 25) { const h = $('hero'); h.classList.remove('jolt'); void h.offsetWidth; h.classList.add('jolt'); }
  lastWall = p.wall;
  put($('hero-sub'), p.loose ? T`de la batería, con un margen de ±${num(p.margin)} W` : T`del enchufe, con un margen de ±${num(p.margin)} W`); battery(m);

  const split = $('split'), body = $('parts').tBodies[0], short = [...PARTS.filter(x => BIG_PARTS.includes(x.k)), { t: T('Resto'), c: '--loss' }];
  if (!split.children.length) {
    for (const x of short) {
      const i = el('i', x.dark ? 'dark' : ''); i.style.setProperty('--c', `var(${x.c})`); i.style.setProperty('--on', `var(--on-${x.c.slice(2)},#fff)`); split.append(i);
      const tr = el('tr'), a = el('td'), sw = el('span', 'sw'); sw.style.setProperty('--c', `var(${x.c})`); a.append(sw, x.t);
      tr.append(a, el('td', 'how'), el('td', 'val')); body.append(tr);
    }
    for (const x of [split, $('parts'), $('hero')]) { x.addEventListener('pointermove', powerTip); x.addEventListener('pointerleave', () => Tip.hide()); }
  }
  const room = split.clientWidth, rest = PARTS.reduce((a, x) => a + (BIG_PARTS.includes(x.k) ? 0 : p[x.k] || 0), 0);
  short.forEach((x, n) => {
    const v = x.k ? p[x.k] || 0 : rest, i = split.children[n], tr = body.rows[n];
    i.hidden = v <= 0; i.style.flex = `${v} 0 0`;
    put(i, v / sum * room > 40 ? num(v / sum * 100) + ' %' : '');
    const real = x.k === 'cpu' ? p.cpuReal : x.k === 'gpu' && p.gpuReal;
    put(tr.cells[1], real ? T('medido') : T('estimado')); put(tr.cells[2], num(v, 1) + ' W');
  });
  split.setAttribute('aria-label', PARTS.filter(x => p[x.k]).map(x => T`${x.t} ${num(p[x.k])} vatios`).join(', '));

  put($('cost-now'), p.loose ? T('Nada, va con la batería') : T`${money(p.wall / 1000 * m.energy.price, 3)} por hora`);
  put($('cost-today'), `${num(m.energy.today, 2)} kWh, ${money(m.energy.todayEur, 2)}`);
  put($('cost-month'), `${num(m.energy.month, 2)} kWh, ${money(m.energy.monthEur, 2)}`); lightText();
  $('psu-box').hidden = !m.psus.length; $('psu-in').hidden = true; if (!m.psus.length) return;
  const one = m.psus.reduce((a, x) => (x.temp || 0) > (a.temp || 0) ? x : a), dd = $('psu-now');
  put(dd, [one.temp != null && num(one.temp) + ' °C', one.w != null && num(one.w) + ' W', one.rpm != null && (one.rpm ? num(one.rpm) + ' RPM' : T('ventilador parado'))].filter(Boolean).join(', ') || '–');
  dd.className = one.temp == null ? '' : hotClass(deg('', one.temp, '', cfg.psuWarn, cfg.psuCrit)).trim(); $('psu-box').title = m.psus.map(x => x.name).join(', ');
  $('psu-in').hidden = one.input == null && one.eff == null; put($('psu-in').lastElementChild, [one.input != null && num(one.input) + ' W', one.eff != null && T`${num(one.eff)} % útil`].filter(Boolean).join(', '));
}

/* ---------- CPU y GPU ---------- */
let coreBars = [];
function buildCores(cores) {
  const box = $('cores'); box.replaceChildren(); coreBars = [];
  const hybrid = cores.some(c => !c.p); let P = 0, E = 0;
  for (const c of cores) {
    const name = hybrid ? (c.p ? 'P' + ++P : 'E' + ++E) : String(++P), d = el('div', 'core' + (c.t.length > 1 ? ' p' : '')), b = el('div');
    for (const t of c.t) { const i = el('i'); b.append(i); coreBars[t] = i; }
    d.append(b, el('span', '', name)); box.append(d);
    d.addEventListener('pointermove', e => tick && Tip.show(e.clientX, e.clientY, T`Núcleo ${name}${hybrid ? c.p ? T(' (rendimiento)') : T(' (eficiencia)') : ''}`, c.t.map((t, n) => ({ v: num(tick.cpu.threads[t]) + ' %', t: c.t.length > 1 ? T`hilo ${n + 1}` : T('uso') }))));
    d.addEventListener('pointerleave', () => Tip.hide());
  }
}
const ghz = v => v == null ? '–' : num(v / 1000, 2) + ' GHz';
/* Temperatura en grande de una pieza, con su barra y el color de aviso */
const hotClass = x => !x ? '' : x.v >= x.crit ? ' crit' : x.v >= x.warn ? ' warn' : '';
function heat(id, t, m) {
  const x = tempList(m).find(l => l.t === t), bar = $(id + '-bar'), c = hotClass(x); put($(id + '-temp'), x ? num(x.v) : '–');
  $(id + '-heat').className = 'big heat' + c; heatBar(bar, id, x, c);
}
function heatBar(bar, id, x, c) {
  bar.style.setProperty('--c', `var(${c ? '--' + c.trim() : '--' + id})`); bar.firstChild.style.width = x ? Math.max(0, Math.min(100, x.pct)) + '%' : 0;
}
function chips(m) {
  put($('cpu-load'), num(m.cpu.load)); heat('cpu', T('Procesador'), m);
  put($('cpu-w'), num(m.power.cpu, 1) + ' W'); put($('cpu-mhz'), ghz(m.cpu.mhz));
  const wet = liquid(m); $('liquid-box').hidden = !wet; if (wet) { put($('liquid'), num(wet.v) + ' °C'); $('liquid').className = hotClass(deg('', wet.v, '', cfg.liquidWarn, cfg.liquidCrit)).trim(); $('liquid-box').title = wet.hub; }
  m.cpu.threads.forEach((v, i) => { if (coreBars[i]) coreBars[i].style.height = v + '%'; });
  const many = m.gpus.length > 1; $('gpu-one').hidden = many; $('gpu-cards').hidden = !many;
  if (many) { cards(m); return; }
  if (gpuCards.length) { document.querySelector('#gpu-one .vitals').insertBefore($('fps-box'), $('gpu-heat')); document.querySelector('#gpu-one .vram').append($('fps-why')); gpuCards = []; $('gpu-cards').replaceChildren(); }      // primero se rescata lo de los FPS, que está dentro de la ficha
  const g = gpu0(m); put($('gpu-load'), num(g.load)); heat('gpu', T('Gráfica'), m);
  put($('gpu-w'), g.w != null ? num(g.w, 1) + ' W' : T('Sin sensor')); put($('gpu-mhz'), ghz(g.mhz));
  put($('vram'), T`${num(g.used, 1)} de ${num(g.total, 0)} GB`);
  $('vram-meter').firstChild.style.width = (g.used / g.total * 100 || 0) + '%';
}
/* Con dos gráficas o más, una ficha para cada una. Los FPS van en la principal, que es la que juega */
let gpuCards = [];
function cards(m) {
  const box = $('gpu-cards'), key = m.gpus.map(g => g.name).join('|');
  if (gpuCards.key !== key) {
    $('gpu-one').append($('fps-box'), $('fps-why')); box.replaceChildren(); box.classList.toggle('three', m.gpus.length > 2);
    gpuCards = m.gpus.map((g, i) => {
      const d = el('section', 'gcard'), h = el('h3', '', gpuName(m, g)), v = el('div', 'vitals'), load = el('p', 'big'), hot = el('p', 'big heat'), bar = el('div', 'meter heatbar'), dl = el('dl', 'facts'), dd = {}; h.title = g.name;
      if (g.inside) h.append(el('small', '', T('integrada')));
      load.append(el('span'), el('small', '', '%')); hot.append(el('span'), el('small', '', '°C')); v.append(load); if (!i) v.append($('fps-box')); v.append(hot); bar.append(el('i'));
      for (const [k, t] of [['w', T('Consumo')], ['mhz', T('Velocidad')], ['mem', T('Memoria')], ['rpm', T('Ventilador')]]) { const x = el('div'); x.append(el('dt', '', t), dd[k] = el('dd')); dl.append(x); }
      d.append(h, v, bar, dl); if (!i) d.append($('fps-why')); box.append(d); return { load, hot, bar, dd };
    }); gpuCards.key = key;
  }
  m.gpus.forEach((g, i) => {
    const c = gpuCards[i], x = g.temp == null ? null : deg('', g.temp, '', cfg.gpuWarn, cfg.gpuCrit), hc = hotClass(x), set = (k, on, t) => { c.dd[k].parentElement.hidden = !on; if (on) put(c.dd[k], t); };
    put(c.load.firstChild, num(g.load)); c.hot.hidden = c.bar.hidden = !x; if (x) { put(c.hot.firstChild, num(x.v)); c.hot.className = 'big heat' + hc; heatBar(c.bar, 'gpu', x, hc); }
    set('w', g.w != null, num(g.w, 1) + ' W'); set('mhz', g.mhz != null, ghz(g.mhz)); set('mem', g.total > 0, T`${num(g.used, 1)} de ${num(g.total, 0)} GB`); set('rpm', g.rpm != null, g.rpm ? num(g.rpm) + ' RPM' : T('Parado'));
  });
}

/* ---------- Listas con medidor ---------- */
function meters(box, items) {
  while (box.children.length > items.length) box.lastChild.remove();
  items.forEach((x, i) => {
    let d = box.children[i];
    if (!d) { d = el('div'); const r = el('div', 'row'); r.append(el('span'), el('strong')); const mt = el('div', 'meter'); mt.append(el('i')); d.append(r, mt); box.append(d); }
    const cls = x.v >= x.crit ? 'bad crit' : x.v >= x.warn ? 'bad warn' : ''; if (d.className !== cls) d.className = cls;
    put(d.firstChild.firstChild, x.t); put(d.firstChild.lastChild, x.text);
    const bar = d.children[1]; bar.style.setProperty('--c', cls ? '' : `var(${x.c})`); bar.firstChild.style.width = Math.max(0, Math.min(100, x.pct)) + '%';
  });
}
const deg = (t, v, c, warn, crit) => ({ t, v, c, warn, crit, text: num(v) + ' °C', pct: (v - 20) / 80 * 100 });
/* La más alta de una lista de medidas, o nada si no hay */
const top1 = l => l.reduce((a, x) => !a || x.v > a.v ? x : a, null), liquid = m => top1(m.probes.filter(p => p.liquid));
const letters = d => d.letters || T('Disco');
function tempList(m) {
  const l = [];
  if (m.cpu.temp != null) l.push(deg(T('Procesador'), m.cpu.temp, '--cpu', cfg.cpuWarn, cfg.cpuCrit));
  for (const g of m.gpus) if (g.temp != null) l.push(deg(gpuName(m, g), g.temp, '--gpu', cfg.gpuWarn, cfg.gpuCrit));
  for (const d of m.disks) if (d.temp != null) l.push(deg(`SSD ${letters(d)}`, d.temp, '--ssd', cfg.ssdWarn, cfg.ssdCrit));
  if (m.board != null) l.push(deg(T('Placa base'), m.board, '--board', cfg.boardWarn, cfg.boardCrit));
  const ram = top1(m.ram.sticks), wet = liquid(m), unit = top1(m.psus.filter(p => p.temp != null).map(p => ({ v: p.temp })));
  if (ram) l.push(deg(T('Memoria RAM'), ram.v, '--ram', cfg.ramWarn, cfg.ramCrit));
  if (wet) l.push(deg(T('Líquido'), wet.v, '--liquid', cfg.liquidWarn, cfg.liquidCrit));
  if (unit) l.push(deg(T('Fuente'), unit.v, '--loss', cfg.psuWarn, cfg.psuCrit));
  return l;
}
function storeList(m) {
  const r = m.ram.used / m.ram.total * 100, l = [{ t: 'RAM', v: r, warn: 90, crit: 97, c: '--ram', pct: r, text: T`${num(m.ram.used, 1)} de ${num(m.ram.total)} GB` }];
  for (const d of m.disks) if (d.total) { const p = d.used / d.total * 100; l.push({ t: letters(d), v: p, warn: 90, crit: 96, c: '--ssd', pct: p, text: T`${num(d.total - d.used)} GB libres`, d }); } else l.push({ t: letters(d), v: 0, warn: 90, crit: 96, c: '--ssd', pct: 0, text: T('Sin letra'), d });
  return l;
}
const flowRate = v => v >= 100 ? num(v) + ' MB/s' : v >= .1 ? num(v, 1) + ' MB/s' : num(v * 1024) + ' KB/s';
/* Lo que el programa de la marca sepa de los módulos */
const ramMore = r => [r.timings && { v: r.timings, t: T('velocidad y latencias') }, r.volts && { v: r.volts + ' V', t: 'VDD / VDDQ / VPP' }, r.w && { v: num(r.w, 1) + ' W', t: T('de consumo') }, r.from && { v: r.from, t: T('es quien da estos datos') }].filter(Boolean);
function diskTip(e, i) {
  if (tick && !i && tick.ram.sticks.length) { Tip.show(e.clientX, e.clientY, T('Memoria RAM'), tick.ram.sticks.map((s, n) => ({ v: num(s.v) + ' °C', t: s.name.replace(/ \(#\d+\)$/, '') || T`módulo ${n + 1}` })).concat(ramMore(tick.ram))); return; }
  const d = tick && storeList(tick)[i]?.d; if (!d) { Tip.hide(); return; }
  Tip.show(e.clientX, e.clientY, d.model || letters(d), [...(d.total ? [{ v: `${num(d.used)} GB`, t: T`usados de ${num(d.total)} GB` }] : []), { v: flowRate(d.read), t: T('de lectura') }, { v: flowRate(d.write), t: T('de escritura') }, { v: num(d.busy) + ' %', t: T('del tiempo ocupado') }]);
}
function store(m) {
  const l = storeList(m), box = $('store'); meters(box, l);
  l.forEach((x, i) => {
    const d = box.children[i]; if (!d.note) { d.append(d.note = el('p', 'note')); d.addEventListener('pointermove', e => diskTip(e, i)); d.addEventListener('pointerleave', () => Tip.hide()); }
    const ram = !x.d && top1(m.ram.sticks), hot = ram ? deg('', ram.v, '', cfg.ramWarn, cfg.ramCrit) : x.d && x.d.temp != null && deg('', x.d.temp, '', cfg.ssdWarn, cfg.ssdCrit); put(d.note, !x.d ? T`${num(x.pct)} % en uso` + (ram ? ', ' + hot.text : '') : hot ? hot.text : T('Sin sensor')); d.note.className = 'note' + hotClass(hot);
  });
  put($('net-down'), flowRate(m.net.down)); put($('net-up'), flowRate(m.net.up));
  $('board-box').hidden = m.board == null; if (m.board != null) { put($('board-temp'), num(m.board) + ' °C'); $('board-temp').className = hotClass(deg('', m.board, '', cfg.boardWarn, cfg.boardCrit)).trim(); }
}

/* ---------- Ventiladores ---------- */
/* Un concentrador que se ha detectado pero no da sus ventiladores: por qué */
const hubText = h => h.state === 'cerrado' ? T`${h.name}: abre ${h.program} para ver sus datos.` : h.state === 'ocupado' ? T`${h.name}: lo está usando ${h.program}. Se puede leer a la vez desde Ajustes, Sensores.`
  : h.state === 'a medias' ? T`${h.name}: cierra ${h.program} del todo y ábrelo otra vez para ver también sus temperaturas.` : h.state === 'callado' ? T`${h.name}: no contesta.` : h.state === 'no' ? T`${h.name}: todavía no se puede leer, solo desde ${h.program}.` : '';
const spin = [];
function blades(n) {
  let s = ''; for (let i = 0; i < n; i++) s += `<path transform="rotate(${360 / n * i} 20 20)" d="M20 17.5C18 12 19 6.500 24 4.500 28 7 27.500 13 22 18.200Z"/>`;
  return `<svg viewBox="0 0 40 40" aria-hidden="true"><circle class="ring" cx="20" cy="20" r="18.500"/><g class="rot">${s}<circle cx="20" cy="20" r="3.600"/></g></svg>`;
}
/* Al pulsar el nombre se cambia ahí mismo. En el fondo no se puede escribir: se abren los Ajustes. */
let fanEdit = null;
function fanRename(b, id) {
  if (wallpaper) { askSettings('sensores'); return; } if (fanEdit) return;
  const i = el('input'), was = b.textContent; let done = false; i.type = 'text'; i.maxLength = 28; i.value = was; i.setAttribute('aria-label', T`Nombre del ventilador «${was}»`);
  const end = save => {
    if (done) return; done = true; const v = i.value.trim(), back = document.activeElement === i; fanEdit = null; i.remove(); b.hidden = false; if (back) b.focus();
    if (!save || v === was) return;
    const names = { ...cfg.fanNames }; if (v) names[id] = v; else delete names[id];
    cfg = { ...cfg, fanNames: names }; if (v) { put(b, v); const f = tick && tick.fans.find(x => x.id === id); if (f) { f.name = v; f.from = null; } } send({ type: 'config', config: cfg });
  };
  i.addEventListener('keydown', e => { if (e.key === 'Enter') end(true); else if (e.key === 'Escape') { e.stopPropagation(); end(false); } }); i.addEventListener('blur', () => end(true));
  fanEdit = i; b.hidden = true; b.before(i); i.focus(); i.select();
}
let fanKey = null, fanRows = [], probeRow = null;
/* Los programas tardan unos segundos en contestar: el aviso no sale antes. Sin permisos ya sale el otro */
let noTemp = 0;
function cpuNote(m) { noTemp = m.cpu.temp == null ? noTemp + 1 : 0; $('cpu-none').hidden = noTemp < 20 || !info || !info.admin; }
function fans(m) {
  const many = m.gpus.length > 1, all = m.fans.filter(f => !many || !f.gpu), hubs = m.hubs.filter(h => h.state && hubText(h)), wet = liquid(m), probes = m.probes.filter(p => p !== wet), key = probes.map(p => p.id).join() + '|' + all.map(f => f.id).join() + '|' + many + (m.cpu.temp == null) + '|' + hubs.map(h => h.name + h.state).join();
  if (fanKey !== key && fanEdit) return;      // mientras se escribe un nombre no se rehace la lista
  if (fanKey !== key) {      // cada uno en el panel de su pieza; los de la caja van con el procesador
    fanKey = key; spin.length = 0; $('cpu-fans').replaceChildren(); $('gpu-fans').replaceChildren();
    fanRows = all.map(f => {
      const d = el('div', 'fan'); d.innerHTML = blades(f.pump ? 3 : 7);          // SVG propio, sin datos externos
      const n = el('div'), b = el('button', 'fname'); b.type = 'button'; b.addEventListener('click', () => fanRename(b, f.id)); n.append(b, el('em')); const v = el('strong'); v.append(el('span'), el('small', '', 'RPM')); d.append(n, v); $(f.gpu ? 'gpu-fans' : 'cpu-fans').append(d);
      spin.push({ g: d.querySelector('.rot'), a: 0, rpm: 0 }); return d;
    });
    $('cpu-fans').classList.toggle('many', all.filter(f => !f.gpu).length > 6);
    if (probes.length) { probeRow = el('p', 'note probes'); $('cpu-fans').append(probeRow); }
    for (const h of hubs) $('cpu-fans').append(el('p', 'note', hubText(h)));
    if (info && info.admin && m.cpu.temp != null && !hubs.some(h => h.state !== 'a medias') && !all.some(f => !f.gpu)) $('cpu-fans').append(el('p', 'note', T('Los ventiladores salen con el programa de tu placa o de tu concentrador abierto.')));
  }
  if (probes.length) put(probeRow, probes.map(p => `${p.name}: ${num(p.v)} °C`).join(' · '));
  all.forEach((f, i) => {
    const d = fanRows[i], off = !f.rpm; d.classList.toggle('off', off); spin[i].rpm = f.rpm;
    const b = d.querySelector('.fname'), tip = f.from ? T`Nombre de ${f.from}. Pulsa para cambiarlo.` : T('Pulsa para cambiar el nombre.');
    put(b, f.gpu && f.name === T('Gráfica') ? T('Ventilador') : f.name); if (b.title !== tip) b.title = tip; put(d.children[1].lastChild, f.hub ? off ? T`${f.hub}, parado` : f.hub : off ? T('parado, no hace falta') : f.ctl === 'modo' ? f.pct ? T`al ${num(f.pct)} %, por el modo` : T('por el modo') : f.ctl === 'activa' || f.ctl === 'peligro' ? f.pct ? T`al ${num(f.pct)} %, tu curva` : T('con tu curva') : f.pct ? T`al ${num(f.pct)} %` : '');
    put(d.children[2].firstChild, num(f.rpm));
  });
}
Rain.onFrame(dt => { for (const s of spin) if (s.rpm) { s.a = (s.a + s.rpm * .12 * dt) % 360; s.g.style.transform = `rotate(${s.a.toFixed(1)}deg)`; } });

/* ---------- Programas ---------- */
const icons = {}, rowCache = new Map(); let hovering = false;
function setIcon(r, id) { if (!icons[id] || r.icon) return; const i = new Image(); i.alt = ''; i.src = icons[id]; r.box.firstChild.replaceWith(i); r.icon = true; }
function row(a) {
  let r = rowCache.get(a.id); if (r) return r;
  const tr = el('tr'), n = el('td'), box = el('div', 'name'); box.append(el('u'), el('span')); n.append(box);
  const w = el('td', 'w'), wt = el('span'), bar = el('i'); w.append(wt, bar);
  tr.append(n, w, el('td'), el('td'), el('td')); r = { tr, box, wt, bar, a };
  tr.addEventListener('pointermove', e => { const x = r.a; Tip.show(e.clientX, e.clientY, x.name, [
    { v: num(x.w, 1) + ' W', t: T('por su actividad') }, { v: num(x.io, 1) + ' MB/s', t: T('lectura y escritura') }, { v: num(x.vram) + ' MB', t: T('memoria de vídeo') }, { v: num(x.n), t: x.n === 1 ? T('proceso') : T('procesos') }]); });
  tr.addEventListener('pointerleave', () => Tip.hide());
  rowCache.set(a.id, r); setIcon(r, a.id); return r;
}
const pctTxt = v => v < .05 ? '0' : num(v, v < 10 ? 1 : 0);
function cell(td, t, zero) { put(td, t); td.classList.toggle('zero', zero); }
function apps(m) {
  const q = ui.q.toLowerCase(), all = m.apps, list = all.filter(a => (ui.scope === 'all' || a.open) && (!q || a.name.toLowerCase().includes(q)));
  list.sort((a, b) => ui.sort === 'name' ? a.name.localeCompare(b.name, LOC) * ui.dir : (a[ui.sort] - b[ui.sort]) * ui.dir || a.name.localeCompare(b.name, LOC));
  const top = Math.max(3, ...list.map(a => a.w)), rows = list.slice(0, 200).map(a => {
    const r = row(a), c = r.tr.cells; r.a = a;
    put(r.box.lastChild, a.name); put(r.wt, num(a.w, 1)); r.wt.parentElement.classList.toggle('zero', a.w < .05); r.bar.style.width = a.w < .05 ? 0 : a.w / top * 100 + '%';
    cell(c[2], pctTxt(a.cpu) + ' %', a.cpu < .05); cell(c[3], pctTxt(a.gpu) + ' %', a.gpu < .05); cell(c[4], a.ram >= 1024 ? num(a.ram / 1024, 1) + ' GB' : num(a.ram) + ' MB', false);
    return r.tr;
  });
  // Con el ratón encima no se reordena: así no se escapa la fila que estás mirando.
  const body = $('rows'), now = [...body.children], same = now.length === rows.length && now.every(x => rows.includes(x));
  if (!(hovering && same) && !(same && now.every((x, i) => x === rows[i]))) body.replaceChildren(...rows);
  const alive = new Set(all.map(a => a.id)); for (const id of rowCache.keys()) if (!alive.has(id)) rowCache.delete(id);
  const e = $('empty'); e.hidden = rows.length > 0; put(e, q ? T`Ningún programa coincide con «${ui.q}».` : T('No hay ningún programa con ventana abierta.'));
}

/* Los totales salen al pasar el ratón por el título */
function appsTip(x, y) {
  const all = tick.apps, w = l => l.reduce((s, a) => s + a.w, 0), open = all.filter(a => a.open), back = all.filter(a => !a.open), W = v => num(v, 1) + ' W';
  Tip.show(x, y, T('Reparto estimado de lo que suben CPU y GPU'), [{ v: W(w(open)), t: T`los ${open.length} abiertos` }, { v: W(w(back)), t: T`los ${back.length} en segundo plano` }, { v: W(Math.max(0, tick.power.wall - w(all))), t: T('la base del PC') }, { v: W(tick.power.wall), t: T('en total') }]);
}
$('h-apps').addEventListener('pointermove', e => { if (tick) appsTip(e.clientX, e.clientY); }); $('h-apps').addEventListener('pointerleave', () => Tip.hide());
$('h-apps').addEventListener('focus', () => { const r = $('h-apps').getBoundingClientRect(); if (tick && $('h-apps').matches(':focus-visible')) appsTip(r.left, r.bottom); }); $('h-apps').addEventListener('blur', () => Tip.hide());
$('find').addEventListener('click', () => { const s = $('search'), open = s.hidden; s.hidden = !open; $('find').setAttribute('aria-expanded', open); if (open) s.focus(); else if (ui.q) { s.value = ui.q = ''; if (tick) apps(tick); } });
$('search').addEventListener('keydown', e => { if (e.key === 'Escape') { $('find').click(); $('find').focus(); } });

/* ---------- Historial ---------- */
function chart() {
  if (view !== 'pc') return;
  const l = ui.metric === 'l'; $('range').hidden = $('legend').hidden = $('chart').parentElement.hidden = l; $('light').hidden = $('light-day').hidden = !l; if (l) { lightChart(); return; }
  const M = METRICS[ui.metric], now = hist[hist.length - 1] || {}, series = M.series.filter(s => hist.some(h => h[s.k] != null)), box = $('legend');
  const key = ui.metric + series.map(s => s.k); if (box.dataset.key !== key) { box.dataset.key = key; box.replaceChildren(...series.map(s => { const li = el('li'), i = el('i', s.dash ? 'dash' : ''); i.style.setProperty('--c', `var(${s.c})`); li.append(i, s.t, el('b')); return li; })); }
  series.forEach((s, i) => put(box.children[i].lastChild, now[s.k] == null ? '–' : M.format(now[s.k])));
  Chart.set({ ...M, series, data: hist, span: ui.range });
}

/* ---------- Controles ---------- */
function seg(id, fn) { $(id).addEventListener('click', e => { const b = e.target.closest('button'); if (!b) return; for (const x of $(id).children) x.setAttribute('aria-pressed', x === b); fn(b.dataset.v); }); }
$('test-go').addEventListener('click', () => { $('test-go').disabled = true; setTimeout(() => { if (!testPhase) $('test-go').disabled = false; }, 4000); send({ type: 'red', v: 'medir' }); });
$('eco').addEventListener('click', e => { const b = e.target.closest('button'), all = [...$('eco').children]; if (!b || b.getAttribute('aria-pressed') === 'true') return; for (const x of all) x.disabled = true; send({ type: 'ahorro', v: b.dataset.m }); setTimeout(() => { for (const x of all) x.disabled = false; }, 8000); });
seg('metric', v => { ui.metric = v; chart(); }); seg('range', v => { ui.range = +v; chart(); }); seg('light-day', v => { lightDay = v; chart(); });
seg('scope', v => { ui.scope = v; $('apps-scroll').scrollTop = 0; if (tick) apps(tick); });
$('search').addEventListener('input', e => { ui.q = e.target.value.trim(); if (tick) apps(tick); });
$('cols').addEventListener('click', e => {
  const th = e.target.closest('th'); if (!th) return; const k = th.dataset.k;
  ui.dir = ui.sort === k ? -ui.dir : k === 'name' ? 1 : -1; ui.sort = k;
  for (const x of $('cols').children) x === th ? x.setAttribute('aria-sort', ui.dir < 0 ? 'descending' : 'ascending') : x.removeAttribute('aria-sort');
  if (tick) { const h = hovering; hovering = false; apps(tick); hovering = h; }
});
$('rows').addEventListener('pointerenter', () => hovering = true); $('rows').addEventListener('pointerleave', () => hovering = false);
$('elevate').addEventListener('click', () => send({ type: 'elevate' })); $('cpu-none').querySelector('button').addEventListener('click', () => askSettings('sensores'));

const form = $('form'), dlg = $('settings');
buildOff(); buildChats();
$('open-settings').addEventListener('click', () => askSettings());
function openSettings(page) {
  if (!cfg) { setWait = page || ''; return; } if (page) settingsPage(page); if (dlg.open) return;
  settingsFill();
  launchList = null; launchPick.clear(); $('launch-find').value = ''; launchChoices(); exeReset(); send({ type: 'catalogo' });
  settingsClean(); dlg.returnValue = ''; dlg.showModal(); $('tab-' + setPage).focus();
}
function autoStart(m) {
  const c = $('autostart'); c.checked = m.on; c.disabled = !m.admin;
  put($('autostart-hint'), m.error ? T`No se ha podido cambiar: ${m.error}` : m.admin ? T('Arranca oculto y con permisos, sin preguntar. Copia el programa a Archivos de programa.') : T('Para cambiarlo, abre Wattrunner con permisos de administrador.'));
}
$('autostart').addEventListener('change', e => { e.target.disabled = true; send({ type: 'autostart', value: e.target.checked }); });
dlg.addEventListener('close', () => {
  const token = $('ha-token').value.trim(); $('ha-token').value = '';
  const pulse = $('pulse-token').value.trim(); $('pulse-token').value = '';
  const agUser = $('ag-user').value.trim(), agPass = $('ag-pass').value; $('ag-pass').value = '';
  themeShow(cfg);
  if (dlg.returnValue !== 'save') { if (info && info.first) { info.first = false; send({ type: 'config', config: cfg }); } return; }
  if (info) info.first = false;
  cfg = settingsRead();
  send({ type: 'config', config: cfg }); if (token) send({ type: 'haToken', v: token }); if (pulse) send({ type: 'pulseToken', v: pulse }); if (agUser && agPass) send({ type: 'adguardLogin', user: agUser, v: agPass });
});

$('lights-move').addEventListener('click', () => moveLights(!moving));
buildMedia(); buildCinema(); buildWeather(); buildSettings(); buildAlerts(); buildEnergy(); buildRest(); buildPanels(); buildStart(); seg('view', v => { if (edit) editEnd(false); setView(v); }); setInterval(() => { watchHome(); watchServer(); watchNet(); watchMedia(); watchCinema(); }, 8000);
document.addEventListener('visibilitychange', () => { watchHome(); watchServer(); watchNet(); watchMedia('abrir'); watchCinema('abrir'); });
$('ag-user').addEventListener('input', e => $('ag-pass').required = !!e.target.value.trim()); $('ag-pass').addEventListener('input', e => $('ag-user').required = !!e.target.value);
$('launch-find').addEventListener('input', launchChoices); $('launch-find').addEventListener('keydown', e => { if (e.key === 'Enter') e.preventDefault(); });
$('exe-find').addEventListener('input', exeDraw); $('exe-find').addEventListener('keydown', e => { if (e.key === 'Enter') e.preventDefault(); });
$('exe-scan').addEventListener('click', exeScan); $('exe-pick').addEventListener('click', () => send({ type: 'exePick', v: '' }));
$('launch-edit').addEventListener('click', () => askSettings('juegos'));
seg('game-span', v => { gameSpan = v; gamesDraw(); }); seg('game-sort', v => { gameSort = v; gamesDraw(); });
buildGameCard(); $('game-chip').addEventListener('click', () => { gameOnly = ''; gamesDraw(); });
seg('cine-kind', v => { cineKind = v; cineDraw(); });
seg('net-scope', v => { netScope = +v; if (netLast) netApps(); });
$('net-rows').addEventListener('pointerenter', () => netHover = true); $('net-rows').addEventListener('pointerleave', () => netHover = false);
$('dns-settings').addEventListener('click', () => askSettings('internet'));
$('srv-settings').addEventListener('click', () => askSettings('servidor'));
$('srv-web').addEventListener('click', () => send({ type: 'web', v: 'servidor' }));
$('lights-off').addEventListener('click', () => send({ type: 'luz', v: 'todo' }));
$('home-settings').addEventListener('click', () => askSettings('casa'));

const clock = () => { put($('clock'), timeTx(new Date())); restDraw(); };
clock(); setInterval(clock, 5000);
document.addEventListener('visibilitychange', () => { if (!document.hidden && tick) render(tick); if (!document.hidden && view === 'juegos') gamesDraw(); });
if (host) { host.addEventListener('message', e => safe('Mensaje ' + (e.data && e.data.type), () => handle(e.data))); send({ type: 'ready' }); }
