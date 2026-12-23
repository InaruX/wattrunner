'use strict';
/* Vista «Casa»: plano con luces y cámaras. Los datos los trae el motor desde Home Assistant. */
let view = 'pc', haKey = false, zoom = '';
const LAMP = 'M11 2h2v7h4l4 7H3l4-7h4zM9 18h6a3 3 0 0 1-6 0z';
const STRIP = 'M2 8h20v8H2zm3 2.500v3h3v-3zm5.500 0v3h3v-3zm5.500 0v3h3v-3z';
let lamps = [], cams = [], baseImg, planNote, hasPlan = false, homeFor = '', moving = false;

/* Las luces y las cámaras salen de Ajustes: si cambian, se vuelve a montar */
function buildHome() {
  const key = JSON.stringify([cfg.lights, cfg.cameras, cfg.planImg]); if (key === homeFor) return; homeFor = key;
  lamps = cfg.lights.map(l => ({ id: l.id, t: l.name || l.id.split('.')[1].replace(/_/g, ' '), x: l.x, y: l.y, d: l.icon === 'strip' ? STRIP : LAMP })); cams = cfg.cameras.map(c => ({ id: c.id, t: c.name || c.id.split('.')[1].replace(/_/g, ' ') }));
  const box = $('plan'); box.replaceChildren(); $('cams').replaceChildren(); hasPlan = false; if (zoom) setZoom(''); moveLights(false);
  box.classList.toggle('list', !cfg.planImg); $('casa').classList.toggle('nocams', !cams.length); $('lights-move').hidden = wallpaper || !cfg.planImg || !lamps.length; $('lights-off').hidden = !lamps.length;
  if (cfg.planImg) {
    baseImg = el('img'); baseImg.alt = T('Plano de la casa'); planNote = el('p', 'note plannote', T('No se encuentra la imagen del plano en Home Assistant. Revisa su dirección en Ajustes, Casa.')); planNote.hidden = true; box.append(planNote, baseImg);
    baseImg.addEventListener('load', () => box.style.setProperty('--r', baseImg.naturalWidth / baseImg.naturalHeight || 1.6));
    for (const l of lamps) { l.img = el('img', 'lit'); l.img.alt = ''; box.append(l.img); }
  }
  for (const l of lamps) {
    const b = l.btn = el('button', 'lamp'), w = el('div', 'lampbox'); b.type = 'button'; b.style.left = l.x + '%'; b.style.top = l.y + '%'; b.disabled = true;
    b.innerHTML = `<svg viewBox="0 0 24 24" aria-hidden="true"><path fill-rule="evenodd" d="${l.d}"/></svg>`;      // icono propio
    b.setAttribute('aria-label', l.t);
    b.addEventListener('click', () => { if (moving) return; b.classList.add('busy'); send({ type: 'luz', v: l.id }); });
    b.addEventListener('pointerdown', e => { if (moving) { b.setPointerCapture(e.pointerId); l.drag = true; Tip.hide(); } }); b.addEventListener('pointerup', () => { l.drag = false; });
    b.addEventListener('pointermove', e => {
      if (l.drag) { const r = box.getBoundingClientRect(), at = (v, a, n) => Math.round(Math.max(0, Math.min(100, (v - a) / n * 100)) * 10) / 10; l.x = at(e.clientX, r.left, r.width); l.y = at(e.clientY, r.top, r.height); b.style.left = l.x + '%'; b.style.top = l.y + '%'; return; }
      Tip.show(e.clientX, e.clientY, l.t, [{ v: moving ? T('Arrástrala a su sitio') : l.state === 'on' ? T('Encendida') : l.state === 'off' ? T('Apagada') : T('No disponible'), t: '' }]);
    });
    b.addEventListener('pointerleave', () => Tip.hide());
    w.append(b, el('span', '', l.t)); box.append(w);
  }
  for (const c of cams) {
    const b = c.box = el('button', 'panel cam'), r = el('div', 'row'); b.type = 'button'; r.append(el('b', '', c.t), c.hint = el('span', '', T('Ampliar')));
    c.shot = el('div', 'shot', T('Cargando imagen…')); b.append(r, c.shot); $('cams').append(b);
    b.addEventListener('click', () => { setZoom(zoom ? '' : c.id); watchHome(); });
  }
}
/* Colocar las luces sobre el plano, arrastrando. Se guarda al terminar */
function moveLights(on) {
  const was = moving; moving = on; $('plan').classList.toggle('moving', on); $('lights-move').setAttribute('aria-pressed', on); put($('lights-move'), on ? T('Guardar sitio') : T('Colocar luces'));
  for (const l of lamps) if (l.btn && on) l.btn.disabled = false;
  if (!was || on || !lamps.length || !lamps[0].btn) return;
  cfg = { ...cfg, lights: cfg.lights.map(l => { const p = lamps.find(x => x.id === l.id); return p ? { ...l, x: p.x, y: p.y } : l; }) }; homeFor = JSON.stringify([cfg.lights, cfg.cameras, cfg.planImg]);
  send({ type: 'config', config: cfg }); watchHome();
}
/* Sin la imagen del plano, las luces salen en una lista */
function showPlan(images) {
  const ok = !!images.off; if (!ok && moving) moveLights(false);
  $('plan').classList.toggle('list', !ok); planNote.hidden = ok; baseImg.hidden = !ok; $('lights-move').hidden = wallpaper || !ok || !lamps.length;
  if (ok) baseImg.src = images.off;
  for (const l of lamps) { l.img.hidden = !ok || !images[l.id]; if (images[l.id]) l.img.src = images[l.id]; }
}
function setZoom(id) {
  zoom = id; $('casa').classList.toggle('zoom', !!zoom);
  for (const x of cams) { x.box.classList.toggle('big-cam', x.id === zoom); put(x.hint, zoom ? T('Volver') : T('Ampliar')); }
}
function homeError(text, settings) {
  if (text && zoom) setZoom('');      // el aviso va sobre el plano
  $('home-msg').hidden = !text; put($('home-text'), text || ''); $('home-settings').hidden = !settings; }
