'use strict';
/* Puente entre el fondo y el motor de Wattrunner, que corre en segundo plano en este mismo PC.
   WR (puerto y clave) lo escribe el propio programa en clave.js al instalar el fondo (Ajustes, Fondo de pantalla). */
document.documentElement.classList.add('wallpaper');
(() => {
  const base = `http://127.0.0.1:${WR.port}`, subs = [];
  let es = null, last = 0, retry = 0;
  const emit = data => { for (const f of subs) f({ data }); };
  /* Wallpaper Engine no pasa la rueda: se avisa al motor cuando el ratón está sobre una lista y él la reenvía. */
  let list = null, told = 0, goal = 0, moved = 0;
  const ask = v => { told = v ? Date.now() : 0; fetch(`${base}/orden?que=rueda&v=${v}&k=${WR.key}`, { method: 'POST' }).catch(() => {}); };
  function scrollable(n) {
    for (; n && n !== document.body; n = n.parentElement) if (n.scrollHeight > n.clientHeight + 1 && /auto|scroll/.test(getComputedStyle(n).overflowY)) return n;
    return null;
  }
  function wheel(d) {
    if (!list || !list.isConnected) return;
    const from = Date.now() - moved < 400 ? goal : list.scrollTop;
    goal = Math.max(0, Math.min(list.scrollHeight - list.clientHeight, from - d)); moved = Date.now();
    list.scrollTo({ top: goal, behavior: 'smooth' });
  }
  document.addEventListener('pointermove', e => {
    const n = scrollable(e.target); if (n !== list) moved = 0; list = n;
    if (n ? Date.now() - told > 1000 : told) ask(n ? '1' : '');
  });
  document.documentElement.addEventListener('pointerleave', () => { list = null; if (told) ask(''); });
  setInterval(() => { if (list && !document.hidden && Date.now() - told > 3500) ask('1'); }, 4000);
  function connect() {
    clearTimeout(retry); if (es) es.close();
    last = Date.now(); es = new EventSource(`${base}/datos?k=${WR.key}`);
    es.onmessage = e => { last = Date.now(); const m = JSON.parse(e.data); if (m.type === 'wheel') wheel(m.d); else emit(m); };
    es.onerror = () => { es.close(); emit({ type: 'offline' }); retry = setTimeout(connect, 3000); };
  }
  // Tras una pausa o suspensión la conexión puede quedarse muda: se rehace y recupera el historial.
  setInterval(() => { if (!document.hidden && es && es.readyState === 1 && Date.now() - last > 12000) connect(); }, 4000);
  window.wrHost = {
    addEventListener: (_, f) => subs.push(f),
    postMessage(m) {
      if (m.type === 'ready') connect();
      else if (['ajustes', 'elevate', 'casa', 'luz', 'servidor', 'web', 'red', 'abrir', 'juegos', 'musica', 'volumen', 'cine', 'equipo', 'chat', 'ahorro', 'fallo', 'consumo', 'panel', 'noticia'].includes(m.type)) fetch(`${base}/orden?que=${m.type}&v=${encodeURIComponent(m.v ?? '')}&k=${WR.key}`, { method: 'POST' }).catch(() => {});
    }
  };
})();

/* Opciones que aparecen en el panel de Wallpaper Engine */
window.wallpaperPropertyListener = {
  applyUserProperties(p) {
    try { sessionStorage.wr = JSON.stringify({ ...JSON.parse(sessionStorage.wr || '{}'), ...p }); } catch (e) { /* sin memoria, se queda con lo que mande Wallpaper Engine */ }
    const css = document.documentElement.style;
    if (p.abajo) css.setProperty('--abajo', p.abajo.value + 'px');
    if (p.arriba) css.setProperty('--arriba', p.arriba.value + 'px');
    if (p.izquierda) css.setProperty('--izq', p.izquierda.value + 'px');
    if (p.tamano) css.fontSize = p.tamano.value === 100 ? '' : `calc(clamp(14px, .35vw + 10.4px, 20px) * ${p.tamano.value / 100})`;
    if (p.lluvia) { window.wrRain = p.lluvia.value === 'app' ? undefined : Number(p.lluvia.value); rainLevel(); }
    if (p.vista) setView(p.vista.value);
    if (p.tamano) dispatchEvent(new Event('resize'));
  }
};
/* Al cambiar de idioma la página se vuelve a abrir, y Wallpaper Engine puede no repetir sus opciones */
addEventListener('load', () => { try { if (sessionStorage.wr) wallpaperPropertyListener.applyUserProperties(JSON.parse(sessionStorage.wr)); } catch (e) { fault('Opciones del fondo', e); } });
