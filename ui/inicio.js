'use strict';
/* La primera vez que se abre: cinco pantallas para dejarlo a gusto, con un ejemplo al lado de cómo va quedando. Se puede repetir desde Ajustes, Acerca de */
let startAt = 0, draft = null;
const startPages = () => [...$('start').querySelectorAll('.startpage')];
function startGuide(from) {
  if (wallpaper || solo || !cfg || $('start').open) return;
  const laptop = !!info.laptop, fresh = !!info.first; draft = { ...cfg, ...(fresh && laptop && cfg.boardWatts === 20 ? { boardWatts: 7 } : {}), ...(fresh && laptop && cfg.psuWatts === 650 ? { psuWatts: 100, psuTier: 'gold' } : {}), ...(from ? from.draft : {}) }; startAt = from ? from.at : 0;
  for (const i of $('start').querySelectorAll('[data-s]')) { const [k, v] = i.dataset.s.split(':'); if (v) i.checked = draft[k].includes(v); else if (i.type === 'checkbox') i.checked = draft[k]; else i.value = draft[k]; }
  const own = !['fijo', 'pvpc'].includes(draft.priceMode); for (const i of $('start').querySelectorAll('[name=startPrice]')) i.checked = i.value === (own ? 'otra' : draft.priceMode);
  $('start-spain').hidden = !(LANG === 'es' || (navigator.languages || []).some(l => /-ES$/i.test(l)) || draft.priceMode === 'pvpc');
  put($('start-psu'), laptop ? T('Los vatios de tu cargador. Vienen escritos en él, con una W detrás.') : T('La potencia viene escrita en la fuente, en su caja o en la factura del PC. Si no la sabes, déjalo así: el cálculo cambia muy poco.')); put($('start-psu-name'), laptop ? T('Potencia del cargador (W)') : T('Potencia de la fuente (W)')); $('start-tier').hidden = laptop;
  put($('start-measured'), T('Tu fuente dice ella sola lo que gasta el PC, así que esto solo es de reserva.')); $('start-measured').hidden = !(tick && tick.power.psuReal);
  themePicker($('start-themes'), 'startTheme', draft, v => { Object.assign(draft, v); themeShow(draft); }); startShow(startAt); startRead(); $('start').showModal(); $('start-next').focus();
}
function startShow(n) {
  const l = startPages(); startAt = Math.max(0, Math.min(l.length - 1, n)); l.forEach((p, i) => { p.hidden = i !== startAt; }); put($('start-step'), T`${startAt + 1} de ${l.length}`);
  $('start-back').hidden = !startAt; put($('start-next'), startAt === l.length - 1 ? T('Empezar') : T('Siguiente'));
}
/* Pasa lo escrito al borrador y al ejemplo */
function startRead() {
  for (const i of $('start').querySelectorAll('[data-s]')) {
    const [k, v] = i.dataset.s.split(':');
    if (v) draft[k] = i.checked ? [...new Set([...draft[k], v])] : draft[k].filter(x => x !== v); else if (i.type === 'checkbox') draft[k] = i.checked; else if (i.type === 'number') { if (i.value !== '' && i.checkValidity()) draft[k] = +i.value; } else draft[k] = i.value.trim();
  }
  const p = $('start').querySelector('[name=startPrice]:checked').value; if (p !== 'otra') draft.priceMode = p; else if (['fijo', 'pvpc'].includes(draft.priceMode)) draft.priceMode = 'tramos'; $('start-fixed').hidden = p !== 'fijo'; for (const i of $('start-fixed').querySelectorAll('input')) i.disabled = p !== 'fijo';
  const m = $('mini'), on = (k, v) => { m.querySelector(`[data-m=${k}]`).hidden = !v; }; on('juegos', draft.tabs.includes('juegos')); on('red', draft.tabs.includes('red')); on('media', draft.media); on('chats', draft.chats.some(c => c !== 'yt')); on('wx', draft.city); on('off', draft.powerButtons);
}
function startEnd(save) {
  if (!draft) return; const lang = draft.lang; if (save) startRead(); const c = save ? draft : { ...cfg, lang }; draft = null; if (info) info.first = false; cfg = c; $('start').close(); applyConfig(); send({ type: 'config', config: cfg }); try { delete sessionStorage.wrStart; } catch (e) { /* nada que borrar */ }
}
/* Con el idioma se vuelve a abrir la página: se sigue por donde iba */
function startAgain() { try { const s = sessionStorage.wrStart; if (!s) return false; delete sessionStorage.wrStart; startGuide(JSON.parse(s)); return $('start').open; } catch (e) { return false; } }
function buildStart() {
  const d = $('start'); d.addEventListener('input', e => { if (e.target.closest('#start-themes') || !draft) return; startRead(); if (e.target.dataset.s === 'lang') { try { sessionStorage.wrStart = JSON.stringify({ at: startAt, draft }); } catch (x) { /* empezaría otra vez */ } send({ type: 'config', config: { ...cfg, lang: draft.lang } }); } });
  $('start-form').addEventListener('submit', e => { e.preventDefault(); if (startAt < startPages().length - 1) startShow(startAt + 1); else startEnd(true); });
  $('start-back').addEventListener('click', () => { startShow(startAt - 1); $('start-next').focus(); }); $('start-skip').addEventListener('click', () => startEnd(false)); d.addEventListener('cancel', e => { e.preventDefault(); startEnd(false); });
  $('start-again').hidden = solo; $('start-again').addEventListener('click', () => { dlg.close(''); startGuide(); });
}