function homeMessage(m) {
  if (m.type === 'haPlan') { hasPlan = true; if (cfg.planImg) showPlan(m.images); }
  else if (m.type === 'haState') {
    homeError(lamps.length || cams.length ? '' : T('Ya hay conexión. Elige en Ajustes qué luces y cámaras quieres ver.'), true);
    for (const l of lamps) {
      l.state = m.lights[l.id]; const on = l.state === 'on';
      if (l.img) l.img.classList.toggle('on', on); l.btn.classList.toggle('on', on); l.btn.classList.remove('busy');
      l.btn.disabled = !moving && !on && l.state !== 'off'; l.btn.setAttribute('aria-pressed', on);
    }
    put($('room-temp'), m.temp == null ? '' : num(m.temp, 1) + ' °C');
    $('lights-off').disabled = !lamps.some(l => l.state === 'on');
  } else if (m.type === 'haCam') {
    const c = cams.find(x => x.id === m.id); if (!c) return;
    if (!m.src) { c.img = null; c.shot.textContent = T('La cámara no responde. Se vuelve a intentar sola.'); return; }
    if (!c.img) { c.img = el('img'); c.img.alt = T`Cámara: ${c.t}`; c.shot.replaceChildren(c.img); }
    c.img.src = m.src;
  } else if (m.type === 'haStatus') {
    haKey = m.hasKey;
    if (m.error === 'clave') homeError(T('Para ver tu casa, añade en Ajustes la clave de acceso de Home Assistant.'), true);
    else if (m.error === 'rechazada') homeError(T('Home Assistant no acepta la clave. Crea otra y cámbiala en Ajustes.'), true);
    else if (m.error === 'direccion') homeError(T('Falta la dirección de Home Assistant en Ajustes.'), true);
    else if (m.error) homeError(T`${m.error} Se vuelve a intentar solo.`);
    else if (!hasPlan) homeError(T('Conectando con Home Assistant…'));
  }
}
/* El motor solo consulta la casa y las cámaras mientras esta vista esté a la vista. */
function watchHome() { if (view === 'casa' && !document.hidden) send({ type: 'casa', v: hasPlan ? zoom : 'plano' }); }
function setView(v) {
  view = ['juegos', 'cine', 'casa', 'servidor', 'red'].includes(v) && (!cfg || tabOn(v)) ? v : 'pc'; if (moving) moveLights(false);
  for (const x of ['pc', 'juegos', 'cine', 'casa', 'servidor', 'red']) $(x).hidden = view !== x;
  for (const b of $('view').children) b.setAttribute('aria-pressed', b.dataset.v === view);
  restSet(); Tip.hide(); watchHome(); watchServer('abrir'); watchNet('abrir'); watchGames(); watchMedia('abrir'); watchCinema('abrir'); chatPlace(); alertsDraw();
  if ((view === 'pc' || view === 'red') && tick) { dispatchEvent(new Event('resize')); render(tick); }
}
