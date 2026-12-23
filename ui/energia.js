'use strict';
/* Gasto de luz por meses: un calendario con lo de cada día, comparado con el mes anterior y con lo que saldrá a fin de mes.
   Los días los manda el motor al abrirlo. Solo cuenta el tiempo con Wattrunner abierto. */
let calDays = null, calMonth = null, calLate = 0;
const isoDay = d => [d.getFullYear(), d.getMonth() + 1, d.getDate()].map((n, i) => String(n).padStart(i ? 2 : 4, '0')).join('-');
const calSum = l => l.reduce((a, d) => ({ kwh: a.kwh + d.kwh, eur: a.eur + d.eur }), { kwh: 0, eur: 0 });
/* Lo que hay que saber de un mes. days va por fecha; today es la clave de hoy. Sin datos bastantes, prev o end quedan vacíos */
function calStats(days, y, m, today) {
  const keys = Object.keys(days).sort(), first = keys[0], key = (yy, mm, d) => isoDay(new Date(yy, mm, d)), len = new Date(y, m + 1, 0).getDate(), cur = today.slice(0, 7) === key(y, m, 1).slice(0, 7);
  const span = (yy, mm, a, b) => { const l = []; for (let d = a; d <= b; d++) l.push(days[key(yy, mm, d)] || { kwh: 0, eur: 0 }); return calSum(l); };
  const nowDay = cur ? +today.slice(8) : len, r = { len, cur, total: span(y, m, 1, nowDay), prev: null, end: null, max: 0, since: null, mean: null };
  for (let d = 1; d <= len; d++) r.max = Math.max(r.max, (days[key(y, m, d)] || { kwh: 0 }).kwh);
  if (!first) return r; if (first > key(y, m, 1)) r.since = first;
  const from = first > key(y, m, 1) ? +(first.slice(0, 7) === key(y, m, 1).slice(0, 7) ? first.slice(8) : len + 1) : 1, n = nowDay - from + 1; if (n > 0) r.mean = { kwh: r.total.kwh / n, eur: r.total.eur / n };
  // El mes anterior, si está entero. En el mes en curso, solo los días ya terminados de los dos
  const pl = new Date(y, m, 0).getDate(), upTo = cur ? nowDay - 1 : len; if (first <= key(y, m - 1, 1) && upTo > 0) r.prev = { now: span(y, m, 1, upTo), then: span(y, m - 1, 1, cur ? Math.min(upTo, pl) : pl), partial: cur };
  if (cur) {      // la media de las dos últimas semanas para los días que faltan
    const back = []; for (let i = 1; i <= 14; i++) { const [a, b, c] = today.split('-').map(Number), k = key(a, b - 1, c - i); if (k < first) break; back.push(days[k] || { kwh: 0, eur: 0 }); }
    if (back.length >= 3) { const s = calSum(back), t = days[today] || { kwh: 0, eur: 0 }; r.end = Object.fromEntries(['kwh', 'eur'].map(k => { const a = s[k] / back.length; return [k, r.total[k] + Math.max(0, a - t[k]) + a * (len - nowDay)]; })); }
  }
  return r;
}
const calWeek = () => { try { const l = new Intl.Locale(LOC); return (l.getWeekInfo ? l.getWeekInfo() : l.weekInfo).firstDay % 7; } catch (e) { return 1; } };
const calText = v => `${num(v.kwh, v.kwh < 100 ? 2 : 0)} kWh, ${money(v.eur, 2)}`;
function calMessage(m) { calDays = Object.fromEntries(m.days.map(d => [d.d, d])); if ($('cal').open) calDraw(); }
function calDraw() {
  const [y, m] = calMonth, now = new Date(), today = isoDay(now), s = calStats(calDays || {}, y, m, today), first = Object.keys(calDays || {}).sort()[0], name = d => dateTx(d, { month: 'long' });
  put($('cal-name'), cap(dateTx(new Date(y, m, 1), { month: 'long', year: 'numeric' }))); $('cal-next').disabled = s.cur; $('cal-prev').disabled = !first || first >= isoDay(new Date(y, m, 1));
  const start = calWeek(), names = $('cal-week'); names.replaceChildren(...[...Array(7).keys()].map(i => el('span', '', dateTx(new Date(2026, 1, 1 + start + i), { weekday: 'short' }))));
  const box = $('cal-days'), skip = (new Date(y, m, 1).getDay() - start + 7) % 7; box.replaceChildren(...Array.from({ length: skip }, () => el('span')));
  for (let d = 1; d <= s.len; d++) {
    const k = isoDay(new Date(y, m, d)), v = (calDays || {})[k], c = el('div', 'day' + (k === today ? ' today' : k > today ? ' later' : v ? '' : ' none')); c.setAttribute('role', 'listitem'); c.append(el('b', '', d));
    if (v) { c.style.setProperty('--k', Math.round(6 + 36 * v.kwh / (s.max || 1)) + '%'); c.append(el('strong', '', money(v.eur, 2)), el('span', '', `${num(v.kwh, 2)} kWh`)); } box.append(c);
  }
  const row = (t, v, cls) => { const d = el('div'); d.append(el('dt', '', t), el('dd', cls || '', v)); return d; }, rows = [row(s.cur ? T('Este mes, hasta ahora') : T('En todo el mes'), calText(s.total))], before = name(new Date(y, m - 1, 1));
  if (s.mean) rows.push(row(T('Media al día'), calText(s.mean)));
  if (s.end) rows.push(row(T('Al ritmo de ahora, acabará en'), calText(s.end))); else if (s.cur) rows.push(row(T('Al ritmo de ahora, acabará en'), T('se sabrá con 3 días de datos')));
  if (s.prev) { const a = s.prev.now.kwh, b = s.prev.then.kwh, diff = a - b, p = b > 0 ? Math.round(Math.abs(diff) / b * 100) : 0, more = money(Math.abs(s.prev.now.eur - s.prev.then.eur), 2); rows.push(row(s.prev.partial ? T`Con los mismos días de ${before}` : T`Con ${before}`, b <= 0 || !p ? T('igual') : diff > 0 ? T`${p} % más (${num(diff, 2)} kWh)` : T`${p} % menos (${num(-diff, 2)} kWh)`)); rows[rows.length - 1].title = T`${more} de diferencia`; }
  else rows.push(row(T`Con ${before}`, T('faltan datos de ese mes')));
  $('cal-sum').replaceChildren(...rows);
}
function calOpen() {
  const n = new Date(); calMonth = [n.getFullYear(), n.getMonth()]; Tip.hide(); calDraw(); $('cal').showModal(); $('cal-close').focus(); send({ type: 'consumo', v: 'dias' }); chatPlace(); calWait();
}
/* Olvidado en el fondo, se quita solo */
function calWait() { clearTimeout(calLate); if (wallpaper) calLate = setTimeout(() => $('cal').close(), 180000); }
function buildEnergy() {
  const go = n => { const d = new Date(calMonth[0], calMonth[1] + n, 1); calMonth = [d.getFullYear(), d.getMonth()]; calDraw(); calWait(); };
  $('cal-open').addEventListener('click', calOpen); $('cal-close').addEventListener('click', () => $('cal').close()); $('cal-prev').addEventListener('click', () => go(-1)); $('cal-next').addEventListener('click', () => go(1));
  $('cal').addEventListener('close', () => { clearTimeout(calLate); chatPlace(); }); $('cal').addEventListener('click', e => { if (e.target === $('cal')) $('cal').close(); });
}

