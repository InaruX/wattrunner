'use strict';
/* Pestaña «Cine»: lo último añadido a Jellyfin y lo que está a medias. Al pasar por un cartel se ve su ficha; al pulsarlo se abre. */
let cine = null, cineKind = 'all', cineAt = '', cineAsked = false; const posters = new Map(), cineArt = {};

function cineMessage(m) {
  if (m.type === 'cineState') { cine = m; cineSay(''); if (view === 'cine') cineDraw(); }
  else if (m.type === 'cineArt') { Object.assign(cineArt, m.images); for (const n of document.querySelectorAll('#cine [data-img]')) if (m.images[n.dataset.img]) cinePaint(n); }
  else if (m.type === 'cineCode') cineSay(T('En Jellyfin, con tu usuario, abre tu perfil, entra en Conexión rápida y escribe este código:'), 'codigo', m.code);
  else if (m.type === 'cineStatus') {
    if (!m.linked) { cine = null; cineDraw(); }
    const e = m.error; if (ready && !ready.jelly && !cineAsked && cfg && cfg.chats.includes('yt')) { cineJelly(); return; }
    if (!e) { if (!cine) cineSay(T('Leyendo tu Jellyfin…')); }
    else if (e === 'conectar') cineSay(T('Conecta Wattrunner con tu Jellyfin para ver aquí lo último que se añade. No hace falta escribir ninguna contraseña.'), 'conectar');
    else if (e === 'rechazada') cineSay(T('Jellyfin ya no acepta esta conexión. Vuelve a conectar para seguir.'), 'conectar');
    else if (e === 'direccion') cineSay(T('Falta la dirección de Jellyfin.'), 'ajustes');
    else if (!m.linked) cineSay(e, 'conectar'); else if (!cine) cineSay(e); else put($('cine-count'), e);      // con la lista a la vista basta un aviso
  }
}
/* Sin Jellyfin la pestaña es solo YouTube */
function cineJelly() {
  $('h-cnew').firstChild.data = (!ready || ready.jelly ? T('Últimas añadidas') : 'YouTube') + ' ';
  $('cine-link').hidden = !ready || !ready.jelly; $('cine-join').hidden = !$('cine-link').hidden; if (!$('cine-link').hidden) $('cine-link-wait').hidden = true;
  if (ready && !ready.jelly && cfg.chats.includes('yt')) cineSay(T('Abre YouTube aquí mismo y entra con tu cuenta. Si tienes un servidor de Jellyfin, puedes conectarlo en Ajustes, Cine.'), 'youtube');
}
function cineSay(text, act, code) {
  // En Ajustes, lo mismo: el código o el motivo por el que no se ha podido
  $('cine-link-wait').hidden = !code; put($('cine-link-code'), code || ''); if (act !== 'youtube' && act !== 'ajustes' && (code || cineAsked)) put($('cine-link-note'), text || '');
  $('cine-msg').hidden = !text; put($('cine-text'), text || ''); $('cine-code').hidden = !code; put($('cine-code'), code || '');
  const b = $('cine-act'); b.hidden = !act; b.dataset.act = act || ''; put(b, act === 'youtube' ? T('Abrir YouTube') : act === 'codigo' ? T('Abrir Jellyfin') : act === 'ajustes' ? T('Abrir ajustes') : T('Conectar con Jellyfin'));
}
function watchCinema(v) { if (view !== 'cine' || document.hidden) return; send({ type: 'cine', v: v || '' }); if (v && cine) cineDraw(); }

function cinePaint(n) {
  const src = cineArt[n.dataset.img]; if (n.dataset.src === (src ? n.dataset.img : '')) return; n.dataset.src = src ? n.dataset.img : '';
  if (src) { const i = new Image(); i.alt = ''; i.src = src; i.draggable = false; n.replaceChildren(i); } else n.replaceChildren(el('span', '', n.dataset.name));
}
function cinePoster(n, id, name) { n.dataset.img = id || ''; n.dataset.name = name; cinePaint(n); }
const cineNew = x => x.kind === 'movie' ? [T('Película'), x.year].filter(Boolean).join(', ') : x.fresh > 1 ? T`${num(x.fresh)} episodios nuevos` : x.ep || T('Serie');

