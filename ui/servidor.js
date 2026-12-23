'use strict';
/* Vista «Servidor»: lo que Pulse sabe del Proxmox. Solo lectura. */
let srvKey = false; const tiles = new Map();
let logos = {}; const mountName = m => (cfg.mounts.find(x => x.id === m) || {}).name || (m === '/' ? T('Sistema') : ''), WHY = { memory: T('memoria'), cpu: 'CPU', disk: T('disco') };
const srvName = n => (cfg.services.find(s => s.id === n) || {}).name || n.charAt(0).toUpperCase() + n.slice(1).replace(/[-_]/g, ' ');
const size = b => b == null ? '–' : b >= 1e12 ? num(b / 1e12, 1) + ' TB' : b >= 1e9 ? num(b / 1e9, b < 1e10 ? 1 : 0) + ' GB' : num(b / 1e6) + ' MB';
const mem = b => b == null ? '–' : b >= 1073741824 ? num(b / 1073741824, b < 1e10 ? 1 : 0) + ' GB' : num(b / 1048576) + ' MB';      // la RAM se cuenta en binario
const rate = v => v == null ? '–' : v >= 1e6 ? num(v / 1e6, 1) + ' MB/s' : num(v / 1e3) + ' KB/s';
const lasting = s => s == null ? '–' : s >= 86400 ? `${num(Math.floor(s / 86400))} d ${num(Math.floor(s % 86400 / 3600))} h` : `${num(Math.floor(s / 3600))} h ${num(Math.floor(s % 3600 / 60))} min`;

