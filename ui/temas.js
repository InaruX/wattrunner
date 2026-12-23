'use strict';
/* Temas de color. Cada uno cambia el acento, los colores de las piezas, el tono de los fondos y la lluvia. El de siempre son los colores de estilo.css.
   En los de fábrica las líneas de la gráfica de vatios están comprobadas para que se distingan también con daltonismo. */
const THEMES = {
  cyber: { t: T('Ciberpunk'), hue: 260 },
  hielo: { t: T('Azul hielo'), hue: 212, volt: '#8fe6ff', cpu: '#2f86f0', gpu: '#d95fb4', board: '#8a63f2', ram: '#b8931f', rain: [[40, 110, 235], [70, 190, 255], [225, 250, 255]] },
  rojo: { t: T('Rojo'), hue: 354, volt: '#ff4a3d', cpu: '#12a5c4', gpu: '#c05ce8', board: '#8d8f2a', ram: '#4f7be8', crit: '#ff7ad9', rain: [[120, 20, 40], [225, 30, 50], [255, 120, 60]] },
  morado: { t: T('Morado'), hue: 275, volt: '#c79bff', cpu: '#12a5c4', gpu: '#f0287f', board: '#4f74e8', ram: '#b8931f', rain: [[80, 60, 220], [165, 80, 255], [255, 90, 200]] },
  propio: { t: T('Con tus colores') } };