/* ---------- Batería ---------- */
const spanTx = min => { const t = Math.round(min), h = Math.floor(t / 60), m = t % 60; return h ? `${h} h ${m} min` : `${m} min`; };
/* Lo que duraría de más si se cerrara un programa. Solo si es algo que se note */
const batGain = (b, w) => b.wh && b.w && b.min && b.w - w > .5 ? Math.round(b.wh / (b.w - w) * 60 - b.wh / b.w * 60) : 0;
function battery(m) {
  const b = m.battery, box = $('bat'); box.hidden = !b; if (!b) return;
  const c = !b.loose ? '' : b.pct <= 10 ? 'crit' : b.pct <= 20 ? 'warn' : ''; put($('bat-pct'), b.pct == null ? '–' : num(b.pct) + ' %'); $('bat-pct').className = c;
  const bar = $('bat-bar'); bar.style.setProperty('--c', `var(--${c || 'liquid'})`); bar.firstChild.style.width = (b.pct || 0) + '%';
  put($('bat-note'), b.loose ? b.min ? T`Quedan ${spanTx(b.min)}` : T('Calculando lo que queda…') : b.charging ? (b.min ? T`Cargando a ${num(b.w)} W, llena en ${spanTx(b.min)}` : T('Cargando')) : b.pct >= 95 ? T('Enchufado y cargada') : T('Enchufado, sin cargar'));
  box.title = b.health != null ? T`Conserva el ${num(b.health)} % de su capacidad de fábrica` : '';
  const list = b.loose ? m.apps.filter(a => a.open && a.w >= .3).sort((x, y) => y.w - x.w).slice(0, 3) : [], ul = $('bat-apps'); ul.hidden = !list.length;
  while (ul.children.length > list.length) ul.lastChild.remove();
  list.forEach((a, i) => { let li = ul.children[i]; if (!li) { li = el('li'); li.append(el('span'), el('em'), el('strong')); ul.append(li); } const g = batGain(b, a.w); put(li.children[0], a.name); put(li.children[1], g >= 2 ? T`+${spanTx(g)} sin él` : ''); put(li.children[2], num(a.w, 1) + ' W'); });
}
