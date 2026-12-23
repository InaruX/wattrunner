'use strict';
/* Menús de Ajustes: a la izquierda los temas y a la derecha solo el elegido. Se guarda todo junto */
let setPage = 'consumo', setWait = null;
const solo = location.hash === '#settings';      // ventana solo de Ajustes, la que abre el fondo
const setTabs = () => [...$('set-menu').querySelectorAll('button')];
function settingsPage(p) {
  if (!setTabs().some(b => b.dataset.p === p)) return; setPage = p;
  for (const b of setTabs()) { const on = b.dataset.p === p; b.setAttribute('aria-selected', on); b.tabIndex = on ? 0 : -1; $('set-' + b.dataset.p).hidden = !on; if (on && dlg.open) b.scrollIntoView({ block: 'nearest' }); }
  $('set-pages').scrollTop = 0;
}
/* Desde el fondo se abre la ventana de Wattrunner, que es donde se puede escribir */
function askSettings(p) { if (wallpaper) send({ type: 'ajustes', v: p || '' }); else openSettings(p); }
function settingsFans() {
  const box = $('fan-names'); box.replaceChildren(); delete box.dataset.clear; $('fan-reset').hidden = !Object.keys(cfg.fanNames).length; $('fan-reset').firstElementChild.onclick = fanReset;
  for (const f of tick ? tick.fans : []) { const l = el('label', '', T`Nombre del ventilador «${f.hub ? f.name + ', ' + f.hub : f.name}»`), i = el('input'); i.type = 'text'; i.maxLength = 28; i.value = f.name; i.dataset.fan = f.id; i.dataset.was = f.name; l.append(i); box.append(l); }
  for (const p of tick ? tick.probes : []) { const l = el('label', '', T`Nombre de la temperatura «${p.name}, ${p.hub}», ahora ${num(p.v)} °C`), i = el('input'); i.type = 'text'; i.maxLength = 28; i.value = p.name; i.dataset.fan = p.id; i.dataset.was = p.name; l.append(i); box.append(l); }
  $('hub-list').replaceChildren(...(tick ? tick.hubs : []).map(h => el('li', '', hubText(h) || (h.state ? T`${h.name}: escuchando…` : T`${h.name}: leyendo sus datos.`)))); $('hub-list').hidden = !$('hub-list').children.length;
}
/* Qué da cada programa abierto. Los cerrados no se nombran */
function programText(p) {
  if (p.state === 'falla') return T`${p.name}: está abierto, pero no contesta. Puede que haya cambiado con una actualización.`;
  if (p.state === 'nada') return T`${p.name}: está abierto, pero no da ningún dato que sirva.`;
  const l = [p.ram && T`RAM (${p.ram})`, p.fans && T`ventiladores (${p.fans})`, p.temps && T`otras temperaturas (${p.temps})`, p.psus && T('fuente')].filter(Boolean);
  return `${p.name}: ` + (l.length ? new Intl.ListFormat(LOC).format(l) : T('uso del procesador')) + '.';
}
function programDraw() {
  const box = $('program-list'), l = tick && cfg.programs ? tick.programs.filter(p => p.state !== 'cerrado').map(programText) : [], key = l.join('|'); if (box.dataset.key === key) return;
  box.dataset.key = key; box.replaceChildren(...l.map(t => el('li', '', t))); box.hidden = !l.length;
}
/* La temperatura de la RAM: de dónde sale o por qué no */
function ramDraw() {
  programDraw(); const r = tick && !wallpaper && cfg.ramTemp ? tick.ram : null, box = $('ram-find'); box.hidden = !r; if (!r) return;
  put(box, (r.sticks.length ? T`Se lee la temperatura de ${r.sticks.length} de ${r.modules} módulos.` + ' ' + T`La da ${r.from}.` : T('Ahora ningún programa abierto la da.')) + (info && info.ramParts ? ' ' + T`Módulos: ${info.ramParts}.` : ''));
}
/* Listas que se pueden alargar: luces, cámaras, servicios… Cada fila son sus campos y un botón para quitarla */
/* Zonas del mercado eléctrico europeo que da Energy-Charts. El nombre del país lo pone el navegador en su idioma */
const ZONES = Object.entries({ AT: '', BE: '', BG: '', CH: '', CZ: '', 'DE-LU': '', DK1: '1', DK2: '2', EE: '', ES: '', FI: '', FR: '', GR: '', HR: '', HU: '', 'IT-North': 'Nord', 'IT-Centre-North': 'Centro-Nord', 'IT-Centre-South': 'Centro-Sud', 'IT-South': 'Sud', 'IT-Calabria': 'Calabria', 'IT-Sicily': 'Sicilia', 'IT-Sardinia': 'Sardegna', LT: '', LV: '', ME: '', NL: '', NO1: 'NO1', NO2: 'NO2', NO3: 'NO3', NO4: 'NO4', NO5: 'NO5', PL: '', PT: '', RO: '', RS: '', SE1: 'SE1', SE2: 'SE2', SE3: 'SE3', SE4: 'SE4', SI: '', SK: '' })
  .map(([z, more]) => [z, new Intl.DisplayNames([LOC], { type: 'region' }).of(z.slice(0, 2)) + (z === 'DE-LU' ? ', ' + new Intl.DisplayNames([LOC], { type: 'region' }).of('LU') : more ? ' (' + (z.startsWith('DK') ? z : more) + ')' : '')]).sort((a, b) => a[1].localeCompare(b[1], LOC));
