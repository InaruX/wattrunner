'use strict';
/* Apagar y reiniciar, siempre con confirmación: en el fondo es fácil pulsar sin querer. */
const OFF = { apagar: [T('Apagar'), T('¿Apagar el PC?'), T('Apagando…')], reiniciar: [T('Reiniciar'), T('¿Reiniciar el PC?'), T('Reiniciando…')] };
let offWhat = null, offLate = 0;
function powerMessage(m) { clearTimeout(offLate); put($('off-text'), m.text); $('off-yes').hidden = true; put($('off-no'), T('Cerrar')); }
function askOff(what) {
  offWhat = what; put($('h-off'), OFF[what][1]); put($('off-yes'), OFF[what][0]); put($('off-no'), T('Cancelar'));
  put($('off-text'), T('Guarda antes lo que tengas abierto.')); $('off-yes').hidden = false; $('off').showModal(); $('off-no').focus();
  clearTimeout(offLate); offLate = setTimeout(() => $('off').close(), 15000);       // olvidada en el fondo, se quita sola
}
function buildOff() {
  for (const k of ['apagar', 'reiniciar']) {
    const b = $('do-' + k); b.addEventListener('click', () => { Tip.hide(); askOff(k); });
    b.addEventListener('pointermove', e => Tip.show(e.clientX, e.clientY, k === 'apagar' ? T('Apagar el PC') : T('Reiniciar el PC'), [])); b.addEventListener('pointerleave', () => Tip.hide());
  }
  $('off-no').addEventListener('click', () => $('off').close());
  $('off').addEventListener('close', () => { clearTimeout(offLate); offWhat = null; });
  $('off-yes').addEventListener('click', () => {
    if (!offWhat) return; const what = offWhat; offWhat = null; send({ type: 'equipo', v: what });
    put($('off-text'), OFF[what][2]); $('off-yes').hidden = true; put($('off-no'), T('Cerrar')); clearTimeout(offLate); offLate = setTimeout(() => $('off').close(), 20000);
  });
}
