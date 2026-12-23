'use strict';
/* Pestaña «Luz» del Historial: precio de hoy y de mañana por horas o por tramos, con impuestos. Barata o cara es respecto a la media de ese día */
let light = null, lightDay = 'today', lightKey = '';
const LEVELS = { low: [T('Barata'), '--cpu'], mid: [T('Normal'), '--loss'], high: [T('Cara'), '--gpu'] };
/* El símbolo del dólar y el de la libra van delante */
const money = (v, d) => { const c = cfg.currency; return /[$£]$/.test(c) ? (v < 0 ? '-' : '') + c + num(Math.abs(v), d) : num(v, d) + ' ' + c; };
const kwhEur = v => money(v, 2);
const lightMean = l => l.reduce((a, h) => a + h[1], 0) / l.length;
const lightLevel = (v, mean) => v <= mean * .85 ? 'low' : v >= mean * 1.15 ? 'high' : 'mid';
const startOf = t => { const d = new Date(t * 1000); return [d.getHours(), d.getMinutes()]; };
const endOf = t => { const [h, m] = startOf(t), e = m + light.step / 60; return [h + Math.floor(e / 60), e % 60]; };
const lightNow = () => light && light.hourly ? light.today.find(h => h[0] <= Date.now() / 1000 && Date.now() / 1000 < h[0] + light.step) : null;
function lightMessage(m) {
  light = m; lightKey = ''; $('metric').querySelector('[data-v=l]').hidden = !m.hourly;
  if (!m.hourly && ui.metric === 'l') $('metric').querySelector('[data-v=w]').click(); else if (view === 'pc') chart();
}
/* Las dos horas seguidas más baratas de las que quedan. Si el precio sigue igual después, se alarga */
function lightBest(l, from) {
  const n = Math.round(7200 / light.step), same = (a, b) => Math.abs(a - b) < 1e-6; let best = null;
  for (let i = 0; i + n <= l.length; i++) { if (l[i][0] + light.step <= from) continue; const v = lightMean(l.slice(i, i + n)); if (!best || v < best.v - 1e-6) best = { v, a: i, b: i + n - 1 }; }
  if (best && l.slice(best.a, best.b + 1).every(h => same(h[1], best.v))) while (best.b + 1 < l.length && same(l[best.b + 1][1], best.v)) best.b++;
  return best;
}
function lightText() {
  const h = lightNow(), row = $('cost-price').parentElement; row.hidden = !h; if (!h) return;
  put($('cost-price'), T`${kwhEur(h[1])} por kWh, ${(h[2] || LEVELS[lightLevel(h[1], lightMean(light.today))][0]).toLowerCase()}`);
}
function lightWhy() {
  if (lightDay === 'tomorrow' && light) return light.mode === 'pvpc' ? T('El precio de mañana se publica sobre las 20:30.') : T('El precio de mañana se publica a primera hora de la tarde.');
  return light && light.failed ? T('No se puede leer el precio de hoy. Se vuelve a intentar solo.') : T('Leyendo el precio de hoy…');
}
function lightChart() {
  const list = light ? light[lightDay] : [], now = Date.now() / 1000, key = [lightDay, Math.floor(now / 1800), list.length, innerWidth, innerHeight].join();
  if (key === lightKey) return; lightKey = key;
  const box = $('light-bars'), leg = $('light-legend'), none = !list.length; $('light-empty').hidden = !none; box.hidden = leg.hidden = none;
  put($('light-empty'), none ? lightWhy() : ''); put($('light-best'), ''); if (none) return;
  const mean = lightMean(list), max = Math.max(...list.map(h => h[1]), .04), step = [.02, .05, .1, .2, .5, 1, 2, 5, 10, 20, 50, 100, 200].find(s => s * 5 >= max) || 500, top = Math.ceil(max / step - 1e-9) * step;
  const axis = el('div', 'axis'), cols = el('div', 'cols'); for (let v = 0; v <= top + step / 9; v += step) { const s = el('span', '', money(v, step < 1 ? 2 : 0)); s.style.bottom = v / top * 100 + '%'; axis.append(s); }
  for (const [t, v, name] of list) {
    const c = el('div', 'col'), i = el('i'), [level, color] = LEVELS[lightLevel(v, mean)], [h, m] = startOf(t), cur = t <= now && now < t + light.step; i.style.height = Math.max(0, v) / top * 100 + '%'; i.style.background = `var(${color})`;
    c.classList.toggle('gone', t + light.step <= now); c.classList.toggle('cur', cur); c.append(i);
    if (cur || (!m && h % 3 === 0 && !list.some(x => x[0] <= now && now < x[0] + light.step && Math.abs(x[0] - t) < 7200))) c.append(el('em', '', cur ? T('Ahora') : hourAt(h)));
    c.addEventListener('pointermove', e => Tip.show(e.clientX, e.clientY, T`De ${hourTx(h, m)} a ${hourAt(...endOf(t))}`, [{ c: `var(${color})`, v: money(v, 3), t: T`por kWh, ${level.toLowerCase()}` }, ...(name ? [{ v: name, t: '' }] : [])]));
    c.addEventListener('pointerleave', () => Tip.hide()); cols.append(c);
  }
  box.replaceChildren(axis, cols);
  leg.replaceChildren(...Object.values(LEVELS).map(([t, c]) => { const li = el('li'), i = el('i'); i.style.setProperty('--c', `var(${c})`); li.append(i, t); return li; }), (() => { const li = el('li', '', T('Media')); li.append(el('b', '', kwhEur(mean))); return li; })());
  const b = lightBest(list, now); if (!b) return; const from = hourTx(...startOf(list[b.a][0])), to = hourAt(...endOf(list[b.b][0]));
  put($('light-best'), max - Math.min(...list.map(h => h[1])) < 1e-6 ? T('El precio es el mismo todo el día.') : lightDay === 'today' ? T`Lo más barato que queda hoy: de ${from} a ${to}, a ${kwhEur(b.v)}` : T`Lo más barato de mañana: de ${from} a ${to}, a ${kwhEur(b.v)}`);
}