const MONTHS = Object.fromEntries([...Array(12).keys()].map(i => [i + 1, cap(dateTx(new Date(2026, i, 1), { month: 'long' }))])), PERIOD_NEW = { from: '00:00', to: '08:00', m1: 1, m2: 12 };
const ROWSETS = {
  lights: [['id', 'light.salon', T('Entidad de la luz'), 'dl-lights'], ['name', T('Nombre'), T('Nombre de la luz')], ['icon', { lamp: T('Lámpara'), strip: T('Tira LED') }, T('Dibujo')], ['img', '/local/salon.png', T('Imagen con la luz encendida')]],
  cameras: [['id', 'camera.entrada', T('Entidad de la cámara'), 'dl-cameras'], ['name', T('Nombre'), T('Nombre de la cámara')]],
  exes: [['id', 'C:\\Juegos\\juego.exe', T('Archivo del juego')], ['name', T('Nombre'), T('Nombre del juego')]],
  guides: [['id', T('Nombre del juego'), T('Nombre del juego')], ['url', 'https://…', T('Web de la guía')]],
  services: [['id', 'jellyfin', T('Nombre en Proxmox')], ['name', 'Jellyfin', T('Nombre que se muestra')], ['url', 'http://…', T('Web del servicio')]],
  periods: [['name', T('Valle'), T('Nombre')], ['days', { all: T('Todos los días'), work: T('De lunes a viernes'), weekend: T('Fines de semana'), sat: T('Sábados'), sun: T('Domingos') }, T('Días')], ['from', '', T('Desde')], ['to', '', T('Hasta')], ['m1', MONTHS, T('Desde el mes')], ['m2', MONTHS, T('Hasta el mes')], ['price', '0.15', T('Precio por kWh')]],
  mounts: [['id', '/mnt/disco1', T('Carpeta del disco')], ['name', T('Películas'), T('Nombre del disco')]] };
