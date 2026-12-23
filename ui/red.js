'use strict';
/* Vista «Internet»: velocidad, respuesta de la conexión, programas que usan la red y AdGuard Home. */
let netKey = false, netLast = null, netScope = 0, netHover = false, netDns = false;
const pings = [], netRows = new Map(), PING_KEEP = 3600;
const SpeedChart = makeChart('net-speed'), PingChart = makeChart('net-ping');
const SPEED = { unit: 'Mb/s', floor: 5, format: v => mbit(v) + ' Mb/s', series: [{ k: 'nd', t: T('Bajada'), c: '--cpu', fill: true }, { k: 'nu', t: T('Subida'), c: '--gpu' }] };
const PING = { unit: 'ms', floor: 20, format: v => ms(v), series: [{ k: 'far', t: 'Internet', c: '--volt' }, { k: 'near', t: 'Router', c: '--board' }] };
const mbit = v => num(v, v < 10 ? 1 : 0);
const ms = v => v == null ? T('Sin respuesta') : v < 1 ? T('menos de 1 ms') : num(v) + ' ms';
const bits = b => b * 8 >= 1e6 ? mbit(b * 8 / 1e6) + ' Mb/s' : b * 8 >= 1e3 ? num(b * 8 / 1e3) + ' Kb/s' : '0';
const netSize = b => b >= 1e9 ? num(b / 1e9, 1) + ' GB' : b >= 1e6 ? num(b / 1e6, b < 1e7 ? 1 : 0) + ' MB' : num(b / 1e3) + ' KB';

