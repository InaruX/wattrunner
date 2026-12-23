'use strict';
/* Las cajas de la pestaña PC, al gusto de cada uno. Sin tocar nada se queda la rejilla de estilo.css; al cambiarla, las cajas pasan a filas y
   columnas unas dentro de otras: { d: 'r' o 'c', c: [partes], s: [lo que ocupa cada una] }. Se guarda como «r(300:c(600:power,400:media),700:history)»;
   lo comprueba Panels.cs. */
const PANELS = { power: ['.power', T('Consumo')], media: ['.media', T('Sonido')], history: ['.history', T('Historial')], cpu: ['.cpu', T('Procesador')], gpu: ['.gpu', T('Gráfica')], store: ['.store', T('Memoria, discos y red')], apps: ['.apps', T('Programas')], chats: ['.wa', T('Chats')] };
const panelBox = Object.fromEntries(Object.entries(PANELS).map(([k, v]) => [k, document.querySelector('#pc ' + v[0])])), pcLeft = document.querySelector('#pc .left'), pcSide = document.querySelector('#pc .side');
const MIN = { r: 190, c: 110 };
let edit = null, layKey = '';

/* ---------- El árbol ---------- */
function layParse(s) {
  let i = 0; const node = () => {
    if (/^[rc]\(/.test(s.slice(i))) { const n = { d: s[i], s: [], c: [] }; i += 2; for (;;) { const w = /^\d+/.exec(s.slice(i)); if (!w || s[i + w[0].length] !== ':') return null; i += w[0].length + 1; const k = node(); if (!k) return null; n.s.push(+w[0]); n.c.push(k); if (s[i++] === ')') return n; } }
    const w = /^[a-z]+/.exec(s.slice(i)); if (!w || !PANELS[w[0]]) return null; i += w[0].length; return w[0];
  };
  const t = s ? node() : null; return i === (s || '').length ? t : null;
}
function layText(n) { if (typeof n === 'string') return n; const sum = n.s.reduce((a, b) => a + b, 0) || 1; return `${n.d}(${n.c.map((c, i) => Math.max(1, Math.round(n.s[i] / sum * 1000)) + ':' + layText(c)).join()})`; }
const layLeaves = n => !n ? [] : typeof n === 'string' ? [n] : n.c.flatMap(layLeaves);
/* Sin partes sueltas: una fila de una sola cosa es esa cosa, y una fila dentro de otra fila se junta */
function layNorm(n) {
  if (!n || typeof n === 'string') return n; const c = [], s = [];
  n.c.forEach((x, i) => { const k = layNorm(x); if (!k) return; if (typeof k !== 'string' && k.d === n.d) { const sum = k.s.reduce((a, b) => a + b, 0) || 1; k.c.forEach((y, j) => { c.push(y); s.push(n.s[i] * k.s[j] / sum); }); } else { c.push(k); s.push(n.s[i]); } });
  return c.length > 1 ? { d: n.d, c, s } : c[0] || null;
}
const layMap = (n, f) => typeof n === 'string' ? f(n) : { d: n.d, s: [...n.s], c: n.c.map(x => layMap(x, f)) };
const layRemove = (n, k) => layNorm(layMap(n, x => x === k ? null : x));
const laySwap = (n, a, b) => layMap(n, x => x === a ? b : x === b ? a : x);
/* Pone k a un lado de to, que le deja la mitad de su sitio */
function layInsert(n, to, k, side) { const d = side === 'left' || side === 'right' ? 'r' : 'c', c = side === 'left' || side === 'top' ? [k, to] : [to, k]; return layNorm(layMap(n, x => x === to ? { d, s: [500, 500], c } : x)); }
const layMove = (n, k, to, side) => k === to ? n : side === 'center' ? laySwap(n, k, to) : layInsert(layRemove(n, k), to, k, side);

/* ---------- Pintarlo ---------- */
const panelOn = k => k === 'media' ? cfg.media : k !== 'chats' || cfg.chats.some(c => c !== 'yt');
function layBuild(n) {
  if (!n) return null; if (typeof n === 'string') return panelOn(n) ? panelBox[n] : null;
  const box = el('div', 'lay ' + (n.d === 'r' ? 'row-lay' : 'col-lay')), parts = n.c.map((c, i) => [layBuild(c), i]).filter(p => p[0]); if (parts.length < 2) return parts.length ? parts[0][0] : null;
  parts.forEach(([e, i], at) => { if (at && edit) box.append(layBar(n, parts[at - 1], parts[at])); e.style.flexGrow = n.s[i]; box.append(e); });
  return box;
}
let layStore = null;
function layDraw(tree) {
  const pc = $('pc'); if (!layStore) { layStore = el('div'); layStore.hidden = true; }
  for (const k in panelBox) { panelBox[k].style.flexGrow = ''; const o = panelBox[k].querySelector(':scope>.layov'); if (o) o.remove(); }
  if (!tree) {      // como viene
    pc.classList.remove('custom'); pcLeft.append(panelBox.power, panelBox.media); pcSide.append(panelBox.apps, panelBox.chats); pc.replaceChildren(pcLeft, panelBox.history, panelBox.cpu, panelBox.gpu, panelBox.store, pcSide);
  } else {
    pc.classList.add('custom'); const root = layBuild(tree); layStore.append(...Object.values(panelBox).filter(b => !root || !(root === b || root.contains(b)))); if (root) root.style.flexGrow = 1; pc.replaceChildren(...(root ? [root] : []), layStore);
    if (edit) for (const k of layLeaves(tree)) if (panelOn(k)) panelBox[k].append(layCover(k));
  }
  dispatchEvent(new Event('resize')); chatPlace();
}
/* Al cambiar los ajustes. Mientras se mueven cajas no se toca */
function layApply() { if (edit) return; const key = [cfg.layout, cfg.media, panelOn('chats')].join('|'); if (key === layKey) return; layKey = key; const t = layParse(cfg.layout); if (t || $('pc').classList.contains('custom')) layDraw(t); }

/* ---------- Moverlas ---------- */
/* El árbol de la rejilla que viene, con lo que mide ahora mismo, para que al empezar no salte nada */
function layDefault() {
  const px = (e, k, normal) => { const r = e.getBoundingClientRect(); return innerWidth > 1220 && r[k] > 40 ? Math.round(r[k]) : normal; }, b = panelBox;
  return { d: 'r', s: [px(pcLeft, 'width', 376), px(b.store, 'width', 960), px(pcSide, 'width', 496)], c: [{ d: 'c', s: [px(b.power, 'height', 600), px(b.media, 'height', 400)], c: ['power', 'media'] },
    { d: 'c', s: [px(b.history, 'height', 330), px(b.cpu, 'height', 420), px(b.store, 'height', 220)], c: ['history', { d: 'r', s: [500, 500], c: ['cpu', 'gpu'] }, 'store'] }, { d: 'c', s: [px(b.apps, 'height', 400), px(b.chats, 'height', 600)], c: ['apps', 'chats'] }] };
}
function editStart() {
  if (edit || !cfg) return; setView('pc'); Tip.hide(); const now = layParse(cfg.layout); edit = { tree: now || layDefault(), base: !now, pick: '' };
  document.body.classList.add('editing'); $('lay-bar').hidden = false; editDraw(); $('lay-save').focus();
}
function editEnd(save) {
  if (!edit) return; const text = edit.base ? '' : layText(edit.tree); edit = null; document.body.classList.remove('editing'); $('lay-bar').hidden = $('lay-drop').hidden = true; layKey = '';
  if (save && text !== cfg.layout) { cfg.layout = text; send({ type: 'panel', v: text }); } layDraw(layParse(cfg.layout)); layApply(); if (tick) render(tick); $('lay-edit').focus();
}
function editDraw() {
  layDraw(edit.tree); const has = layLeaves(edit.tree), box = $('lay-add'); box.replaceChildren(...Object.keys(PANELS).filter(k => !has.includes(k) && panelOn(k)).map(k => { const b = el('button', 'btn mini', '+ ' + PANELS[k][1]); b.type = 'button'; b.addEventListener('click', () => editAdd(k)); return b; }));
  put($('lay-text'), edit.pick ? T`Pulsa donde quieras poner «${PANELS[edit.pick][1]}»: en el centro de otra caja para cambiarlas, o en un borde para ponerla a ese lado.` : T('Arrastra una caja sobre otra: al centro se cambian y a un borde se pone a ese lado. Arrastra los huecos para cambiar el tamaño.'));
}
const editSet = (tree, keep) => { if (!tree) return; edit.tree = tree; edit.base = false; edit.pick = ''; $('lay-drop').hidden = true; editDraw(); if (keep) { const c = panelBox[keep].querySelector('.layov'); if (c) c.focus(); } };
/* Una caja que vuelve parte en dos la más grande */
function editAdd(k) { const big = layLeaves(edit.tree).filter(panelOn).map(x => [x, panelBox[x].getBoundingClientRect()]).sort((a, b) => b[1].width * b[1].height - a[1].width * a[1].height)[0]; if (!big) { editSet(layNorm({ d: 'c', s: [500, 500], c: [edit.tree, k] }), k); return; } editSet(layInsert(edit.tree, big[0], k, big[1].width > big[1].height * 1.3 ? 'right' : 'bottom'), k); }
/* A qué lado de una caja apunta el ratón; el centro es la mitad de en medio */
function laySide(r, x, y) { const a = (x - r.left) / r.width, b = (y - r.top) / r.height, l = [['left', a], ['right', 1 - a], ['top', b], ['bottom', 1 - b]].sort((p, q) => p[1] - q[1])[0]; return l[1] > .27 ? 'center' : l[0]; }
function layTarget(x, y, k) { const c = document.elementsFromPoint(x, y).find(e => e.classList.contains('layov')); if (!c || c.dataset.k === k) return null; const r = c.getBoundingClientRect(); return { to: c.dataset.k, r, side: laySide(r, x, y) }; }
function layShow(t) {
  const d = $('lay-drop'); d.hidden = !t; if (!t) return; const { r, side } = t, w = r.width, h = r.height, half = { left: [0, 0, .5, 1], right: [.5, 0, .5, 1], top: [0, 0, 1, .5], bottom: [0, .5, 1, .5], center: [0, 0, 1, 1] }[side];
  Object.assign(d.style, { left: r.left + w * half[0] + 'px', top: r.top + h * half[1] + 'px', width: w * half[2] + 'px', height: h * half[3] + 'px' }); put(d.firstChild, side === 'center' ? T('Cambiarlas') : T('Poner aquí'));
}
function layCover(k) {
  const c = el('div', 'layov'), off = el('button', 'btn mini', T('Quitar')); c.dataset.k = k; c.tabIndex = 0; c.setAttribute('role', 'group'); c.setAttribute('aria-label', T`${PANELS[k][1]}. Con las flechas se cambia con la de al lado; con Supr se quita.`); c.append(el('b', '', PANELS[k][1]), off); c.classList.toggle('pick', edit.pick === k);
  off.type = 'button'; off.hidden = layLeaves(edit.tree).filter(panelOn).length < 2; off.addEventListener('click', () => editSet(layRemove(edit.tree, k)));
  c.addEventListener('pointerdown', e => {
    if (e.button || e.target === off) return; e.preventDefault(); c.focus(); const x0 = e.clientX, y0 = e.clientY; let far = false;
    const move = v => { if (!far && Math.hypot(v.clientX - x0, v.clientY - y0) < 7) return; if (!far) { far = true; edit.pick = ''; c.classList.add('pick'); } layShow(layTarget(v.clientX, v.clientY, k)); };
    const stop = v => {
      removeEventListener('pointermove', move); removeEventListener('pointerup', stop); removeEventListener('pointercancel', stop); if (!edit) return; const from = far ? k : edit.pick, t = v.type === 'pointerup' && from && layTarget(v.clientX, v.clientY, from);
      if (t) { editSet(layMove(edit.tree, from, t.to, t.side), from); return; } $('lay-drop').hidden = true; edit.pick = far || edit.pick === k ? '' : k; editDraw();      // un toque la coge y el siguiente la suelta
    };
    addEventListener('pointermove', move); addEventListener('pointerup', stop); addEventListener('pointercancel', stop);
  });
  c.addEventListener('pointermove', e => { if (edit && edit.pick && !e.buttons) layShow(layTarget(e.clientX, e.clientY, edit.pick)); }); c.addEventListener('pointerleave', () => { if (edit && edit.pick) $('lay-drop').hidden = true; });
  c.addEventListener('keydown', e => {
    if (e.target !== c) return; const way = { ArrowLeft: [-1, 0], ArrowRight: [1, 0], ArrowUp: [0, -1], ArrowDown: [0, 1] }[e.key];
    if (e.key === 'Delete' && !off.hidden) { e.preventDefault(); editSet(layRemove(edit.tree, k)); $('lay-save').focus(); return; } if (!way) return; e.preventDefault();
    const mid = r => [r.left + r.width / 2, r.top + r.height / 2], a = mid(c.getBoundingClientRect()), near = layLeaves(edit.tree).filter(x => x !== k && panelOn(x)).map(x => { const b = mid(panelBox[x].getBoundingClientRect()), along = (b[0] - a[0]) * way[0] + (b[1] - a[1]) * way[1]; return [x, along, along + 2 * Math.abs((b[0] - a[0]) * way[1] + (b[1] - a[1]) * way[0])]; }).filter(x => x[1] > 20).sort((p, q) => p[2] - q[2])[0];
    if (near) editSet(laySwap(edit.tree, k, near[0]), k);
  });
  return c;
}
/* El hueco entre dos cajas: se arrastra para repartir el sitio entre ellas */
function layBar(n, [a, i], [b, j]) {
  const bar = el('div', 'laydiv'), side = n.d === 'r'; bar.tabIndex = 0; bar.setAttribute('role', 'separator'); bar.setAttribute('aria-orientation', side ? 'vertical' : 'horizontal'); bar.setAttribute('aria-label', T('Cambiar el tamaño'));
  const size = e => e.getBoundingClientRect()[side ? 'width' : 'height'], share = (first, all, w) => { const min = Math.min(MIN[n.d], all / 2), v = Math.max(min, Math.min(all - min, first)); n.s[i] = w * v / all; n.s[j] = w - n.s[i]; a.style.flexGrow = n.s[i]; b.style.flexGrow = n.s[j]; edit.base = false; bar.setAttribute('aria-valuenow', Math.round(v / all * 100)); };
  bar.setAttribute('aria-valuenow', Math.round(n.s[i] / (n.s[i] + n.s[j]) * 100));
  bar.addEventListener('pointerdown', e => {
    if (e.button) return; e.preventDefault(); bar.classList.add('on'); const from = side ? e.clientX : e.clientY, first = size(a), all = first + size(b), w = n.s[i] + n.s[j];
    const move = v => share(first + (side ? v.clientX : v.clientY) - from, all, w), stop = () => { removeEventListener('pointermove', move); removeEventListener('pointerup', stop); removeEventListener('pointercancel', stop); bar.classList.remove('on'); }; addEventListener('pointermove', move); addEventListener('pointerup', stop); addEventListener('pointercancel', stop);
  });
  bar.addEventListener('keydown', e => { const s = { ArrowLeft: -1, ArrowUp: -1, ArrowRight: 1, ArrowDown: 1 }[e.key]; if (!s) return; e.preventDefault(); const first = size(a), all = first + size(b); share(first + s * all * .04, all, n.s[i] + n.s[j]); });
  return bar;
}
function buildPanels() {
  $('lay-edit').addEventListener('click', () => edit ? editEnd(false) : editStart()); $('lay-save').addEventListener('click', () => editEnd(true)); $('lay-cancel').addEventListener('click', () => editEnd(false));
  $('lay-reset').addEventListener('click', () => { const was = edit; edit = null; layDraw(null); edit = { ...was, tree: layDefault(), base: true, pick: '' }; editDraw(); });
  addEventListener('keydown', e => { if (e.key !== 'Escape' || !edit || document.querySelector('dialog[open]')) return; if (edit.pick) { edit.pick = ''; $('lay-drop').hidden = true; editDraw(); } else editEnd(false); });
}