function srvError(text, settings) { $('srv-msg').hidden = !text; put($('srv-text'), text || ''); $('srv-settings').hidden = !settings; }
function srvMessage(m) {
  if (m.type === 'srvLogos') { logos = m.images; tiles.clear(); return; }
  if (m.type === 'srvState') { srvError(''); srvNode(m); srvDisks(m); srvGuests(m.guests); return; }
  srvKey = m.hasKey;
  if (m.error === 'clave') srvError(T('Para ver tu servidor, añade en Ajustes una clave de solo lectura de Pulse.'), true);
  else if (m.error === 'rechazada') srvError(T('Pulse no acepta la clave o le falta el permiso monitoring:read. Cámbiala en Ajustes.'), true);
  else if (m.error === 'direccion') srvError(T('Falta la dirección de Pulse en Ajustes.'), true);
  else if (m.error) srvError(T`${m.error} Se vuelve a intentar solo.`);
  else if (!tiles.size) srvError(T('Conectando con el servidor…'));
}
function srvNode(m) {
  const n = m.node; if (!n) return;
  put($('srv-cpu'), num(n.cpu));
  const l = []; if (n.total) { const ram = (n.used || 0) / n.total * 100; l.push({ t: 'RAM', v: ram, warn: 90, crit: 97, c: '--ram', pct: ram, text: T`${mem(n.used || 0)} de ${mem(n.total)}` }); }
  if (n.temp != null) l.push(deg(T('Procesador'), n.temp, '--cpu', 80, 92));
  if (n.gpu != null) l.push(deg(T('Gráfica'), n.gpu, '--gpu', 80, 88));
  meters($('srv-meters'), l);
  const rows = [[T('Consumo del procesador'), n.watts == null ? '–' : num(n.watts, 1) + ' W'], [T('Encendido desde hace'), lasting(n.uptime)], [T('Red, bajada y subida'), `${rate(n.down)}, ${rate(n.up)}`], [T('Actualizaciones'), n.updates ? T`${num(n.updates)} pendientes` : T('Al día')]], box = $('srv-facts');
  if (!box.children.length) for (const [t] of rows) { const d = el('div'); d.append(el('dt', '', t), el('dd')); box.append(d); }
  rows.forEach(([, v], i) => put(box.children[i].lastChild, v));
}
function srvDisks(m) {
  const box = $('srv-disks'), l = m.disks.map(d => { const p = d.total ? d.used / d.total * 100 : 0, sick = !d.ok || d.health !== 'PASSED' || d.bad > 0;
    return { t: mountName(d.mount) || d.mount || d.name, v: sick ? 100 : p, warn: 90, crit: 97, c: '--ssd', pct: p, text: d.total ? T`${size(d.total - d.used)} libres` : T('Sin montar'),
      note: `${d.name.replace(/-.*/, '')}, ${d.temp == null ? T('sin temperatura') : num(d.temp) + ' °C'}, ${sick ? (d.bad ? T`${num(d.bad)} errores` : T('revisar salud')) : T('salud correcta')}` }; });
  if (m.pool && m.pool.total) { const p = m.pool.used / m.pool.total * 100; l.push({ t: mountName(cfg.serverPool) || T('Todo junto'), v: p, warn: 90, crit: 97, c: '--board', pct: p, text: T`${size(m.pool.total - m.pool.used)} libres`, note: cfg.serverPool }); }
  meters(box, l);
  l.forEach((x, i) => { const d = box.children[i]; if (!d.note) d.append(d.note = el('p', 'note')); put(d.note, x.note); });
}
function srvGuests(list) {
  const bad = g => !g.on ? 2 : g.verdict && g.verdict !== 'ok' ? 1 : 0;
  list.sort((a, b) => bad(b) - bad(a) || srvName(a.name).localeCompare(srvName(b.name), LOC));
  const box = $('srv-tiles'), order = list.map(g => {
    let t = tiles.get(g.name);
    if (!t) {
      const b = el('button', 'tile'), mt = el('div', 'meter'); b.type = 'button'; let logo;
      if (logos[g.name.toLowerCase()]) { logo = el('img'); logo.alt = ''; logo.src = logos[g.name.toLowerCase()]; } else logo = el('u', '', srvName(g.name).charAt(0).toUpperCase());
      mt.append(el('i')); b.append(logo, el('b', '', srvName(g.name)), el('span'), mt);
      b.addEventListener('click', () => send({ type: 'web', v: g.name }));
      b.addEventListener('pointermove', e => { const x = t.g; Tip.show(e.clientX, e.clientY, srvName(x.name), [{ v: num(x.cpu, 1) + ' %', t: T('de la CPU del servidor') }, { v: num(x.memPct) + ' %', t: x.vm ? T('de su memoria, contando la caché') : T('de su memoria') }, { v: num(x.disk) + ' %', t: T('de su disco') }, { v: '', t: x.web ? T('Pulsa para abrir su web') : T('No tiene web') }]); });
      b.addEventListener('pointerleave', () => Tip.hide());
      tiles.set(g.name, t = { b });
    }
    t.g = g; const s = bad(g); t.b.className = 'tile' + (s === 2 ? ' down' : s ? ' warn' : ''); t.b.disabled = !g.web;
    put(t.b.children[2], s === 2 ? T('Apagado') : s ? (g.why === 'memory' ? T`Aviso: ${WHY[g.why] || g.why} al ${num(g.memPct)} %` : T`Aviso: ${WHY[g.why] || g.why || T('revisar')}`) : g.vm ? T`CPU ${num(g.cpu, 1)} %, RAM ${mem(g.mem)} reservada` : `CPU ${num(g.cpu, 1)} %, RAM ${mem(g.mem)}`);
    t.b.lastChild.firstChild.style.width = Math.min(100, g.on ? g.memPct || 0 : 0) + '%';
    return t.b;
  });
  if (order.length !== box.children.length || order.some((x, i) => x !== box.children[i])) box.replaceChildren(...order);
  for (const k of tiles.keys()) if (!list.some(g => g.name === k)) tiles.delete(k);
  const off = list.filter(g => !g.on).length, warn = list.filter(g => bad(g) === 1).length;
  put($('srv-count'), [T`${num(list.length - off)} en marcha`, off && (off === 1 ? T`${off} apagado` : T`${num(off)} apagados`), warn && T`${num(warn)} con aviso`].filter(Boolean).join(', '));
}
function watchServer(v) { if (view === 'servidor' && !document.hidden) send({ type: 'servidor', v: v || '' }); }
