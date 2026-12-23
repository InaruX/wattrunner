'use strict';
/* Curvas de los ventiladores, en Ajustes. Se guardan todas en un campo oculto: «asus-06040013:30/25,50/40;nv-1a2b3c4d:…» */
const CURVES = {
  suya: [T('Como venía')], silenciosa: [T('Silenciosa'), [[35, 20], [55, 30], [70, 50], [80, 75], [88, 100]]], equilibrada: [T('Equilibrada'), [[30, 30], [50, 45], [65, 65], [75, 85], [82, 100]]],
  fresca: [T('Fresca'), [[25, 45], [40, 55], [52, 68], [62, 85], [70, 100]]], propia: [T('A tu gusto')] };
const CTL = {
  activa: T('Sigue tu curva.'), modo: T('Ahora lo lleva el modo del panel Consumo.'), prepara: T('Preparando…'), prueba: '', peligro: T('Al máximo: la gráfica ha llegado a su temperatura de peligro.'), sintemp: T('Falta la temperatura. De momento va como venía.'),
  programa: T('Armoury Crate no contesta. En cuanto lo haga se vuelve a comprobar.'), ausente: T('Ahora no gira o no se puede leer.'), nohace: T('No admite la curva, así que se ha dejado como venía. Detalles en errores.log.'),
  otro: T('Otro programa lo cambia todo el rato, así que se ha dejado como estaba. Quítaselo a ese programa y cambia aquí la curva para probar otra vez.'),
  parado: T('Se ha parado con esa velocidad, así que se ha dejado como venía. Prueba con una curva más alta.'), sinvigia: T('No se puede controlar de forma segura en este PC, así que se deja como venía. Detalles en errores.log.') };
const curvesRead = s => Object.fromEntries((s || '').split(';').map(x => x.match(/^([^:]+):(.+)$/)).filter(Boolean).map(m => [m[1], m[2].split(',').map(p => p.split('/').map(Number))]));
const curvesWrite = o => Object.entries(o).map(([k, c]) => `${k}:${c.map(p => p.join('/')).join(',')}`).join(';');
const curveKind = c => { if (!c) return 'suya'; const s = c.join(); return Object.keys(CURVES).find(k => CURVES[k][1] && CURVES[k][1].join() === s) || 'propia'; };
const fanTests = {}; let curveCards = {}, curveKey = null;
const NS = 'http://www.w3.org/2000/svg', CX = t => 34 + (t - 20) * 3.4, CY = p => 128 - p * 1.16;
function sv(tag, a, t) { const e = document.createElementNS(NS, tag); for (const k in a) e.setAttribute(k, a[k]); if (t != null) e.textContent = t; return e; }

/* El dibujo: se arrastran los puntos o se mueven con las flechas. La velocidad nunca baja al subir la temperatura. */
function curvePlot(name, get, set) {
  const s = sv('svg', { viewBox: '0 0 320 152', class: 'curve', role: 'group', 'aria-label': T`Curva de ${name}` }), line = sv('polyline', { class: 'cline' }), now = sv('line', { class: 'cnow', y1: CY(100), y2: CY(0) }), dots = [];
  for (const p of [0, 50, 100]) s.append(sv('line', { class: 'cgrid', x1: CX(20), x2: CX(100), y1: CY(p), y2: CY(p) }), sv('text', { x: 28, y: CY(p) + 3.5, 'text-anchor': 'end' }, num(p)));
  for (const t of [20, 40, 60, 80, 100]) s.append(sv('text', { x: CX(t), y: 144, 'text-anchor': 'middle' }, t === 100 ? '100 °C' : num(t)));
  s.append(now, line);
  const move = (i, t, p) => {
    const l = get().map(x => [...x]); l[i] = [Math.round(Math.max(i ? l[i - 1][0] + 1 : 20, Math.min(i < l.length - 1 ? l[i + 1][0] - 1 : 100, t))), Math.round(Math.max(20, Math.min(100, p)))];
    for (let j = 0; j < l.length; j++) if (j < i) l[j][1] = Math.min(l[j][1], l[i][1]); else if (j > i) l[j][1] = Math.max(l[j][1], l[i][1]);
    set(l); draw();
  };
  for (let i = 0; i < 8; i++) {
    const d = sv('circle', { r: 7, class: 'cdot', role: 'slider', 'aria-label': T`Punto ${i + 1}`, 'aria-valuemin': 20, 'aria-valuemax': 100 }); dots.push(d); s.append(d);
    d.addEventListener('pointerdown', e => { if (s.classList.contains('fixed')) return; d.setPointerCapture(e.pointerId); d.focus(); e.preventDefault(); });
    d.addEventListener('pointermove', e => { if (!d.hasPointerCapture(e.pointerId)) return; const r = s.getBoundingClientRect(), k = 320 / r.width; move(i, 20 + ((e.clientX - r.left) * k - 34) / 3.4, (128 - (e.clientY - r.top) * k) / 1.16); });
    d.addEventListener('keydown', e => { const k = { ArrowLeft: [-1, 0], ArrowRight: [1, 0], ArrowUp: [0, 1], ArrowDown: [0, -1], PageUp: [0, 10], PageDown: [0, -10] }[e.key]; if (!k || s.classList.contains('fixed')) return; e.preventDefault(); const p = get()[i]; move(i, p[0] + k[0], p[1] + k[1]); });
  }
  function draw() {
    const l = get(), own = !s.classList.contains('fixed'); line.setAttribute('points', [[20, l[0][1]], ...l, [100, l[l.length - 1][1]]].map(p => CX(p[0]) + ',' + CY(p[1])).join(' '));
    dots.forEach((d, i) => { const p = l[i]; d.toggleAttribute('hidden', !p); if (!p) return; d.setAttribute('cx', CX(p[0])); d.setAttribute('cy', CY(p[1])); d.setAttribute('aria-valuenow', p[1]); d.setAttribute('aria-valuetext', T`${p[0]} °C, ${p[1]} %`); if (own) d.setAttribute('tabindex', 0); else d.removeAttribute('tabindex'); });
  }
  return { s, draw, fixed(on) { s.classList.toggle('fixed', on); draw(); }, at(t) { now.toggleAttribute('hidden', t == null); if (t != null) { const x = CX(Math.max(20, Math.min(100, t))); now.setAttribute('x1', x); now.setAttribute('x2', x); } } };
}

