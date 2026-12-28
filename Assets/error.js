// Tela de erro própria, desenhada no lugar da página que não abriu. Recebe `d` do navegador.
(d => {
  const el = (tag, cls, text) => { const e = document.createElement(tag); if (cls) e.className = cls; if (text) e.textContent = text; return e; };
  const root = document.documentElement;
  root.lang = 'pt-BR';
  root.classList.toggle('dark', d.dark);
  document.title = d.title;
  const style = el('style');
  style.textContent = `
    :root { color-scheme:light; --bg:#f5f5f7; --label:#1d1d1f; --label2:#55555a; --button:#fff; --line:#0000001f }
    :root.dark { color-scheme:dark; --bg:#1c1c1e; --label:#f5f5f7; --label2:#c7c7cc; --button:#3a3a3e; --line:#ffffff26 }
    * { box-sizing:border-box; margin:0 }
    body { min-height:100vh; display:grid; place-items:center; padding:32px 24px 12vh; background:var(--bg); color:var(--label);
      font:15px/1.5 "Segoe UI Variable Text","Segoe UI",system-ui,sans-serif; text-align:center }
    main { max-width:460px }
    svg { width:64px; height:64px; fill:none; stroke:var(--label2); stroke-width:1.6; stroke-linecap:square; stroke-linejoin:miter; stroke-miterlimit:3; margin-bottom:18px }
    h1 { font-size:24px; line-height:1.25; font-weight:600; margin-bottom:10px }
    p, details { color:var(--label2) } p { overflow-wrap:anywhere }
    .row { display:flex; gap:10px; justify-content:center; flex-wrap:wrap; margin:24px 0 20px }
    button { font:inherit; font-size:14px; min-height:36px; padding:6px 20px; border-radius:18px; border:1px solid var(--line); background:var(--button); color:var(--label); cursor:pointer }
    button.main { background:${d.accent}; border-color:transparent; color:#fff; font-weight:600 }
    button:active { filter:brightness(.88) }
    :focus-visible { outline:3px solid ${d.accent}; outline-offset:2px }
    summary { cursor:pointer; font-size:13px; border-radius:6px } details p { font-size:13px; margin-top:8px }
    details button { margin-top:12px }
    code { font:12px Consolas,monospace }`;
  const main = el('main');
  main.innerHTML = '<svg viewBox="0 0 24 24" aria-hidden="true"><path/></svg>';
  main.querySelector('path').setAttribute('d', d.icon);
  main.append(el('h1', '', d.title), el('p', '', d.text));
  const row = el('div', 'row');
  const send = action => window.chrome.webview.postMessage({ type: 'xb-error', action, key: d.key });
  const button = (text, action, cls) => { const b = el('button', cls, text); b.onclick = () => send(action); return b; };
  if (d.back) row.append(button('Voltar', 'back', d.unsafe ? 'main' : ''));
  if (!d.unsafe) row.append(button('Tentar Novamente', 'retry', 'main'));
  if (row.childElementCount) main.append(row);
  const more = el('details');
  more.append(el('summary', '', 'Detalhes'), el('p', '', d.details), el('code', '', d.code));
  if (d.unsafe) { more.append(el('br'), button('Visitar Este Site Mesmo Assim', 'proceed')); }
  main.append(more);
  const body = el('body');
  body.append(main);
  const head = el('head');
  head.append(style);
  root.replaceChildren(head, body);
  document.title = d.title;
})
