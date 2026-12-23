'use strict';
/* El tiempo: una pastilla junto a la hora y, al pulsarla, la previsión. Horas y días en el huso de la ciudad */
let wx = null, wxOpen = false;
const WX_TEXT = { 0: T('Despejado'), 1: T('Casi despejado'), 2: T('Nubes y claros'), 3: T('Nublado'), 45: T('Niebla'), 48: T('Niebla helada'), 51: T('Llovizna débil'), 53: T('Llovizna'), 55: T('Llovizna fuerte'), 56: T('Llovizna helada'), 57: T('Llovizna helada'), 61: T('Lluvia débil'), 63: T('Lluvia'), 65: T('Lluvia fuerte'), 66: T('Lluvia helada'), 67: T('Lluvia helada'), 71: T('Nieve débil'), 73: T('Nieve'), 75: T('Nieve fuerte'), 77: T('Nieve granulada'), 80: T('Chubascos débiles'), 81: T('Chubascos'), 82: T('Chubascos fuertes'), 85: T('Chubascos de nieve'), 86: T('Chubascos de nieve'), 95: T('Tormenta'), 96: T('Tormenta con granizo'), 99: T('Tormenta con granizo') };
const WX_CLOUD = 'M7 18.500a4 4 0 0 1-.3-8 5.300 5.300 0 0 1 10.200-.9 4.500 4.500 0 0 1 .1 8.900z', WX_HIGH = 'M7 14.500a4 4 0 0 1-.3-8 5.300 5.300 0 0 1 10.200-.9 4.500 4.500 0 0 1 .1 8.900z';
const WX_ART = {
  sun: [['s', 'M12 8a4 4 0 1 0 0 8 4 4 0 0 0 0-8zM12 2.500v2M12 19.500v2M2.500 12h2M19.500 12h2M5.300 5.300l1.400 1.400M17.300 17.300l1.400 1.400M5.300 18.700l1.400-1.400M17.300 6.700l1.400-1.400']],
  moon: [['m', 'M19.500 14.500A8 8 0 0 1 9.500 4.500a8 8 0 1 0 10 10z']],
  part: [['s', 'M15.500 7.200a3.300 3.300 0 1 1 4.200 4.300M16.500 1.800v1.300M22.300 7.500H21M20.900 3.200l-1 1M12.200 3.200l.9.9'], ['c', 'M6 20a3.600 3.600 0 0 1-.2-7.200 4.800 4.800 0 0 1 9.200-.8 4 4 0 0 1 .1 8z']],
  partn: [['m', 'M21.500 9.300A5 5 0 0 1 15.300 2.800a5 5 0 0 0-2.300 4'], ['c', 'M6 20a3.600 3.600 0 0 1-.2-7.200 4.800 4.800 0 0 1 9.200-.8 4 4 0 0 1 .1 8z']],
  cloud: [['c', WX_CLOUD]], fog: [['c', 'M4 8h16M6.500 12h13M4 16h11M17.500 16H20']],
  rain: [['c', WX_HIGH], ['r', 'M8 17.500l-1 3M12.500 17.500l-1 3M17 17.500l-1 3']],
  snow: [['c', WX_HIGH], ['w', 'M8 18v.1M12 20.500v.1M16 18v.1']], storm: [['c', WX_HIGH], ['s', 'M12.800 14.500l-2.300 3.500h3l-2 3.500']]
};
const wxKind = (c, day) => c <= 1 ? day ? 'sun' : 'moon' : c === 2 ? day ? 'part' : 'partn' : c === 3 ? 'cloud' : c <= 48 ? 'fog' : c >= 95 ? 'storm' : (c >= 71 && c <= 77) || c === 85 || c === 86 ? 'snow' : 'rain';
function wxIcon(c, day) {
  const s = document.createElementNS('http://www.w3.org/2000/svg', 'svg'); s.setAttribute('viewBox', '0 0 24 24'); s.setAttribute('class', 'wxi'); s.setAttribute('role', 'img'); s.setAttribute('aria-label', WX_TEXT[c] || T('Sin dato'));
  for (const [k, d] of WX_ART[wxKind(c, day)]) { const p = document.createElementNS(s.namespaceURI, 'path'); p.setAttribute('d', d); p.setAttribute('class', k); s.append(p); }
  return s;
}
const wxDeg = v => v == null ? '–' : num(Math.round(v) || 0) + '°';
const wxHour = t => +new Date(t * 1000).toLocaleTimeString('es-ES', { hour: '2-digit', hourCycle: 'h23', timeZone: wx.data.zone });
/* Horas que quedan, contando la de ahora */
const wxNext = n => wx.data.hours.filter(h => h[0] + 3600 > Date.now() / 1000).slice(0, n);
function wxRain() {
  const wet = c => c >= 51, now = wx.data.code, l = wxNext(12), snow = c => wxKind(c, 1) === 'snow';
  if (wet(now)) { const dry = l.slice(1).find(h => h[2] < 40); return dry ? T`Ahora: ${WX_TEXT[now].toLowerCase()}. Puede parar sobre las ${hourAt(wxHour(dry[0]))}` : T`Ahora: ${WX_TEXT[now].toLowerCase()}. Sigue así las próximas horas`; }
  const h = l.find(x => x[2] >= 40); return h ? (snow(h[3]) ? T`Puede nevar sobre las ${hourAt(wxHour(h[0]))} (${num(h[2])} %)` : T`Puede llover sobre las ${hourAt(wxHour(h[0]))} (${num(h[2])} %)`) : T('No se espera lluvia en las próximas 12 horas');
}
function wxMessage(m) { wx = m; wxDraw(); restDraw(); }
function wxDraw() {
  const b = $('wx-btn'), d = wx && wx.data, city = wx && wx.city, old = d && Date.now() / 1000 - d.at > 7200;
  b.replaceChildren(...(d && !old ? [wxIcon(d.code, d.day), el('span', '', wxDeg(d.t))] : [el('span', '', city ? T('Tiempo –') : T('El tiempo'))]));
  b.setAttribute('aria-label', d && !old ? T`${WX_TEXT[d.code] || ''}, ${wxDeg(d.t)}. Ver la previsión` : T('Ver el tiempo'));
  if (!wxOpen) return;
  $('wx-body').hidden = !d; $('wx-none').hidden = !!d; $('wx-settings').hidden = !!city && wx.error !== 'ciudad';
  put($('h-wx'), wx && wx.place || city || T('El tiempo'));
  if (!d) { put($('wx-msg'), !city ? T('Escribe tu ciudad en Ajustes para ver el tiempo.') : wx.error === 'ciudad' ? T`No encuentro «${city}». Revisa cómo está escrita en Ajustes.` : wx.error ? T('No se ha podido leer el tiempo. Se vuelve a intentar solo.') : T('Leyendo el tiempo…')); return; }
  $('wx-icon').replaceChildren(wxIcon(d.code, d.day)); put($('wx-t'), num(Math.round(d.t) || 0)); put($('wx-text'), WX_TEXT[d.code] || '');
  put($('wx-more'), T`Sensación de ${wxDeg(d.feels)}, humedad del ${num(d.hum)} %, viento a ${num(d.wind)} km/h`);
  put($('wx-rain'), old ? T`Sin datos nuevos desde las ${timeTx(new Date(d.at * 1000))}` : wxRain());
  $('wx-hours').replaceChildren(...wxNext(16).filter((_, i) => i % 2 === 0).map(([t, v, p, c, day], i) => { const li = el('li'); li.append(el('span', '', i ? hourAt(wxHour(t)) : T('Ahora')), wxIcon(i ? c : d.code, i ? day : d.day), el('b', '', wxDeg(i ? v : d.t)), el('em', p >= 10 ? 'wet' : '', num(p || 0) + ' %')); return li; }));
  const date = t => new Date(t * 1000).toLocaleDateString('en-CA', { timeZone: d.zone }), today = date(Date.now() / 1000), days = d.days.filter(x => date(x[0]) >= today);
  const lo = Math.min(...days.map(x => x[3])), hi = Math.max(...days.map(x => x[2])), span = Math.max(1, hi - lo);
  $('wx-days').replaceChildren(...days.map(([t, c, max, min, p]) => {
    const li = el('li'), bar = el('div', 'bar'), i = el('i'); i.style.left = (min - lo) / span * 100 + '%'; i.style.width = Math.max(4, (max - min) / span * 100) + '%'; bar.append(i);
    li.append(el('span', '', date(t) === today ? T('Hoy') : cap(dateTx(new Date(t * 1000), { weekday: 'long', timeZone: d.zone }))), wxIcon(c, 1), el('em', p >= 10 ? 'wet' : '', num(p || 0) + ' %'), el('b', 'min', wxDeg(min)), bar, el('b', '', wxDeg(max))); return li;
  }));
}
function wxShow(on) {
  wxOpen = on; $('wx').hidden = !on; $('wx-btn').setAttribute('aria-expanded', on);
  if (on) { wxDraw(); const r = $('wx-btn').getBoundingClientRect(), w = $('wx').offsetWidth; $('wx').style.left = Math.max(8, Math.min(innerWidth - w - 8, r.left + r.width / 2 - w / 2)) + 'px'; }
  chatPlace();      // si hay una ventana de chat o de vídeo debajo, se aparta
}
/* Las ventanas de chat y vídeo se dibujan encima del fondo y la taparían */
const wxOver = r => { if (!wxOpen) return false; const a = $('wx').getBoundingClientRect(); return a.left < r.right && a.right > r.left && a.top < r.bottom && a.bottom > r.top; };
function buildWeather() {
  $('wx-btn').addEventListener('click', () => wxShow(!wxOpen)); $('wx-close').addEventListener('click', () => { wxShow(false); $('wx-btn').focus(); });
  $('wx-settings').addEventListener('click', () => { wxShow(false); askSettings('tiempo'); });
  document.addEventListener('pointerdown', e => { if (wxOpen && !e.target.closest('#wx,#wx-btn')) wxShow(false); });
  document.addEventListener('keydown', e => { if (e.key === 'Escape' && wxOpen) wxShow(false); });
  addEventListener('resize', () => { if (wxOpen) wxShow(true); }); wxDraw(); setInterval(() => { if (!document.hidden) wxDraw(); }, 60000);
}