const THEME_VARS = ['--ink', '--panel', '--veil', '--solid', '--raise', '--line', '--hair', '--tx', '--tx2', '--tx3', '--loss', '--mon', '--volt', '--volt-hi', '--on-volt', '--cpu', '--gpu', '--board', '--ram', '--crit', '--ssd', '--liquid', '--warn', '--on-cpu', '--on-gpu', '--on-board', '--on-loss'];
const hexRgb = h => [1, 3, 5].map(i => parseInt(h.slice(i, i + 2), 16)), rgbHex = c => '#' + c.map(v => Math.round(Math.max(0, Math.min(255, v))).toString(16).padStart(2, '0')).join('');
const luma = h => { const [r, g, b] = hexRgb(h).map(v => (v /= 255) <= .04045 ? v / 12.92 : ((v + .055) / 1.055) ** 2.4); return .2126 * r + .7152 * g + .0722 * b; };
const contrast = (a, b) => { const x = luma(a), y = luma(b); return (Math.max(x, y) + .05) / (Math.min(x, y) + .05); };
const mixHex = (a, b, k) => { const x = hexRgb(a), y = hexRgb(b); return rgbHex(x.map((v, i) => v + (y[i] - v) * k)); };
const hueOf = h => { const [r, g, b] = hexRgb(h), m = Math.max(r, g, b), d = m - Math.min(r, g, b); return !d ? 260 : (60 * (m === r ? (g - b) / d : m === g ? 2 + (b - r) / d : 4 + (r - g) / d) + 360) % 360; };
/* Un color demasiado oscuro no se leería sobre el fondo: se aclara lo justo */
const readable = h => {
  if (contrast(h, '#0c0912') >= 4.5) return h; const [r, g, b] = hexRgb(h).map(v => v / 255), hi = Math.max(r, g, b), lo = Math.min(r, g, b), d = hi - lo, l0 = (hi + lo) / 2, s = d ? d / (1 - Math.abs(2 * l0 - 1)) : 0, hue = hueOf(h);
  for (let l = l0; l < 1; l += .02) { const a = s * Math.min(l, 1 - l), f = n => { const k = (n + hue / 30) % 12; return 255 * (l - a * Math.max(-1, Math.min(k - 3, 9 - k, 1))); }, c = rgbHex([f(0), f(8), f(4)]); if (contrast(c, '#0c0912') >= 4.5) return c; } return '#ffffff';
};
const isHex = h => /^#[0-9a-f]{6}$/i.test(h || '');
/* Cuánto se parecen dos colores a la vista (OKLab) */
const oklab = h => { const [r, g, b] = hexRgb(h).map(v => (v /= 255) <= .04045 ? v / 12.92 : ((v + .055) / 1.055) ** 2.4), l = Math.cbrt(.4122 * r + .5363 * g + .0815 * b), m = Math.cbrt(.2119 * r + .6807 * g + .1074 * b), s = Math.cbrt(.0883 * r + .2817 * g + .63 * b); return [.2105 * l + .7936 * m - .0041 * s, 1.978 * l - 2.4286 * m + .4506 * s, .0259 * l + .7828 * m - .8087 * s]; };
const apart = (a, b) => { const x = oklab(a), y = oklab(b); return Math.hypot(x[0] - y[0], x[1] - y[1], x[2] - y[2]) * 100; };
/* Con colores propios, el procesador y la placa cogen de una lista los que menos se confunden con los elegidos */
const SPARE = ['#12a5c4', '#8a63f2', '#e8641b', '#1fae7a', '#d95fb4', '#b8931f'];
function themeOf(name, main, second) {
  if (name !== 'propio') return THEMES[name] || THEMES.cyber;
  const volt = readable(isHex(main) ? main : '#fcee0a'), gpu = readable(isHex(second) ? second : '#f0287f'), used = [volt, gpu], pick = () => { const c = SPARE.filter(x => !used.includes(x)).map(x => [x, Math.min(...used.map(u => apart(u, x)))]).sort((a, b) => b[1] - a[1])[0][0]; used.push(c); return c; };
  const cpu = apart('#12a5c4', volt) > 20 && apart('#12a5c4', gpu) > 20 ? (used.push('#12a5c4'), '#12a5c4') : pick(), board = pick(), ram = pick();
  return { hue: hueOf(volt), volt, gpu, cpu, board, ram, rain: [mixHex(gpu, '#000000', .35), gpu, volt].map(hexRgb) };
}
function themeVars(x) {
  if (!x.volt) return null;
  const h = (s, l, a) => `hsl(${Math.round(x.hue)} ${s}% ${l}%${a ? ' / ' + a : ''})`;
  return { '--ink': h(29, 3), '--panel': h(33, 5.5, .8), '--veil': h(29, 3, .82), '--solid': h(33, 5.5), '--raise': h(30, 11), '--line': h(23, 24), '--hair': h(26, 14), '--tx': h(35, 96), '--tx2': h(20, 74), '--tx3': h(15, 61), '--loss': h(11, 45), '--mon': h(13, 31),
    '--volt': x.volt, '--volt-hi': mixHex(x.volt, '#ffffff', .3), '--on-volt': contrast(x.volt, '#17140a') >= contrast(x.volt, '#ffffff') ? '#17140a' : '#ffffff', '--cpu': x.cpu, '--gpu': x.gpu, '--board': x.board, '--ram': x.ram, '--crit': x.crit || '' };
}
/* Encima de cualquier tema se puede cambiar cada color. Se guardan solo los cambiados, así: «volt:#fcee0a;cpu:#12a5c4» */
const COLORS = [
  [T('Fondo y textos'), [['ink', T('Fondo')], ['solid', T('Fondo de las cajas')], ['line', T('Bordes')], ['raise', T('Botones')], ['tx', T('Texto')], ['tx2', T('Texto secundario')], ['tx3', T('Texto pequeño')]]],
  [T('Principal y piezas'), [['volt', T('Principal')], ['cpu', T('Procesador')], ['gpu', T('Gráfica')], ['board', T('Placa')], ['ram', T('Memoria RAM')], ['ssd', T('Discos')], ['liquid', T('Líquido y batería')], ['loss', T('Resto del consumo')], ['mon', T('Monitores')]]],
  [T('Avisos'), [['warn', T('Aviso')], ['crit', T('Peligro')]]],
  [T('Lluvia'), [['rain1', T('En reposo')], ['rain2', T('Trabajando')], ['rain3', T('A tope')]]]];