let testList = [], testPhase = '', testError = '';
let testOokla = false;
function testMessage(m) {
  if (m.phase) {
    if (m.phase !== testPhase && m.phase === 'ms') { put($('test-d'), '–'); put($('test-u'), '–'); }
    testPhase = m.phase; if (m.phase !== 'ms') put($(m.phase === 'down' ? 'test-d' : 'test-u'), mbit(m.v));
  } else { testPhase = ''; testList = m.list; testOokla = m.ookla; testError = m.error || ''; }
  testDraw();
}
/* La última bajada frente a la media de las anteriores: hacen falta 3 para saber qué es lo habitual */
function testDrop() { const l = testList.slice(1).filter(x => x.by === testList[0].by); return l.length < 3 ? 0 : testList[0].down / (l.reduce((a, x) => a + x.down, 0) / l.length) - 1; }
function testVerdict() {
  const d = testDrop(), r = testList[0], used = [r.by === 'speedtest' ? T`Speedtest, servidor ${r.server}.` : !r.by ? '' : testOokla ? T('Medido con Cloudflare, porque Speedtest no ha respondido.') : T('Medido con Cloudflare.'), T`Ha usado ${netSize(r.mb * 1e6)}.`].filter(Boolean).join(' '); if (testList.filter(x => x.by === r.by).length < 4) return used;
  return d <= -.15 ? T`La bajada está un ${num(-d * 100)} % por debajo de lo habitual.` : d >= .15 ? T`La bajada está un ${num(d * 100)} % por encima de lo habitual.` : T('La bajada es la habitual.');
}
/* Una pareja de barras por prueba, de la más antigua a la última */
function testBars() {
  const l = testList.slice(0, 24).reverse(), max = Math.max(10, ...l.map(x => Math.max(x.down, x.up))), raw = max / 5, p = 10 ** Math.floor(Math.log10(raw)), step = [1, 2, 2.5, 5, 10].map(m => m * p).find(s => s >= raw), top = Math.ceil(max / step - 1e-9) * step;
  const axis = el('div', 'axis'), cols = el('div', 'cols'), every = Math.ceil(l.length / 8); for (let v = 0; v <= top + step / 9; v += step) { const s = el('span', '', num(v)); s.style.bottom = v / top * 100 + '%'; axis.append(s); }
  l.forEach((x, i) => {
    const c = el('div', 'col'), d = new Date(x.t * 1000), today = d.toDateString() === new Date().toDateString(), last = i === l.length - 1;
    for (const [k, color] of [['down', '--cpu'], ['up', '--gpu']]) { const b = el('i'); b.style.height = x[k] / top * 100 + '%'; b.style.background = `var(${color})`; c.append(b); }
    c.classList.toggle('cur', last); if ((l.length - 1 - i) % every === 0) c.append(el('em', '', today ? timeTx(d) : dateTx(d, { day: 'numeric', month: 'short' })));
    c.addEventListener('pointermove', e => Tip.show(e.clientX, e.clientY, cap(ago(x.t)), [{ c: 'var(--cpu)', v: mbit(x.down) + ' Mb/s', t: T('de bajada') }, { c: 'var(--gpu)', v: mbit(x.up) + ' Mb/s', t: T('de subida') }, { v: ms(x.ms), t: T('de respuesta') }, { v: ms(x.busy), t: T('con la red ocupada') }, { v: x.server || '', t: '' }]));
    c.addEventListener('pointerleave', () => Tip.hide()); cols.append(c);
  });
  $('test-bars').replaceChildren(axis, cols); $('test-bars').setAttribute('aria-label', T`Bajada y subida en Mb/s de las últimas ${l.length} pruebas`);
}
function testDraw() {
  const b = $('test-go'), r = testList[0]; b.disabled = !!testPhase; put(b, testPhase ? T('Midiendo…') : T('Medir'));
  $('test-d').classList.toggle('running', testPhase === 'down'); $('test-u').classList.toggle('running', testPhase === 'up');
  put($('test-note'), testPhase ? { ms: T('Midiendo la respuesta…'), down: T('Midiendo la bajada…'), up: T('Midiendo la subida…') }[testPhase] : testError || (r ? `${cap(ago(r.t))}. ${testVerdict()}` : T`Mide con ${testOokla ? 'Speedtest' : 'Cloudflare'}. Tarda unos 20 segundos y usa muchos datos: mejor sin descargas ni juegos en marcha.`));
  $('test-note').classList.toggle('low', !testPhase && !testError && testDrop() <= -.15);
  if (testPhase) return;
  $('test-facts').hidden = $('test-bars').hidden = !r; $('test-empty').hidden = !!r; if (!r) { put($('test-d'), '–'); put($('test-u'), '–'); return; }
  put($('test-d'), mbit(r.down)); put($('test-u'), mbit(r.up));
  const mean = k => mbit(testList.reduce((a, x) => a + x[k], 0) / testList.length), rows = [[T('Respuesta tranquila'), ms(r.ms)], [T('Con la red ocupada'), ms(r.busy)]];
  if (testList.length > 1) rows.push([T('Media de bajada'), mean('down') + ' Mb/s'], [T('Media de subida'), mean('up') + ' Mb/s']);
  facts($('test-facts'), rows); testBars();
}
function netMessage(m) {
  if (m.type === 'netState') { netLast = m; pings.push({ near: m.near, far: m.far }); if (pings.length > PING_KEEP) pings.shift(); if (view === 'red' && !document.hidden) { netLink(); netApps(); } }
  else if (m.type === 'netDns') { netDns = true; dnsError(''); dns(m); }
  else if (m.type === 'netDnsStatus') {
    netKey = m.hasKey;
    if (m.error === 'clave') dnsError(T('Para ver los anuncios bloqueados, añade en Ajustes tu usuario de AdGuard Home.'), true);
    else if (m.error === 'rechazada') dnsError(T('AdGuard no acepta el usuario o la contraseña. Cámbialos en Ajustes.'), true);
    else if (m.error === 'direccion') dnsError(T('Falta la dirección de AdGuard en Ajustes.'), true);
    else if (m.error) dnsError(T`${m.error} Se vuelve a intentar solo.`);
    else if (!netDns) dnsError(T('Conectando con AdGuard…'));
  }
}
/* Con cada lectura general llega la velocidad total del PC */
function netRender() {
  const now = hist[hist.length - 1]; if (!now) return;
  put($('net-d'), mbit(now.nd)); put($('net-u'), mbit(now.nu));
  SpeedChart.set({ ...SPEED, data: hist, span: 300 });
}
function facts(box, rows) {
  if (box.children.length !== rows.length) box.replaceChildren(...rows.map(([t]) => { const d = el('div'); d.append(el('dt', '', t), el('dd')); return d; }));
  rows.forEach(([, v], i) => put(box.children[i].lastChild, v));
}
function netLink() {
  const w = pings.slice(-60), ok = w.filter(p => p.far != null), lost = (w.length - ok.length) / w.length * 100;
  // «Cortado» solo tras tres fallos seguidos: un ping suelto se pierde a veces sin que pase nada
  const end = w.slice(-3), down = k => end.length === 3 && end.every(p => p[k] == null);
  const avg = ok.length ? ok.reduce((a, p) => a + p.far, 0) / ok.length : null;
  const jitter = ok.length > 1 ? ok.slice(1).reduce((a, p, i) => a + Math.abs(p.far - ok[i].far), 0) / (ok.length - 1) : null;
  const [cls, text] = down('far') ? down('near') ? ['crit', T('El router no responde')] : ['crit', T('El router va bien, pero no hay Internet')]
    : lost >= 5 ? ['warn', T('Se pierden datos')] : avg > 80 ? ['warn', T('Internet responde lento')] : avg == null ? ['', T('Midiendo…')] : ['', T('Conexión correcta')];
  const s = $('net-status'); s.className = 'netstate ' + cls; put(s, text);
  put($('net-ms'), netLast.far == null ? '–' : netLast.far < 1 ? '<1' : num(netLast.far));
  facts($('net-facts'), [[T('Media del último minuto'), avg == null ? '–' : num(avg, 1) + ' ms'], [T('Variación'), jitter == null ? '–' : num(jitter, 1) + ' ms'], [T('Datos perdidos'), num(lost, lost && lost < 10 ? 1 : 0) + ' %'], ['Router', ms(netLast.near)]]);
  PingChart.set({ ...PING, data: pings, span: 300 });
}
function netRow(id) {
  let r = netRows.get(id); if (r) return r;
  const tr = el('tr'), n = el('td'), box = el('div', 'name'); box.append(el('u'), el('span')); n.append(box); tr.append(n, el('td'), el('td'), el('td'));
  r = { tr, box };
  tr.addEventListener('pointermove', e => { const a = r.a; Tip.show(e.clientX, e.clientY, a.name, [['Internet', 0], [T('Red de casa'), 2]].flatMap(([t, o]) => [{ v: netSize(a.total[o]), t: T`bajados, ${t}` }, { v: netSize(a.total[o + 1]), t: T`subidos, ${t}` }])); });
  tr.addEventListener('pointerleave', () => Tip.hide());
  netRows.set(id, r); return r;
}
function netApps() {
  const o = netScope, m = netLast, list = m.apps.filter(a => a.total[o] + a.total[o + 1] > 0);
  list.sort((a, b) => b.rate[o] + b.rate[o + 1] - a.rate[o] - a.rate[o + 1] || b.total[o] + b.total[o + 1] - a.total[o] - a.total[o + 1]);
  const rows = list.slice(0, 60).map(a => {
    const r = netRow(a.id), c = r.tr.cells; r.a = a; setIcon(r, a.id);
    put(r.box.lastChild, a.name); cell(c[1], bits(a.rate[o]), !a.rate[o]); cell(c[2], bits(a.rate[o + 1]), !a.rate[o + 1]); cell(c[3], netSize(a.total[o] + a.total[o + 1]), false);
    return r.tr;
  });
  const body = $('net-rows'), now = [...body.children], same = now.length === rows.length && now.every(x => rows.includes(x));
  if (!(netHover && same) && !(same && now.every((x, i) => x === rows[i]))) body.replaceChildren(...rows);
  const alive = new Set(m.apps.map(a => a.id)); for (const id of netRows.keys()) if (!alive.has(id)) netRows.delete(id);
  const e = $('net-empty'); e.hidden = rows.length > 0;
  put(e, m.trace === 'admin' ? T('Windows solo deja ver qué programa usa la red con permisos de administrador.') : m.trace ? T('Windows no ha dejado contar la red por programa. Detalles en errores.log.') : o ? T('Ningún programa está usando la red de casa.') : T('Ningún programa está usando Internet.'));
}
function dnsError(text, settings) { $('dns-msg').hidden = !text; $('dns-body').hidden = !!text; put($('dns-text'), text || ''); $('dns-settings').hidden = !settings; }
function dns(m) {
  put($('dns-n'), num(m.blocked));
  const pct = m.total ? m.blocked / m.total * 100 : 0;
  put($('dns-sub'), m.days ? T`en ${num(m.span)} días, el ${num(pct, 1)} % de lo que pide la casa` : T`en las últimas ${num(m.span)} horas, el ${num(pct, 1)} % de lo que pide la casa`);
  $('dns-meter').firstChild.style.width = Math.min(100, pct) + '%';
  facts($('dns-facts'), [[T('Peticiones'), num(m.total)], [T('Tarda de media'), num(m.ms, m.ms < 10 ? 1 : 0) + ' ms'], [T('Protección'), m.on ? T('Activada') : T('Desactivada')]]);
  $('dns-facts').lastChild.lastChild.className = m.on ? '' : 'off';
  facts($('dns-top'), m.top.map(x => [x.name, num(x.n)])); m.top.forEach((x, i) => put($('dns-top').children[i].firstChild, x.name));
}
function watchNet(v) { if (view === 'red' && !document.hidden) send({ type: 'red', v: v || '' }); }