function curveCard(f) {
  const field = form.elements.fanCurves, box = el('fieldset', 'fancard'), top = el('legend', '', f.name), now = el('p', 'note'), kind = el('select'), row = el('div', 'fanpick'), test = el('button', 'btn mini', T('Ver cuál es')), say = el('p', 'hint'), l1 = el('label', '', T('Velocidad|ventilador'));
  let last = null;
  const mine = () => curvesRead(field.value)[f.id], pts = () => mine() || last || CURVES.equilibrada[1];
  const save = c => { const o = curvesRead(field.value); if (c) o[f.id] = c; else delete o[f.id]; field.value = curvesWrite(o); field.dispatchEvent(new Event('input', { bubbles: true })); };
  for (const k in CURVES) { const x = el('option', '', CURVES[k][0]); x.value = k; kind.append(x); }
  const plot = curvePlot(f.name, pts, save);
  const paint = k => { const c = mine(); kind.value = k || curveKind(c); plot.s.toggleAttribute('hidden', !c); plot.fixed(kind.value !== 'propia'); };
  kind.addEventListener('change', () => { const k = kind.value, c = mine(); if (c) last = c; save(k === 'suya' ? null : (CURVES[k][1] || pts()).map(p => [...p])); paint(k); });
  test.type = 'button'; test.addEventListener('click', () => { fanTests[f.id] = 'va'; send({ type: 'fanTest', v: f.id }); curvesDraw(); setTimeout(() => { if (fanTests[f.id] === 'va') { delete fanTests[f.id]; curvesDraw(); } }, 60000); });
  l1.append(kind); row.append(l1, test); say.setAttribute('role', 'status'); box.append(top, now, row, plot.s, say); paint();
  return { box, draw(x) {
    const deg = f.gpu ? x.temp : tick.cpu.temp, t = fanTests[f.id];
    put(now, [x.rpm == null ? '' : T`${num(x.rpm)} RPM`, x.pct == null ? '' : T`al ${num(x.pct)} %`, deg == null ? '' : f.gpu ? T`gráfica a ${num(deg)} °C` : T`procesador a ${num(deg)} °C`].filter(Boolean).join(', ')); now.hidden = !now.textContent; plot.at(mine() ? deg : null);
    test.disabled = t === 'va' || x.rpm == null && x.pct == null; put(say, t === 'va' ? T('Al máximo unos segundos: escucha cuál es.') : t ? t.ok ? T`Obedece: ha pasado de ${num(t.from)} a ${num(t.to)} RPM.` : t.to ? T('Apenas ha cambiado. O ya iba al máximo o no se puede controlar desde aquí.') : T('No se ha podido probar.') : mine() || x.state === 'modo' ? CTL[x.state] || '' : ''); say.hidden = !say.textContent;
  } };
}

/* force: al abrir Ajustes, con lo que está guardado */
function curvesDraw(force) {
  if (!tick || !cfg) return;
  const list = (tick.fanCtl || []).filter(f => f.name), lost = Object.keys(curvesRead(form.elements.fanCurves.value)).filter(k => !list.some(f => f.id === k)).map(k => ({ id: k, gpu: k.startsWith('nv-'), state: 'ausente', ...(tick.fanCtl || []).find(f => f.id === k), name: cfg.fanNames[k] || (k.startsWith('nv-') ? T('Gráfica') : T('Ventilador')) }));
  const all = [...list, ...lost], key = all.map(f => f.id + f.name).join('|'), box = $('fan-curves');
  if (force || key !== curveKey) { if (!force && box.contains(document.activeElement)) return; curveKey = key; curveCards = {}; box.replaceChildren(...all.map(f => (curveCards[f.id] = curveCard(f)).box)); }
  for (const f of all) if (curveCards[f.id]) curveCards[f.id].draw(f);
  const none = $('fan-none'); none.hidden = all.some(f => !f.gpu); put(none, !info.admin ? T('Faltan los permisos de administrador. Pulsa «Desbloquear sensores» en el panel Procesador.') : cfg.programs ? T('No sale ninguno de la placa. Hace falta una placa ASUS con Armoury Crate abierto. Los de iCUE, L-Connect o la BIOS se cambian desde allí.') : T('Para ver los de la placa, enciende en Sensores los datos de otros programas.'));
}
function fanTestDone(m) { fanTests[m.id] = m; if (dlg.open) curvesDraw(); }