const COLOR_KEYS = COLORS.flatMap(g => g[1].map(c => c[0])), RAIN = [[124, 84, 255], [240, 40, 140], [255, 66, 58]];
const colorsRead = s => Object.fromEntries((s || '').split(';').map(x => x.split(':')).filter(([k, v]) => COLOR_KEYS.includes(k) && isHex(v)));
const colorsWrite = o => COLOR_KEYS.filter(k => o[k]).map(k => k + ':' + o[k].toLowerCase()).join(';');
const alpha = (h, a) => `rgba(${hexRgb(h).join()},${a})`, onto = h => contrast(h, '#17140a') >= contrast(h, '#ffffff') ? '#17140a' : '#ffffff';
/* Lo que sale de cada color cambiado: los tonos que van con él y el del texto que lleva encima */
function colorVars(o, base) {
  const v = {}, c = { ...base, ...o };
  for (const k in o) if (!k.startsWith('rain')) v['--' + k] = o[k];
  if (o.ink) v['--veil'] = alpha(o.ink, .82); if (o.solid) v['--panel'] = alpha(o.solid, .8); if (o.line || o.solid) v['--hair'] = mixHex(c.solid, c.line, .5);
  if (o.volt) { v['--volt-hi'] = mixHex(o.volt, '#ffffff', .3); v['--on-volt'] = onto(o.volt); }
  for (const k of ['cpu', 'gpu', 'board', 'loss']) if (o[k]) v['--on-' + k] = onto(o[k]);
  // El texto no se puede perder del todo: sin él no habría forma de volver a Ajustes
  if ((o.tx || o.solid || o.ink) && Math.min(contrast(c.tx, c.solid), contrast(c.tx, c.ink)) < 2.5) v['--tx'] = onto(c.solid);
  return v;
}
/* Pares que cuesta distinguir o leer, para avisar sin impedirlo */
function colorTrouble(c) {
  const bad = [], hard = [['tx', 4.5], ['tx2', 4.5], ['tx3', 3], ['volt', 3], ['warn', 3], ['crit', 3]].filter(([k, n]) => contrast(c[k], c.solid) < n).map(x => x[0]); if (contrast(c.tx, c.raise) < 4.5) hard.push('raise');
  const name = k => COLORS.flatMap(g => g[1]).find(x => x[0] === k)[1]; if (hard.length) bad.push(T`Se lee mal: ${hard.map(name).join(', ')}.`);
  for (const [a, b] of [['volt', 'cpu'], ['volt', 'gpu'], ['cpu', 'gpu']]) if (apart(c[a], c[b]) < 12) bad.push(T`${name(a)} y ${name(b)} se confunden en las gráficas.`);
  return bad.join(' ');
}
const cssHex = v => { const g = cssHex.g || (cssHex.g = document.createElement('canvas').getContext('2d')); g.fillStyle = '#000000'; g.fillStyle = v.trim(); return isHex(g.fillStyle) ? g.fillStyle : '#000000'; };
let themeKey = '', themeTop = '', themeBase = {};
/* Con la app ya en marcha: cambia también la barra de la ventana */
function themeShow(c) { themeApply(c); if (!wallpaper) send({ type: 'marco', v: themeTop }); }
function themeApply(c) {
  const key = [c.theme, c.themeMain, c.themeSecond, c.colors].join(); if (key === themeKey) return; themeKey = key;
  const x = themeOf(c.theme, c.themeMain, c.themeSecond), v = themeVars(x), css = document.documentElement.style, now = getComputedStyle(document.documentElement), own = colorsRead(c.colors);
  for (const k of THEME_VARS) if (v && v[k]) css.setProperty(k, v[k]); else css.removeProperty(k);
  themeBase = {}; for (const k of COLOR_KEYS) if (!k.startsWith('rain')) themeBase[k] = cssHex(now.getPropertyValue('--' + k)); (x.rain || RAIN).forEach((r, i) => { themeBase['rain' + (i + 1)] = rgbHex(r); });
  const mine = colorVars(own, themeBase); for (const k in mine) css.setProperty(k, mine[k]);
  const all = { ...themeBase, ...own }; css.colorScheme = luma(all.ink) > .4 ? 'light' : ''; Rain.look([1, 2, 3].map(i => hexRgb(all['rain' + i])), all.ink);
  themeTop = [all.ink, all.line, all.tx2].join();
  try { localStorage.wrTheme = JSON.stringify({ theme: c.theme, themeMain: c.themeMain, themeSecond: c.themeSecond, colors: c.colors }); } catch (e) { /* solo sirve para no empezar en amarillo */ }
}
/* El último tema, mientras llega el motor */
try { if (localStorage.wrTheme) themeApply(JSON.parse(localStorage.wrTheme)); } catch (e) { /* se queda el de siempre */ }

