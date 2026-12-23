'use strict';
/* Batería de los mandos, en la barra de arriba. Windows solo da cuatro niveles. */
const PAD = { 3: [T('Llena'), 3], 2: [T('Media|batería'), 2], 1: [T('Baja'), 1], 0: [T('Casi vacía'), 0], cable: [T('Por cable'), -1], espera: [T('Leyendo…'), -1], nada: [T('Sin dato'), -1] };   // dibujo propio
function padMessage(m) {
  const box = $('pads'); box.hidden = !m.pads.length;
  box.replaceChildren(...m.pads.map(p => {
    const [text, bars] = PAD[p.s] || PAD.nada, li = el('li', bars === 0 || bars === 1 ? 'low' : ''), name = m.pads.length > 1 ? T`Mando ${p.n}` : T('Mando');
    li.innerHTML = '<svg viewBox="0 0 24 24" aria-hidden="true"><path fill-rule="evenodd" d="M7.500 6h9c2.600 0 3.900 1.900 4.600 5l1 4.800c.5 2.500-2.600 3.500-4 1.500L16.400 15H7.600l-1.700 2.300c-1.400 2-4.500 1-4-1.500l1-4.800C3.600 7.900 4.900 6 7.500 6zM7.200 8.300v1.500H5.700v1.400h1.500v1.500h1.400v-1.500h1.500V9.800H8.600V8.300zM16.300 8.600a1.100 1.100 0 1 0 0 2.200 1.100 1.100 0 0 0 0-2.200zM14.600 10.800a1.100 1.100 0 1 0 0 2.200 1.100 1.100 0 0 0 0-2.200z"/></svg>';
    if (m.pads.length > 1) li.append(el('span', 'n', p.n));
    if (bars >= 0) { const c = el('span', 'cell'); c.setAttribute('aria-hidden', 'true'); for (let i = 1; i <= 3; i++) c.append(el('i', i <= bars ? 'on' : '')); li.append(c); }
    li.append(el('span', 'sr', T`${name}, batería:`), el('span', '', text));
    return li;
  }));
}
/* Ratón, teclado y cascos sin cable, con su porcentaje */
let gearNow = [];
const GEAR = { raton: [T('Ratón'), 'M12 2.500c-3.600 0-6 2.600-6 6.300v6.400c0 3.700 2.400 6.300 6 6.300s6-2.600 6-6.300V8.800c0-3.700-2.400-6.300-6-6.300zm-.9 3h1.800v4.500h-1.800z'], teclado: [T('Teclado'), 'M2.500 6.500h19v11h-19zm2.500 2.200v1.700h1.700V8.700zm3.700 0v1.700h1.700V8.700zm3.700 0v1.700h1.700V8.700zm3.700 0v1.700h1.700V8.700zM7.500 13.300v1.700h9v-1.700z'],
  cascos: [T('Cascos'), 'M12 3.500c-4.900 0-8.500 3.700-8.500 8.500v6.500h4.700v-6.300H5.700V12c0-3.500 2.700-6.200 6.300-6.200s6.300 2.700 6.300 6.200v.2h-2.500v6.300h4.700V12c0-4.800-3.600-8.500-8.500-8.500z'], otro: [T('Aparato'), 'M3 8h15v2.500h2.500v3H18V16H3zm2.200 2.200v3.600h7v-3.600z'] };   // dibujos propios
function gearMessage(m) {
  gearNow = m.items; const box = $('gear'); box.hidden = !m.items.length;
  box.replaceChildren(...m.items.map(g => {
    const [kind, d] = GEAR[g.kind] || GEAR.otro, li = el('li', g.pct <= 15 && !g.charging ? 'low' : ''), t = `${g.name}: ${num(g.pct)} %${g.charging ? ', ' + T('cargando') : ''}`;
    li.innerHTML = `<svg viewBox="0 0 24 24" aria-hidden="true"><path fill-rule="evenodd" d="${d}"/></svg>`; li.title = t; li.append(el('span', 'sr', T`${kind}, batería:`), el('span', '', num(g.pct) + ' %' + (g.charging ? ' +' : ''))); return li;
  }));
}
