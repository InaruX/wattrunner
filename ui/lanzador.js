'use strict';
/* Lanzador de la vista Juegos: los juegos instalados y los programas elegidos en Ajustes. */
let launchApps = null, launchList = null;
const launchPick = new Map();

function launchMessage(m) {
  if (m.type === 'launch') { launchApps = m.items; launcher(); }
  else if (m.type === 'launchError') { const b = $('launch').querySelector(`[data-id="${CSS.escape(m.id)}"]`); if (b) b.classList.remove('busy'); launchSay(m.text, true); }
  else if (m.type === 'launchCatalog') { launchList = m.apps; launchPick.clear(); for (const a of m.apps) launchPick.set(a.id, a.on); launchChoices(); }
  else if (m.type === 'launchExes') exeFound(m);
  else if (m.type === 'launchExe') { if (m.ok) exeAdd(m); else put($('exe-say'), T('Ese archivo no vale. Tiene que ser un .exe de un disco de este PC.')); }
}
let sayTimer = 0;
function launchSay(text, bad) { const s = $('launch-say'); put(s, text); s.classList.toggle('crit', !!bad); clearTimeout(sayTimer); sayTimer = setTimeout(() => put(s, ''), bad ? 12000 : 6000); }
function launcher() {
  $('launch').replaceChildren(...launchApps.map(a => {
    const b = el('button', a.cover ? 'game cover' : 'game'); b.type = 'button'; b.dataset.id = a.id; b.setAttribute('aria-label', T`Abrir ${a.name}`);
    if (a.img) { const i = new Image(); i.alt = ''; i.src = a.img; i.draggable = false; b.append(i); }
    if (!a.cover) b.append(el('span', '', a.name));
    b.addEventListener('click', () => { if (b.classList.contains('busy')) return; b.classList.add('busy'); setTimeout(() => b.classList.remove('busy'), 5000); launchSay(T`Abriendo ${a.name}…`); Tip.hide(); send({ type: 'abrir', v: a.id }); });
    b.addEventListener('pointermove', e => { if (!b.classList.contains('busy')) Tip.show(e.clientX, e.clientY, a.name, []); });
    b.addEventListener('pointerleave', () => Tip.hide());
    return b;
  }));
  const e = $('launch-empty'); e.hidden = launchApps.length > 0; put(e, T('No hay juegos. Pulsa Elegir para buscarlos o añadir programas.'));
}
/* Lista de Ajustes: se recuerda lo marcado aunque se filtre */
function launchChoices() {
  const q = $('launch-find').value.trim().toLowerCase(), box = $('launch-all');
  const list = (launchList || []).filter(a => !q || a.name.toLowerCase().includes(q)).sort((a, b) => b.on - a.on);
  box.replaceChildren(...list.map(a => { const l = el('label', 'check'), i = el('input'); i.type = 'checkbox'; i.checked = launchPick.get(a.id); i.addEventListener('change', () => { launchPick.set(a.id, i.checked); launchCount(); }); l.append(i, ' ' + a.name); return l; }));
  if (!list.length) box.append(el('p', 'hint', launchList ? T('Ningún programa coincide.') : T('Buscando programas…')));
  launchCount();
}
function launchCount() { const n = [...launchPick.values()].filter(Boolean).length; put($('launch-count'), n === 1 ? T('1 elegido') : T`${n} elegidos`); }
/* Lo que cambia respecto a lo automático. Se conserva lo de programas que ahora no están instalados. */
function launchChanges() {
  if (!launchList) return { launchAdd: cfg.launchAdd, launchHide: cfg.launchHide };
  const known = new Set(launchList.map(a => a.id)), keep = l => (l || []).filter(id => !known.has(id));
  return { launchAdd: [...keep(cfg.launchAdd), ...launchList.filter(a => !a.game && launchPick.get(a.id)).map(a => a.id)],
    launchHide: [...keep(cfg.launchHide), ...launchList.filter(a => a.game && !launchPick.get(a.id)).map(a => a.id)] };
}

/* Buscador de ejecutables: sin escribir nada salen los que parecen juegos; al escribir se busca en todos */
let exeList = null;
const EXE_MAX = 100, exeRows = () => [...$('ed-exes').querySelectorAll('.rowline [data-k=id]')].map(i => i.value.trim().toLowerCase());
function exeReset() { exeList = null; $('exe-box').hidden = true; $('exe-find').value = ''; put($('exe-say'), ''); $('exe-scan').disabled = false; }
function exeScan() { $('exe-scan').disabled = true; put($('exe-say'), T('Buscando… Puede tardar un minuto.')); send({ type: 'exeFind', v: '' }); }
function exeFound(m) {
  if (!m.exes) { if ($('exe-scan').disabled) put($('exe-say'), T`Buscando… ${m.n} encontrados.`); return; }
  exeList = m.exes; $('exe-scan').disabled = false; $('exe-box').hidden = false; const n = m.exes.filter(e => e.game).length;
  put($('exe-say'), (n === 1 ? T('Uno parece un juego.') : n ? T`${n} parecen juegos.` : T('Ninguno parece un juego.')) + ' ' + T('Si no ves el tuyo, escribe su nombre o el de su carpeta.') + (m.part ? ' ' + T('No ha dado tiempo a mirar todas las carpetas: si falta, elige el archivo.') : ''));
  exeDraw(); if (dlg.open && setPage === 'juegos') $('exe-find').focus();
}
function exeAdd(e) {
  if (!exeRows().includes(e.path.toLowerCase())) rowAdd('exes', { id: e.path, name: e.name }).dispatchEvent(new Event('input', { bubbles: true }));
  put($('exe-say'), T`${e.name} añadido. Pulsa «Guardar ajustes» para verlo en el lanzador.`); if (exeList) exeDraw();
}
function exeDraw() {
  const q = $('exe-find').value.trim().toLowerCase().split(/\s+/).filter(Boolean), have = new Set(exeRows()), box = $('exe-all');
  const all = (exeList || []).filter(e => !have.has(e.path.toLowerCase()) && (q.length ? q.every(w => (e.name + ' ' + e.path).toLowerCase().includes(w)) : e.game));
  box.replaceChildren(...all.slice(0, EXE_MAX).map(e => {
    const d = el('div', 'exe'), t = el('div'), b = el('button', 'btn mini', T('Añadir')); b.type = 'button'; b.setAttribute('aria-label', T`Añadir ${e.name}`); b.addEventListener('click', () => { exeAdd(e); $('exe-find').focus(); });
    t.append(el('span', '', e.name), el('small', '', e.path)); d.append(t, b); return d;
  }));
  if (!all.length) box.append(el('p', 'hint', q.length ? T('Ningún ejecutable coincide.') : T('Escribe para buscar entre todos los ejecutables.')));
  else if (all.length > EXE_MAX) box.append(el('p', 'hint', T`Y ${all.length - EXE_MAX} más. Escribe algo para acotar.`));
}
