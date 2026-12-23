'use strict';
/* Fallos de esta página: se apuntan en errores.log, cada uno una sola vez, y no dejan sin dibujar lo demás. Va antes que el resto. */
const faultsSeen = new Set();
function fault(where, e) {
  const text = `${where}: ${e && e.stack ? (String(e.stack).includes(e.message) ? '' : e.message + '\n') + e.stack : e}`.slice(0, 900);
  if (faultsSeen.has(text) || faultsSeen.size >= 20) return; faultsSeen.add(text); console.error(text);
  const to = window.wrHost || (window.chrome && chrome.webview); if (to) to.postMessage({ type: 'fallo', v: text });
}
const safe = (where, f) => { try { return f(); } catch (e) { fault(where, e); } };
addEventListener('error', e => { if (e.message && !e.message.startsWith('ResizeObserver')) fault('Página', e.error || `${e.message} (${e.filename}:${e.lineno})`); });
addEventListener('unhandledrejection', e => fault('Página', e.reason));
