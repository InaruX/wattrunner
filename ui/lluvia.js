'use strict';
/* Lluvia de caracteres. Su color y velocidad dependen de los vatios:
   violeta y lenta en reposo, magenta al trabajar, roja y rápida a plena carga.
   Dibuja a 15 fotogramas por segundo a propósito: un medidor de consumo no debe gastar. */
const Rain = (() => {
  const cv = document.getElementById('rain'), g = cv.getContext('2d', { alpha: false });
  const GLYPHS = 'アイウエオカキクケコサシスセソタチツテトナニヌネノハヒフヘホマミムメモヤユヨラリルレロワン0123456789ABCDEF電力熱速冷';
  const BASE = [[124, 84, 255], [240, 40, 140], [255, 66, 58]];
  let STOPS = BASE, INK = '#07060b';
  const LEVEL = [0, .5, .95, 1.5], FRAME = 1000 / 15;
  const calm = matchMedia('(prefers-reduced-motion:reduce)');
  let cols = [], size = 16, w = 0, h = 0, level = 2, heat = 0, target = 0, last = 0, timer = 0, odd = false;
  const each = new Set();

  function resize() {
    w = cv.width = innerWidth; h = cv.height = innerHeight;
    size = Math.max(14, Math.round(parseFloat(getComputedStyle(document.documentElement).fontSize)));
    g.fillStyle = INK; g.fillRect(0, 0, w, h);
    const n = Math.ceil(w / size);
    cols = Array.from({ length: n }, (_, i) => cols[i] || { y: Math.random() * (h / size + 20) - 20, v: .35 + Math.random() * .75, on: Math.random() });
    if (calm.matches) still();
  }
  function tint(t, a) {
    const p = Math.min(.999, Math.max(0, t)) * 2, i = Math.floor(p), f = p - i, A = STOPS[i], B = STOPS[i + 1];
    return `rgba(${A.map((v, k) => Math.round(v + (B[k] - v) * f)).join()},${a})`;
  }
  const glyph = () => GLYPHS[Math.random() * GLYPHS.length | 0];
  function font() { g.font = `${size - 2}px "Yu Gothic UI","MS Gothic",monospace`; g.textBaseline = 'top'; }

  function draw() {
    // Se atenúa un fotograma sí y otro no: estelas largas sin dejar restos grises.
    if (odd = !odd) { g.globalAlpha = .1; g.fillStyle = INK; g.fillRect(0, 0, w, h); g.globalAlpha = 1; }
    if (!level) return;
    font();
    const speed = .8 + heat * 1.4, share = LEVEL[level] * (.75 + heat * .25), body = tint(heat + .08, 1), head = tint(heat * .6 + .3, 1);
    for (let i = 0; i < cols.length; i++) {
      const c = cols[i];
      if (c.on > share) continue;
      const before = Math.floor(c.y); c.y += c.v * speed; const now = Math.floor(c.y);
      if (now === before) continue;
      if (before >= 0) { g.fillStyle = body; g.fillText(glyph(), i * size, before * size); }
      if (now >= 0) { g.fillStyle = INK; g.fillRect(i * size, now * size, size, size); g.fillStyle = head; g.globalAlpha = .95; g.fillText(glyph(), i * size, now * size); g.globalAlpha = 1; }
      if (now * size > h && Math.random() > .93) { c.y = Math.random() * -25; c.v = .35 + Math.random() * .75; c.on = Math.random(); }
    }
  }
  // Con "reducir movimiento" activado en Windows: un único dibujo fijo.
  function still() {
    g.fillStyle = INK; g.fillRect(0, 0, w, h); if (!level) return; font();
    cols.forEach((c, i) => { if (c.on > LEVEL[level] * .5) return; const n = 6 + c.v * 14, y0 = c.on * 90 % (h / size); for (let k = 0; k < n; k++) { g.fillStyle = tint(heat, k / n * .7); g.fillText(glyph(), i * size, (y0 + k) * size); } });
  }
  function loop() {
    timer = 0;
    if (document.hidden) return;
    const t = performance.now(), dt = Math.min(.2, (t - last) / 1000); last = t;
    heat += (target - heat) * .04;
    if (!calm.matches) { draw(); each.forEach(f => f(dt)); }
    timer = setTimeout(() => requestAnimationFrame(loop), FRAME);
  }
  addEventListener('resize', resize);
  document.addEventListener('visibilitychange', () => { if (!document.hidden && !timer) { last = performance.now(); loop(); } });
  resize(); last = performance.now(); loop();
  return { set level(v) { level = v; if (calm.matches) still(); }, set heat(v) { target = Math.max(0, Math.min(1, v)); }, look(stops, ink) { STOPS = stops || BASE; INK = ink || '#07060b'; g.fillStyle = INK; g.fillRect(0, 0, w, h); if (calm.matches) still(); }, onFrame: f => each.add(f) };
})();