/* Fichas para elegirlo: en Ajustes y en la bienvenida. value es { theme, themeMain, themeSecond, colors } y change avisa de cada cambio.
   Con all se puede cambiar además cada color. Lo cambiado va con su tema: al volver a él sigue ahí hasta cerrar Ajustes. */
function themePicker(box, name, value, change, all) {
  const own = el('div', 'owncolors'), list = el('div', 'themes'), kept = {}, v = { theme: value.theme, themeMain: value.themeMain, themeSecond: value.themeSecond, colors: value.colors || '' }; list.setAttribute('role', 'radiogroup'); list.setAttribute('aria-label', T('Tema de color'));
  const every = all ? colorEditor(v, () => { paint(); change(v); every.paint(); }) : null;
  const paint = () => { for (const l of list.children) { const x = themeOf(l.dataset.t, v.themeMain, v.themeSecond), i = l.querySelectorAll('i'), o = l.dataset.t === v.theme ? colorsRead(v.colors) : {}, c = x.volt ? [x.volt, x.gpu, x.cpu] : ['#fcee0a', '#f0287f', '#12a5c4']; ['volt', 'gpu', 'cpu'].forEach((k, n) => { i[n].style.background = o[k] || c[n]; }); l.querySelector('input').checked = l.dataset.t === v.theme; } own.hidden = v.theme !== 'propio'; };
  for (const k in THEMES) { const l = el('label', 'theme'), i = el('input'), s = el('span', 'sws'); l.dataset.t = k; i.type = 'radio'; i.name = name; i.value = k; s.append(el('i'), el('i'), el('i')); l.append(i, s, el('b', '', THEMES[k].t)); i.addEventListener('change', () => { kept[v.theme] = v.colors; v.theme = k; v.colors = kept[k] || ''; paint(); change(v); if (every) every.paint(); }); list.append(l); }
  for (const [k, t] of [['themeMain', T('Color principal')], ['themeSecond', T('Segundo color')]]) { const l = el('label', '', t), i = el('input'); i.type = 'color'; i.value = v[k]; i.addEventListener('input', () => { v[k] = i.value; paint(); change(v); if (every) every.paint(); }); l.append(i); own.append(l); }
  own.append(el('p', 'hint', T('El principal es el de los botones y los vatios; el segundo, el de la gráfica y la lluvia. Si uno es muy oscuro, se aclara para que se lea.')));
  box.replaceChildren(list, own, ...(every ? [every.box] : [])); paint(); if (every) every.paint();
}
function colorEditor(v, changed) {
  const box = el('details', 'colors'), rows = {}, note = el('p', 'hint warnline'), all = el('button', 'btn mini', T('Volver a los colores del tema')); note.setAttribute('role', 'status'); all.type = 'button';
  const set = (k, h) => { const o = colorsRead(v.colors); if (h && h !== themeBase[k]) o[k] = h; else delete o[k]; v.colors = colorsWrite(o); changed(); box.dispatchEvent(new Event('input', { bubbles: true })); };
  box.append(el('summary', '', T('Cambiar cada color')), el('p', 'hint', T('Parten del tema elegido y se ven al momento. No se guardan hasta pulsar «Guardar ajustes».')));
  for (const [t, list] of COLORS) {
    const g = el('fieldset', 'colorset'); g.append(el('legend', '', t));
    for (const [k, label] of list) {
      const d = el('div', 'color'), l = el('label'), i = el('input'), off = el('button', 'undo', '↺'); i.type = 'color'; off.type = 'button'; off.title = T`Quitar el cambio de «${label}»`; off.setAttribute('aria-label', off.title);
      i.addEventListener('input', e => { e.stopPropagation(); set(k, i.value); }); off.addEventListener('click', () => { set(k, ''); i.focus(); }); l.append(i, el('span', '', label)); d.append(l, off); g.append(d); rows[k] = { i, off };
    }
    box.append(g);
  }
  all.addEventListener('click', () => { v.colors = ''; changed(); box.dispatchEvent(new Event('input', { bubbles: true })); }); box.append(note, all);
  return { box, paint() { const o = colorsRead(v.colors), c = { ...themeBase, ...o }; for (const k in rows) { rows[k].i.value = c[k]; rows[k].off.hidden = !o[k]; } put(note, colorTrouble(c)); note.hidden = !note.textContent; all.hidden = !v.colors; if (v.colors) box.open = true; } };
}