function rowAdd(id, data) {
  const d = el('div', 'rowline'), off = el('button', 'btn mini', T('Quitar')); d.style.setProperty('--n', ROWSETS[id].length); d.was = data || (id === 'periods' ? PERIOD_NEW : {}); d.classList.toggle('tall', id === 'periods');
  for (const [k, hint, label, list] of ROWSETS[id]) {
    let i; if (typeof hint === 'object') { i = el('select'); for (const o in hint) { const x = el('option', '', hint[o]); x.value = o; i.append(x); } i.value = d.was[k] || Object.keys(hint)[0]; }
    else { i = el('input'); i.type = k === 'url' ? 'url' : k === 'from' || k === 'to' ? 'time' : k === 'price' ? 'number' : 'text'; i.placeholder = hint; i.value = d.was[k] ?? ''; if (i.type === 'time') { i.step = 1800; i.required = true; } if (k === 'price') { i.min = 0; i.max = 1000; i.step = 'any'; i.required = true; } i.maxLength = 300; i.autocomplete = 'off'; i.spellcheck = false; if (list) i.setAttribute('list', list); }
    i.dataset.k = k; if (id === 'periods') { const l = el('label', '', label); l.append(i); d.append(l); } else { i.setAttribute('aria-label', label); d.append(i); }
  }
  off.type = 'button'; off.addEventListener('click', () => { const box = d.parentElement; d.remove(); box.dispatchEvent(new Event('input', { bubbles: true })); });
  d.append(off); $('ed-' + id).querySelector('.rowlist').append(d); return d;
}
const rowsFill = id => { $('ed-' + id).querySelector('.rowlist').replaceChildren(); for (const x of cfg[id]) rowAdd(id, x); };
/* Las filas sin el primer campo no cuentan. Se conserva lo que no se ve aquí, como el sitio de cada luz en el plano */
const rowsRead = id => [...$('ed-' + id).querySelectorAll('.rowline')].map(d => ({ ...d.was, ...Object.fromEntries([...d.querySelectorAll('[data-k]')].map(i => [i.dataset.k, i.value.trim()])) })).filter(x => x.id || id === 'periods').map(x => id === 'periods' ? { ...x, m1: +x.m1, m2: +x.m2, price: +x.price } : x);