function cineDraw() {
  const all = cine ? cine.items : [], list = all.filter(x => cineKind === 'all' || x.kind === cineKind), week = all.filter(x => x.when > Date.now() / 1000 - 7 * 86400).length;
  put($('cine-count'), !all.length ? '' : week === 1 ? T`${week} novedad esta semana` : week ? T`${num(week)} novedades esta semana` : T('Nada nuevo esta semana'));
  const order = list.map(x => {
    let b = posters.get(x.id);
    if (!b) {
      b = el('button', 'poster'); b.type = 'button'; b.append(el('div', 'pimg'), el('b'), el('span'));
      b.addEventListener('click', () => send({ type: 'cine', v: x.id }));
      for (const e of ['pointerenter', 'focus']) b.addEventListener(e, () => cineShow(x.id));
      posters.set(x.id, b);
    }
    cinePoster(b.children[0], x.img, x.name); put(b.children[1], x.name); put(b.children[2], cineNew(x)); return b;
  });
  const box = $('cine-list'), now = box.children; if (order.length !== now.length || order.some((b, i) => b !== now[i])) box.replaceChildren(...order);
  for (const k of posters.keys()) if (!all.some(x => x.id === k)) posters.delete(k);
  $('cine-empty').hidden = !cine || list.length > 0;
  cineShow(list.some(x => x.id === cineAt) ? cineAt : list.length ? list[0].id : '');

  const going = cine ? cine.going : []; $('going-empty').hidden = going.length > 0;
  put($('going-empty'), cine ? T('No tienes nada a medias.') : T('Aquí saldrá lo que dejes a medias.'));
  $('going-list').replaceChildren(...going.map(g => {
    const b = el('button', 'going'), t = el('div', 'gtext'), p = el('div', 'thumb'); b.type = 'button'; cinePoster(p, g.img, g.name[0]);
    t.append(el('b', '', g.name)); if (g.ep) t.append(el('span', 'note', [g.ep, g.title].filter(Boolean).join(', ')));
    if (g.pct != null) { const m = el('div', 'meter'), i = el('i'); i.style.width = g.pct + '%'; m.append(i); t.append(m); }
    t.append(el('span', 'note', g.pct != null ? T`Quedan ${hm(g.left * 60)}` : T('Siguiente episodio') + (g.left ? `, ${hm(g.left * 60)}` : '')));
    b.append(p, t); b.addEventListener('click', () => send({ type: 'cine', v: g.id })); return b;
  }));
}
function cineShow(id) {
  const x = cine && cine.items.find(i => i.id === id); cineAt = x ? id : ''; $('cine-card').hidden = !x; $('card-none').hidden = !!x;
  for (const [k, b] of posters) b.classList.toggle('on', k === cineAt);
  if (!x) return;
  cinePoster($('card-img'), x.img, x.name); put($('card-name'), x.name);
  put($('card-line'), [x.kind === 'movie' ? T('Película') : T('Serie'), x.year, x.mins && (x.kind === 'series' ? T`${hm(x.mins * 60)} por episodio` : hm(x.mins * 60))].filter(Boolean).join(', '));
  put($('card-genres'), x.genres.join(', ')); put($('card-about'), x.about || T('Jellyfin no tiene sinopsis.'));
  $('card-facts').replaceChildren();      // las filas cambian de una ficha a otra
  facts($('card-facts'), [x.kind === 'series' && x.ep && [T('Último añadido'), x.ep], x.when && [T('Añadida'), cap(ago(x.when))], x.score && [T('Nota'), T`${num(x.score, 1)} de 10`], [T('Vista|cine'), x.seen ? T('Sí') : T('No')]].filter(Boolean));
}
function buildCinema() {
  $('cine-act').addEventListener('click', e => { const a = e.target.dataset.act; if (a === 'youtube') $('yt-open').click(); else if (a === 'ajustes') askSettings('cine'); else { if (a === 'conectar') cineSay(T('Pidiendo un código a Jellyfin…')); send({ type: 'cine', v: a }); } });
  $('cine-web').addEventListener('click', () => send({ type: 'cine', v: 'web' }));
  $('cine-out').addEventListener('click', () => { send({ type: 'cine', v: 'salir' }); });
  $('cine-link-web').addEventListener('click', () => send({ type: 'cine', v: 'codigo' }));
  $('cine-link-go').addEventListener('click', () => {
    const i = form.elements.jellyfinUrl; if (!i.value.trim() || !i.reportValidity()) { put($('cine-link-note'), T('Escribe antes la dirección.')); i.focus(); return; }
    cineAsked = true; put($('cine-link-note'), T('Pidiendo un código a Jellyfin…')); settingsNow({ jellyfinUrl: i.value.trim() }, 'cine'); send({ type: 'cine', v: 'conectar' });
  });
}
