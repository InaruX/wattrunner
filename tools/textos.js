/* Comprueba las traducciones:  node --expose-internals tools/textos.js [--faltan]
   Busca los textos en español de ui\*.js, ui\index.html, fondo\project.json y src\*.cs. Falla si alguno no está en ui\en.js, si en la pantalla
   se usa sin T, si los huecos {0} no coinciden o si en.js trae alguno que ya no se usa. */
const fs = require('fs'), path = require('path'), ac = require('internal/deps/acorn/acorn/dist/acorn');
const root = path.join(__dirname, '..'), read = f => fs.readFileSync(path.join(root, f), 'utf8');
const enFile = path.join(root, 'ui/en.js'), EN = fs.existsSync(enFile) ? JSON.parse(read('ui/en.js').match(/\{[\s\S]*\}/)[0]) : {};
const used = new Set(), missing = new Map(), bare = [];
const need = (k, where) => { used.add(k); if (!(k in EN) && !missing.has(k)) missing.set(k, where); };
/* Iguales en los dos idiomas, o que no se ven */
const SAME = new Set([' today', ' later', ' none', 'lay ', 'WhatsApp', 'Telegram', 'Claude', 'YouTube', 'Internet', 'Router', 'Speedtest', 'Cloudflare', 'Bronze', 'Silver', 'Gold', 'Platinum', 'Titanium', 'ResizeObserver', 'Enter', 'Escape', 'Jellyfin', 'Steam', 'WATTRUNNER', 'Wattrunner', 'English', 'Proxmox', 'PC', 'CPU', 'GPU', 'RAM', 'FPS', 'WATT', 'RUNNER', 'Home', 'End', 'light.salon', 'camera.entrada', 'Nord', 'Centro-Nord', 'Centro-Sud', 'Sud', 'Calabria', 'Sicilia', 'Sardegna', ' crit', ' warn', 'Panel ', 'Mensaje ', 'ArrowDown', 'ArrowUp']);
const spanish = s => /[áéíóúñ¿¡…«]|[a-zé]{3,} |^[ ,.]*[a-záéíóú]{2,}[ .:]|^ (en|a|de|al) ?$|^[A-ZÁÉÍÓÚ][a-záéíóúñ]{2,}|^ [a-z]{4,}/.test(s);
/* Dónde un texto es código y no algo que se lea */
const codeCall = /^(\$|send|safe|fault|no|cinePoster|querySelector|querySelectorAll|closest|getItem|seg|makeChart|startsWith|includes|addEventListener|createElementNS|setProperty|toggle|matches|Error|getContext|matchMedia|Event|URL|has|get|set|add|toLocaleTimeString|getPropertyValue|glyph|setView|feed|watch\w*|scrollIntoView)$/;
for (const f of fs.readdirSync(path.join(root, 'ui')).filter(f => f.endsWith('.js') && !['en.js', 'textos.js', 'lluvia.js', 'whatsapp-sonido.js', 'whatsapp-vista.js'].includes(f))) {
  const s = read('ui/' + f), at = n => f + ':' + s.slice(0, n.start).split('\n').length;
  const walk = (n, up) => {
    if (!n || typeof n !== 'object') return; if (Array.isArray(n)) { n.forEach(x => walk(x, up)); return; }
    const p = up[up.length - 1] || {}, call = up.slice().reverse().find(x => x.type === 'CallExpression'), name = c => c && (c.callee.name || (c.callee.property && c.callee.property.name));
    if (n.type === 'CallExpression' && n.callee.name === 'T' && n.arguments[0] && n.arguments[0].type === 'Literal') { need(n.arguments[0].value, at(n)); n.arguments.slice(1).forEach(x => walk(x, [...up, n])); return; }
    if (n.type === 'TaggedTemplateExpression' && n.tag.name === 'T') { need(n.quasi.quasis.map((q, i) => (i ? `{${i - 1}}` : '') + q.value.cooked).join(''), at(n)); n.quasi.expressions.forEach(x => walk(x, [...up, n])); return; }
    const text = n.type === 'Literal' && typeof n.value === 'string' ? n.value : n.type === 'TemplateLiteral' ? n.quasis.map((q, i) => (i ? `{${i - 1}}` : '') + q.value.cooked).join('') : null;
    if (text !== null && !SAME.has(text) && (spanish(text) || text in EN)) {
      const skip = (p.type === 'Property' && p.key === n) || p.type === 'BinaryExpression' && /^[!=]==?$/.test(p.operator) || (p.type === 'MemberExpression') || (p.type === 'ExpressionStatement')
        || (p.type === 'CallExpression' && codeCall.test(name(p) || '') ) || (p.type === 'CallExpression' && name(p) === 'el' && p.arguments[1] === n) || (p.type === 'NewExpression') || /^</.test(text) || /^[#.\[]|var\(|^\w+\(\$?\{|svg|px |rgba|^https?:|translate|position:|^[a-z]+ (crit|warn)$|^(big heat|panel cam|game cover|btn mini|btn main|thumb |netstate |bad )/.test(text)
        || (p.type === 'AssignmentExpression' && /className|cssText|href|\.id$/.test(s.slice(p.left.start, p.left.end))) || (p.type === 'ConditionalExpression' && /className|el\('button', a\.cover/.test(s.slice(p.start - 40, p.start))) || /\{\d\} \{\d\}( \{\d\})*$/.test(text) && !/[a-z]{3}/.test(text);
      if (!skip) bare.push({ f, start: n.start, end: n.end, type: n.type, text, where: at(n) });
    }
    for (const k in n) if (k !== 'type' && n[k] && typeof n[k] === 'object') walk(n[k], [...up, n]);
  };
  walk(ac.parse(s, { ecmaVersion: 'latest' }), []);
}
/* Página: textos sueltos y etiquetas. Lo que va en lang="ja" es adorno */
const html = read('ui/index.html').replace(/<head>[\s\S]*?<\/head>/, '').replace(/<(svg|script)[\s\S]*?<\/\1>/g, '').replace(/<span lang="ja"[\s\S]*?<\/span>/g, '');
const letters = k => /[A-Za-zÁÉÍÓÚáéíóúñ]{2}/.test(k) && !SAME.has(k) && !/^(kWh|ms|°C|Mb\/s|%.*CPU|\d+ min|\d+ h|https?:.*|\/.*|sensor\..*|[\d, -]+|80 Plus.*)$/.test(k);
for (const m of html.matchAll(/>([^<]+)</g)) { const k = m[1].trim(); if (letters(k)) need(k, 'index.html'); }
for (const m of html.matchAll(/(?:aria-label|placeholder|title)="([^"]+)"/g)) if (letters(m[1])) need(m[1], 'index.html');
for (const m of read('fondo/project.json').matchAll(/"(?:description|text|label)": "([^"]+)/g)) if (!/^ui_/.test(m[1]) && letters(m[1])) need(m[1], 'project.json');
/* Motor */
const cs = fs.readdirSync(path.join(root, 'src')).filter(f => f.endsWith('.cs')), un = t => JSON.parse('"' + t + '"');
for (const f of cs) { const s = read('src/' + f); for (const m of s.matchAll(/L\.T\("((?:[^"\\]|\\.)*)"/g)) need(un(m[1]), f); if (f === 'HaReporter.cs') for (const m of s.matchAll(/Name = "([^"]+)", (?:Class|Unit)/g)) need(m[1], f); }
need('Volver a la lista', 'ChatWindow.cs'); need('Guía', 'ChatWindow.cs');
if (module.parent) { module.exports = { bare, missing, EN, root, read }; return; }
const holes = s => (s.match(/\{\w+\}/g) || []).sort().join(), odd = Object.entries(EN).filter(([a, b]) => holes(a) !== holes(b)).map(x => x[0]), left = Object.keys(EN).filter(k => !used.has(k));
if (process.argv.includes('--faltan')) { console.log(JSON.stringify([...missing.keys(), ...new Set(bare.map(b => b.text))].filter((k, i, a) => a.indexOf(k) === i && !(k in EN)), null, 0).replace(/","/g, '",\n"')); process.exit(0); }
for (const [k, w] of missing) console.log('Falta', w, JSON.stringify(k)); for (const b of bare) console.log('Sin T', b.where, JSON.stringify(b.text)); for (const k of odd) console.log('Huecos', JSON.stringify(k)); for (const k of left) console.log('Sobra', JSON.stringify(k));
console.log(`${used.size} textos: ${missing.size} sin traducir, ${bare.length} sin T, ${odd.length} con huecos distintos, ${left.length} sobrantes`);
process.exit(missing.size + bare.length + odd.length + left.length ? 1 : 0);