const fields = () => [...form.elements].filter(e => e.name && e.name in cfg && e.name !== 'monitorWatts');
function options(name, list) { const s = form.elements[name]; if (!list.some(x => x[0] === cfg[name])) list.push([cfg[name], T`${cfg[name]} (no se detecta)`]); s.replaceChildren(...list.map(([v, t]) => { const o = el('option', '', t); o.value = v; return o; })); }
function settingsFill() {
  if (!form.elements.zone.options.length) form.elements.zone.append(...ZONES.map(([v, t]) => { const o = el('option', '', t); o.value = v; return o; })); if (!ZONES.some(z => z[0] === cfg.zone)) cfg.zone = 'DE-LU';
  options('gpu', [['', T('Automática')], ...[...new Set(info.gpus)].map(g => [g, g])]);
  $('gpu-show').hidden = info.gpus.length < 2;
  options('boardSensor', [['', T('Mostrar')], ['no', T('No mostrar')]]);
  options('pumpFan', [['', T('Automática')], ...(tick ? tick.fans : []).filter(f => !f.gpu).map(f => [f.id, T`${f.hub ? f.name + ', ' + f.hub : f.name}, ahora ${num(f.rpm)} RPM`]), ['no', T('No tengo')]]);
  for (const e of fields()) if (e.type === 'checkbox') e.checked = cfg[e.name]; else e.value = cfg[e.name];
  themePicker($('set-themes'), 'setTheme', cfg, v => { for (const k in v) form.elements[k].value = v[k]; themeShow(v); }, true);
  for (const i of form.querySelectorAll('[data-tab]')) i.checked = cfg.tabs.includes(i.dataset.tab);
  for (const i of form.querySelectorAll('[data-chat]')) i.checked = cfg.chats.includes(i.dataset.chat);
  for (const id in ROWSETS) rowsFill(id);
  settingsNeeds(); $('cine-link-note').textContent = cineAsked ? $('cine-link-note').textContent : T('Te dará un código para aprobarlo en Jellyfin. No hace falta escribir ninguna contraseña.');
  form.elements.monitorWatts.value = cfg.monitorWatts || Math.round(info.monitorsWatts);
  put($('mon-hint'), info.monitors.length ? T`Detectados: ${info.monitors.join(', ')}. Se cuentan 28 W por cada uno si no pones otra cosa.` : T('No se ha detectado ningún monitor.'));
  settingsFans(); ramDraw(); curvesDraw(true); $('pulse-token').value = ''; $('pulse-token').placeholder = srvKey ? T('Guardada. Escribe otra para cambiarla') : '';
  cineJelly(); $('ag-user').value = $('ag-pass').value = ''; $('ag-user').required = $('ag-pass').required = false; $('ag-user').placeholder = $('ag-pass').placeholder = netKey ? T('Guardado. Escribe otro para cambiarlo') : '';
  $('ha-token').value = ''; $('ha-token').placeholder = haKey ? T('Guardada. Escribe otra para cambiarla') : '';
  put($('ha-note'), haKey && cfg.haUrl ? T('Rellena las listas de abajo con lo que hay en tu casa.') : T('Escribe antes la dirección y la clave.')); put($('wall-note'), '');
  $('about-facts').replaceChildren(...[[T('Versión'), info.version], [T('Datos'), info.data], [T('Permisos'), info.admin ? T('De administrador') : T('Normales')]].map(([t, v]) => { const d = el('div'); d.append(el('dt', '', t), el('dd', '', v)); return d; }));
}
/* Bajo cada pestaña que aún no puede salir, qué le falta. Un aviso solo si está marcada */
function settingsNeeds() { for (const p of form.querySelectorAll('[data-need]')) { const t = p.dataset.need, yt = form.querySelector('[data-chat=yt]').checked; p.hidden = !ready || !form.querySelector(`[data-tab=${t}]`).checked || (t === 'cine' ? ready.jelly || yt : ready[t]); } }
/* Lo que hace falta para probar una conexión se guarda ya, sin esperar al botón de guardar */
function settingsNow(patch, tab) { cfg = { ...cfg, ...patch, tabs: [...new Set([...cfg.tabs, tab])] }; form.querySelector(`[data-tab=${tab}]`).checked = true; if (info) info.first = false; send({ type: 'config', config: cfg }); }
/* Quita todos los nombres puestos a mano, también los de los que ahora están parados. Vale al guardar. */
function fanReset() { const box = $('fan-names'); box.dataset.clear = '1'; $('fan-reset').hidden = true; for (const i of box.querySelectorAll('input')) if (cfg.fanNames[i.dataset.fan]) { i.value = ''; i.placeholder = T('El de su programa'); } }
function settingsRead() {
  const c = { ...cfg }, names = $('fan-names').dataset.clear ? {} : { ...cfg.fanNames }, mw = Number(form.elements.monitorWatts.value);
  for (const e of fields()) c[e.name] = e.type === 'checkbox' ? e.checked : typeof cfg[e.name] === 'number' ? Number(e.value) : e.value.trim();
  for (const i of $('fan-names').querySelectorAll('input')) if (i.value.trim() !== i.dataset.was) { if (i.value.trim()) names[i.dataset.fan] = i.value.trim(); else delete names[i.dataset.fan]; }
  const picked = k => [...form.querySelectorAll(`[data-${k}]`)].filter(i => i.checked).map(i => i.dataset[k]);
  for (const id in ROWSETS) c[id] = rowsRead(id);
  c.lights.forEach((l, i) => { if (l.x == null) { l.x = 6 + i % 10 * 9.5; l.y = 92 - Math.floor(i / 10) * 12; } });      // las nuevas, en fila abajo hasta que se coloquen
  return { ...c, tabs: picked('tab'), chats: picked('chat'), monitorWatts: mw === Math.round(info.monitorsWatts) ? 0 : mw, fanNames: names, ...launchChanges() };
}
/* Lo que hay en Home Assistant, para elegirlo al escribir */
function homeList(m) {
  if (m.error) { put($('ha-note'), m.error); return; }
  for (const k of ['lights', 'cameras', 'temps']) $('dl-' + k).replaceChildren(...m.all[k].map(x => { const o = el('option', '', x.name); o.value = x.id; return o; }));
  put($('ha-note'), T`${num(m.all.lights.length)} luces y enchufes, ${num(m.all.cameras.length)} cámaras y ${num(m.all.temps.length)} termómetros. Pulsa en un campo vacío para ver la lista.`);
}
function wallDone(m) { $('wall-go').disabled = false; put($('wall-note'), m.error || T('Instalado. Elígelo en Wallpaper Engine, en Instalados.')); }
function settingsClean() { for (const b of setTabs()) b.classList.remove('dirty'); $('set-dirty').hidden = true; settingsTariff(); }
function settingsTariff() {
  const m = form.elements.priceMode.value, own = m === 'fijo' || m === 'tramos'; for (const e of $('set-luz').querySelectorAll('[data-mode]')) { e.hidden = !e.dataset.mode.split(' ').includes(m); for (const i of e.querySelectorAll('input')) i.disabled = e.hidden; }
  put($('price-name'), m === 'fijo' ? T('Precio por kWh') : m === 'tramos' ? T('Precio por kWh el resto del tiempo') : T('Precio de reserva por kWh'));
  put($('price-hint'), own ? T('En unidades, no en céntimos: 0,15. Si pagas por escalones, el del escalón al que sueles llegar.') : T('Con impuestos. Solo se usa si falta el precio por horas.'));
  put($('tax-hint'), own ? T('Déjalo en 0 si tus precios ya los llevan.') : T('El IVA o lo que haya en tu país.'));
}
function buildSettings() {
  const menu = $('set-menu');
  menu.addEventListener('click', e => { const b = e.target.closest('button'); if (b) settingsPage(b.dataset.p); });
  menu.addEventListener('keydown', e => {
    const l = setTabs(), i = l.findIndex(b => b.dataset.p === setPage), n = { ArrowDown: i + 1, ArrowUp: i - 1, Home: 0, End: l.length - 1 }[e.key]; if (n === undefined) return;
    e.preventDefault(); const b = l[(n + l.length) % l.length]; settingsPage(b.dataset.p); b.focus();
  });
  form.addEventListener('input', e => {
    settingsTariff(); settingsNeeds(); if (e.target.id === 'launch-find' || e.target.id === 'exe-find' || e.target.id === 'autostart') return;      // buscar no cambia nada y el arranque se aplica al momento
    const page = e.target.closest('.setpage'); if (page && menu.querySelector(`[data-p=${page.id.slice(4)}]`)) menu.querySelector(`[data-p=${page.id.slice(4)}]`).classList.add('dirty'); $('set-dirty').hidden = false;
  });
  let jumped = false;      // un dato mal puesto en otro menú: se salta a él para que se vea el aviso
  form.addEventListener('invalid', e => { if (jumped) return; jumped = true; setTimeout(() => { jumped = false; }, 0); settingsPage(e.target.closest('.setpage').id.slice(4)); }, true);
  if (solo) dlg.addEventListener('close', () => send({ type: 'cerrar' }));      // después de enviar lo guardado
  $('set-cancel').addEventListener('click', () => dlg.close(''));
  form.addEventListener('click', e => { const b = e.target.closest('[data-add]'); if (b) rowAdd(b.dataset.add).querySelector('input').focus(); });
  form.addEventListener('keydown', e => { if (e.key === 'Enter' && e.target.closest('.rowline')) e.preventDefault(); });      // en una lista no guarda
  form.addEventListener('click', e => { const b = e.target.closest('[data-go]'); if (b) settingsPage(b.dataset.go); });
  $('ha-list').addEventListener('click', () => {
    const u = form.elements.haUrl, k = $('ha-token'); if (!u.value.trim() || !u.reportValidity() || (!haKey && !k.value.trim())) { put($('ha-note'), T('Escribe antes la dirección y la clave.')); return; }
    put($('ha-note'), T('Leyendo…')); settingsNow({ haUrl: u.value.trim() }, 'casa'); if (k.value.trim()) { send({ type: 'haToken', v: k.value.trim() }); k.value = ''; k.placeholder = T('Guardada. Escribe otra para cambiarla'); } send({ type: 'casaLista' });
  });
  $('wall-go').addEventListener('click', () => { $('wall-go').disabled = true; put($('wall-note'), T('Copiando…')); send({ type: 'fondo' }); });
  $('open-data').addEventListener('click', () => send({ type: 'carpeta' }));
  settingsPage(setPage);
}
