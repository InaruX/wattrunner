'use strict';
/* Se carga dentro de WhatsApp Web, en la ventana encajada en el fondo. Cuando es estrecha enseña la lista o la
   conversación, no las dos a la vez, como en el móvil. Solo mueve bloques: no lee mensajes ni envía nada. */
(() => {
  if (top !== self || location.host !== 'web.whatsapp.com') return;
  const NARROW = 760, sheet = new CSSStyleSheet();
  sheet.replaceSync(`
    .wr [data-wr=all]{min-width:0!important;width:100%!important}
    .wr [data-wr=list]{flex:1 1 auto!important;max-width:none!important;min-width:0!important}
    .wr [data-wr=chat]{position:absolute!important;inset:0!important;width:100%!important;max-width:none!important}
    .wr:not(.wr-chat) [data-wr=chat],.wr:not(.wr-chat) [data-wr=chat] *{visibility:hidden!important}
    .wr.wr-chat [data-wr=list],.wr.wr-chat [data-wr=list] *,.wr.wr-chat [data-wr=rail],.wr.wr-chat [data-wr=rail] *{visibility:hidden!important}
    .wr [data-wr=info][data-wr-open]{position:absolute!important;inset:0!important;width:100%!important;max-width:none!important;flex:none!important}
    .wr [data-wr=info][data-wr-open]>*{width:100%!important;max-width:none!important}
    .wr [data-wr=cols]>*{position:absolute!important;inset:0!important;margin:0!important;width:auto!important;max-width:none!important;border:0!important}
    .wr [data-wr=cols]>:first-child{left:64px!important}
    .wr.wr-chat [data-wr=cols]>:first-child{left:0!important}
    .wr.wr-chat [data-wr=head]{padding-left:58px!important}
    #wr-back{all:initial;display:none;position:fixed;left:8px;top:11px;width:42px;height:42px;border-radius:50%;background:#2a2b2b;cursor:pointer;z-index:150;place-items:center}
    #wr-back:hover{background:#454646}#wr-back:focus-visible{outline:2px solid #fcee0a}
    #wr-back svg{width:24px;height:24px;fill:none;stroke:#fcee0a;stroke-width:2.8;stroke-linecap:round;stroke-linejoin:round;pointer-events:none}
    .wr.wr-chat:not(.wr-info) #wr-back{display:grid}`);
  const chatOpen = () => !!document.querySelector('#main footer, #main [contenteditable=true], #main [role=application]');
  let back = null, wait = 0, inChat = false;
  const flag = (k, v) => document.documentElement.classList.toggle(k, v);
  const show = chat => { clearInterval(wait); inChat = chat; flag('wr-chat', chat); };
  /* Los nombres de clase de WhatsApp cambian a menudo: los bloques se buscan por su sitio alrededor de la lista */
  function mark() {
    if (!document.body) return;      // el script empieza antes que la página
    if (!document.adoptedStyleSheets.includes(sheet)) document.adoptedStyleSheets = [...document.adoptedStyleSheets, sheet];
    const list = document.querySelector('#side')?.parentElement, all = list?.parentElement, chat = list?.nextElementSibling;
    const ok = !!chat && innerWidth < NARROW; flag('wr', ok); flag('wr-chat', inChat);
    if (!ok) return;
    const rail = all.firstElementChild, info = chat.nextElementSibling?.nextElementSibling;
    for (const [e, k] of [[all, 'all'], [list, 'list'], [chat, 'chat'], [rail !== list ? rail : null, 'rail'], [info, 'info'], [document.querySelector('#main header'), 'head'], [list.previousElementSibling !== rail ? list.previousElementSibling : null, 'cols']]) if (e && e.dataset.wr !== k) e.dataset.wr = k;
    const open = !!info?.querySelector('header,button'); info?.toggleAttribute('data-wr-open', open); flag('wr-info', open);
    if (inChat && !chatOpen()) show(false);      // la conversación se ha cerrado con Esc
    if (!back) {
      back = document.createElement('button'); back.id = 'wr-back'; back.type = 'button'; back.setAttribute('aria-label', 'Volver a la lista');
      const s = document.createElementNS('http://www.w3.org/2000/svg', 'svg'), p = document.createElementNS('http://www.w3.org/2000/svg', 'path'); s.setAttribute('viewBox', '0 0 24 24'); p.setAttribute('d', 'M15 5l-7 7 7 7'); s.append(p); back.append(s);
      back.addEventListener('click', () => show(false));
    }
    if (!back.isConnected) document.body.append(back);
  }
  /* Al elegir un chat en la lista (o un contacto en «Nuevo chat») se pasa a la conversación */
  function picked(e) {
    if (!document.documentElement.classList.contains('wr') || (e.type === 'keydown' && e.key !== 'Enter')) return;
    const row = e.target.closest?.('[role=row],[role=listitem]'); if (!row || row.closest('[data-wr=chat],[data-wr=info]')) return;
    const menu = e.target.closest('button,[aria-haspopup]'); if (menu && menu !== row && row.contains(menu) && menu.offsetWidth < row.offsetWidth / 2) return;
    let n = 0; clearInterval(wait); wait = setInterval(() => { if (chatOpen()) show(true); else if (++n > 25) clearInterval(wait); }, 80);
  }
  addEventListener('click', picked, true); addEventListener('keydown', picked, true); addEventListener('resize', mark);
  setInterval(mark, 400);
})();
