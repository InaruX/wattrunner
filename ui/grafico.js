'use strict';
/* Gráfico de historial: líneas de 2 px, una sola escala y cursor que lee todas las series a la vez. */
const makeChart = id => {
  const cv = document.getElementById(id), g = cv.getContext('2d'), css = getComputedStyle(document.documentElement);
  const tok = n => css.getPropertyValue(n).trim();
  let opt = null, hover = null, W = 0, H = 0, dpr = 1;

  function fit() {
    const r = cv.parentElement.getBoundingClientRect(); dpr = devicePixelRatio || 1;
    W = r.width; H = r.height; cv.width = Math.round(W * dpr); cv.height = Math.round(H * dpr); draw();
  }
  function step(max) {
    const raw = max / 4, p = 10 ** Math.floor(Math.log10(raw));
    return [1, 2, 2.5, 5, 10].map(m => m * p).find(s => s >= raw && (s >= 1 && s % 1 === 0)) || Math.max(1, Math.ceil(raw));
  }
  const ago = s => s < 60 ? T`hace ${s} s` : s % 60 ? T`hace ${Math.floor(s / 60)} min ${s % 60} s` : T`hace ${s / 60} min`;

  function draw() {
    if (!opt || !W) return;
    const { data, series, span, min = 0, unit } = opt, rem = parseFloat(css.fontSize), fs = rem * .75;
    g.setTransform(dpr, 0, 0, dpr, 0, 0); g.clearRect(0, 0, W, H);
    g.font = `${fs}px Bahnschrift,"Segoe UI",sans-serif`;
    const from = Math.max(0, data.length - span), view = data.slice(from);
    let max = opt.max || 0;
    if (!opt.max) { for (const d of view) for (const s of series) if (d[s.k] > max) max = d[s.k]; max = Math.max(opt.floor || 10, max * 1.12); }
    const st = step(max - min), top = opt.max || min + Math.ceil((max - min) / st) * st;
    const L = g.measureText(top + ' ' + unit).width + 10, R = 7, U = fs * .7, B = fs * 1.9, pw = W - L - R, ph = H - U - B;
    const X = i => L + pw * (i + span - view.length) / (span - 1), Y = v => U + ph * (1 - (v - min) / (top - min));
    opt.geo = { L, pw, view };

    g.lineWidth = 1; g.textBaseline = 'middle'; g.textAlign = 'right';
    for (let v = min; v <= top + .001; v += st) {
      const y = Math.round(Y(v)) + .5;
      g.strokeStyle = v === min ? tok('--line') : tok('--hair'); g.beginPath(); g.moveTo(L, y); g.lineTo(W - R, y); g.stroke();
      g.fillStyle = tok('--tx3'); g.fillText(v + ' ' + unit, L - 8, y);
    }
    g.textBaseline = 'alphabetic'; g.fillStyle = tok('--tx3');
    [[0, 'left', span >= 3600 ? T('hace 1 h') : T`hace ${span / 60} min`], [.5, 'center', span >= 120 ? T`hace ${num(span / 120, span % 120 ? 1 : 0)} min` : ''], [1, 'right', T('ahora')]]
      .forEach(([f, a, t]) => { g.textAlign = a; g.fillText(t, L + pw * f, H - 3); });

    g.lineJoin = g.lineCap = 'round';
    const skip = Math.max(1, Math.floor(view.length / (pw * 1.5)));
    for (const s of series) {
      const c = tok(s.c); let pen = false, first = null, end = null;
      g.beginPath();
      for (let i = 0; i < view.length; i += (i + skip >= view.length && i < view.length - 1) ? view.length - 1 - i : skip) {
        const v = view[i][s.k]; if (v == null) { pen = false; continue; }
        const x = X(i), y = Y(Math.min(top, Math.max(min, v)));
        pen ? g.lineTo(x, y) : g.moveTo(x, y); pen = true; first ??= x; end = [x, y];
      }
      if (!end) continue;
      g.strokeStyle = c; g.lineWidth = 2; g.setLineDash(s.dash ? [5, 6] : []); g.stroke(); g.setLineDash([]);
      if (s.fill) { g.lineTo(end[0], U + ph); g.lineTo(first, U + ph); g.closePath(); g.globalAlpha = .1; g.fillStyle = c; g.fill(); g.globalAlpha = 1; }
      dot(end[0], end[1], c);
    }
    if (hover != null && view.length) {
      const i = Math.max(0, Math.min(view.length - 1, Math.round((hover.x - L) / pw * (span - 1)) - span + view.length)), x = Math.round(X(i)) + .5;
      g.strokeStyle = tok('--tx3'); g.lineWidth = 1; g.beginPath(); g.moveTo(x, U); g.lineTo(x, U + ph); g.stroke();
      const rows = [];
      for (const s of series) { const v = view[i][s.k]; if (v == null) continue; dot(X(i), Y(Math.min(top, Math.max(min, v))), tok(s.c)); rows.push({ c: `var(${s.c})`, v: opt.format(v), t: s.t }); }
      const back = view.length - 1 - i;
      Tip.show(hover.cx, hover.cy, back ? ago(back) : T('Ahora'), rows);
    }
  }
  function dot(x, y, c) { g.beginPath(); g.arc(x, y, 6, 0, 7); g.fillStyle = tok('--solid'); g.fill(); g.beginPath(); g.arc(x, y, 4, 0, 7); g.fillStyle = c; g.fill(); }

  cv.addEventListener('pointermove', e => { hover = { x: e.offsetX, cx: e.clientX, cy: e.clientY }; draw(); });
  cv.addEventListener('pointerleave', () => { hover = null; Tip.hide(); draw(); });
  new ResizeObserver(fit).observe(cv.parentElement);
  return { set(o) { opt = o; draw(); } };
};
const Chart = makeChart('chart');
