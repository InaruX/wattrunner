'use strict';
/* Avisos en las pestañas: un punto lleno si hay algo nuevo y solo el borde cuando ya se ha visto. Los de Internet y Servidor los manda el motor */
const alertsOf = { pc: [], red: [], servidor: [] }, alertSeen = new Set(), alertRun = new Map(), ALERT_TICKS = 20;
const ALERT_COLOR = ['', '--warn', '--crit'];
const alertText = a => { const t = a.text.replace('{n}', a.name ? srvName(a.name) : ''); return a.since ? T`${t}, desde: ${ago(a.since)}` : t; };
function alertsMessage(m) { if (alertsOf[m.tab] && cfg && cfg.alerts) { alertsOf[m.tab] = m.items; alertsDraw(); } }
/* Los del PC salen de cada lectura: el nivel cambia solo si se mantiene 20 segundos, y para bajar hace falta un margen */
function alertsTick(m) {
  if (!cfg.alerts) { if (Object.values(alertsOf).some(l => l.length)) { for (const k in alertsOf) alertsOf[k] = []; alertsDraw(); } return; }
  const now = [], used = new Set(), put1 = (x, from, text) => {
    let id = x.t; for (let n = 2; used.has(id); n++) id = x.t + ' ' + n; used.add(id);      // dos gráficas iguales, o dos discos sin letra
    const r = alertRun.get(id) || { level: 0, next: 0, n: 0, since: 0 }, at = v => v >= x.crit ? 2 : from === 1 && v >= x.warn ? 1 : 0, level = at(x.v) >= r.level ? at(x.v) : Math.min(r.level, at(x.v + 3));
    if (level === r.level) r.n = 0; else { r.n = level === r.next ? r.n + 1 : 1; r.next = level; if (r.n >= ALERT_TICKS) { if (!r.level) r.since = Date.now() / 1000; r.level = level; r.n = 0; } }
    alertRun.set(id, r); if (r.level) now.push({ id, level: r.level, text, since: r.since });
  };
  for (const x of tempList(m)) put1(x, 1, T`${x.t} a ${x.text}`);
  for (const x of storeList(m)) put1(x, 2, x.t === 'RAM' ? T`RAM al ${num(x.v)} %` : T`${x.t} casi lleno: ${x.text}`);
  for (const g of gearNow) if (g.pct <= 15 && !g.charging) now.push({ id: 'gear' + g.id, level: 1, text: T`Batería baja: ${g.name}, ${num(g.pct)} %` });
  for (const f of m.fanCtl || []) if (f.state === 'parado' || f.state === 'otro') { const n = cfg.fanNames[f.id] || f.name || T('Ventilador'); now.push({ id: 'fan' + f.id, level: 1, text: f.state === 'parado' ? T`${n} se había parado y ha vuelto a como estaba` : T`${n} no sigue la curva: otro programa lo cambia` }); }
  const key = l => l.map(a => a.id + a.level + a.text).join(); if (key(now) !== key(alertsOf.pc)) { alertsOf.pc = now; alertsDraw(); }
}
function alertsDraw() {
  restDraw();
  const live = new Set();
  for (const [tab, list] of Object.entries(alertsOf)) {
    const b = $('view').querySelector(`[data-v=${tab}]`), key = a => `${tab} ${a.id} ${a.level}`;
    for (const a of list) { live.add(key(a)); if (view === tab && !document.hidden) alertSeen.add(key(a)); }
    const level = Math.max(0, ...list.map(a => a.level)); b.classList.toggle('alert', !!level); b.classList.toggle('seen', list.every(a => alertSeen.has(key(a))));
    if (level) { b.style.setProperty('--a', `var(${ALERT_COLOR[level]})`); b.setAttribute('aria-description', list.map(alertText).join('. ')); } else b.removeAttribute('aria-description');
  }
  for (const k of alertSeen) if (!live.has(k)) alertSeen.delete(k);
}
function buildAlerts() {
  for (const tab of Object.keys(alertsOf)) {
    const b = $('view').querySelector(`[data-v=${tab}]`);
    b.addEventListener('pointermove', e => { const l = [...alertsOf[tab]].sort((x, y) => y.level - x.level); if (!l.length) { Tip.hide(); return; } Tip.show(e.clientX, e.clientY, l.length === 1 ? T('Aviso') : T`${l.length} avisos`, [...l.slice(0, 5).map(a => ({ v: alertText(a), t: '', c: `var(${ALERT_COLOR[a.level]})` })), ...(l.length > 5 ? [{ v: T`y ${l.length - 5} más`, t: '' }] : [])]); });
    b.addEventListener('pointerleave', () => Tip.hide());
  }
  document.addEventListener('visibilitychange', () => { if (!document.hidden) alertsDraw(); });
}
