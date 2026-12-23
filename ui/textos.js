'use strict';
/* Idioma. Los textos se escriben en español y en.js trae cada uno en inglés; el motor usa ese mismo archivo. T`Con ${x} huecos` busca «Con {0} huecos».
   Lo que va detrás de una barra, como en «Media|batería», distingue dos usos de la misma palabra y no se ve. */
const LANG = (new URLSearchParams(location.search).get('lang') || (typeof WR === 'undefined' ? '' : WR.lang) || 'es') === 'en' ? 'en' : 'es';
/* El país, para números y fechas, es el de Windows si habla ese idioma */
const LOC = (navigator.languages || []).find(l => l.toLowerCase().split('-')[0] === LANG) || (LANG === 'es' ? 'es-ES' : 'en-GB');
const H12 = LANG !== 'es' && !!new Intl.DateTimeFormat(LOC, { hour: 'numeric' }).resolvedOptions().hour12;
function T(s, ...v) {
  const k = typeof s === 'string' ? s : s.reduce((a, x, i) => `${a}{${i - 1}}${x}`), t = (LANG === 'en' && EN[k]) || k.split('|')[0];
  return v.length ? t.replace(/\{(\d+)\}/g, (_, i) => v[i]) : t;
}
/* «15 h» en español; en inglés, «15:00» o «3 PM» según el país. hourTx va sin la «h», para «de 3 a 5 h» */
const hourTx = (h, m = 0) => { const mm = String(m).padStart(2, '0'); return LANG === 'es' ? h + (m ? ':' + mm : '') : H12 ? `${h % 12 || 12}${m ? ':' + mm : ''} ${h % 24 < 12 ? 'AM' : 'PM'}` : `${String(h).padStart(2, '0')}:${mm}`; };
const hourAt = (h, m) => hourTx(h, m) + (LANG === 'es' ? ' h' : '');
const dateTx = (d, o) => d.toLocaleDateString(LOC, o), timeTx = d => d.toLocaleTimeString(LOC, { hour: LANG === 'es' || !H12 ? '2-digit' : 'numeric', minute: '2-digit' });

/* Si el motor habla en otro idioma, la página se vuelve a abrir en el suyo */
function relang(to) {
  if (!to || to === LANG) return false; const q = new URLSearchParams(location.search); if (q.get('lang') === to) return false;
  q.set('lang', to); location.replace(`${location.pathname}?${q}${location.hash}`); return true;
}
/* La página está escrita en español: aquí se cambia de una vez, antes de que nadie la use */
if (LANG !== 'es') {
  document.documentElement.lang = LANG;
  const w = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
  for (let n; (n = w.nextNode());) { const k = n.data.trim(); if (k && EN[k]) n.data = n.data.replace(k, () => EN[k]); }
  for (const a of ['aria-label', 'placeholder', 'title']) for (const e of document.querySelectorAll(`[${a}]`)) if (EN[e.getAttribute(a)]) e.setAttribute(a, EN[e.getAttribute(a)]);
}
