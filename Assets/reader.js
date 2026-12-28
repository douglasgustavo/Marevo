// Modo Leitor: liga e desliga uma camada limpa com o texto principal da página.
(() => {
  const old = document.getElementById('xb-reader');
  if (old) { old.remove(); document.documentElement.style.overflow = ''; return 'off'; }

  const score = new Map();
  for (const p of document.querySelectorAll('p')) {
    const len = p.innerText.trim().length;
    if (len < 60) continue;
    let node = p.parentElement, weight = 1;
    for (let i = 0; i < 2 && node; i++, node = node.parentElement, weight /= 2)
      score.set(node, (score.get(node) || 0) + len * weight);
  }
  const best = [...score].sort((a, b) => b[1] - a[1])[0];
  if (!best || best[1] < 400) return 'none';

  const host = document.createElement('div');
  host.id = 'xb-reader';
  host.style.cssText = 'position:fixed;inset:0;z-index:2147483647';
  const root = host.attachShadow({ mode: 'open' });
  const dark = matchMedia('(prefers-color-scheme: dark)').matches;
  const style = document.createElement('style');
  style.textContent = `.page{height:100%;overflow:auto;background:${dark ? '#1c1c1e' : '#fbfbf8'};color:${dark ? '#e8e8ed' : '#1d1d1f'};animation:in .3s cubic-bezier(.32,.72,0,1)}
    article{max-width:42rem;margin:0 auto;padding:3rem 1.5rem 6rem;font:19px/1.65 Georgia,'Times New Roman',serif}
    h1{font-size:2rem;line-height:1.2}h2,h3{line-height:1.3}img{max-width:100%;height:auto;border-radius:10px}
    a{color:${dark ? '#3f9eff' : '#0062ce'}}pre{overflow:auto;font-size:14px}blockquote{margin-left:0;padding-left:1rem;border-left:3px solid #8e8e93}
    @keyframes in{from{opacity:0;transform:translateY(12px)}}
    @media(prefers-reduced-motion:reduce){.page{animation:none}}`;
  const page = document.createElement('div');
  page.className = 'page';
  const article = document.createElement('article');
  const title = document.createElement('h1');
  title.textContent = document.querySelector('h1')?.innerText || document.title;
  article.append(title);

  // Copia somente elementos e atributos conhecidos, sem scripts nem manipuladores.
  const allowed = new Set(['P','H2','H3','H4','UL','OL','LI','BLOCKQUOTE','PRE','CODE','FIGURE','FIGCAPTION','IMG','A','EM','STRONG','B','I','BR']);
  const skip = new Set(['SCRIPT','STYLE','NAV','ASIDE','FOOTER','FORM','BUTTON','IFRAME','SVG','NOSCRIPT','H1']);
  const copy = (from, to) => {
    for (const n of from.childNodes) {
      if (n.nodeType === 3) { to.append(n.textContent); continue; }
      if (n.nodeType !== 1 || skip.has(n.tagName.toUpperCase()) || getComputedStyle(n).display === 'none') continue;
      if (!allowed.has(n.tagName)) { copy(n, to); continue; }
      const el = document.createElement(n.tagName);
      if (n.tagName === 'IMG') { if (!/^https?:/.test(n.currentSrc || n.src)) continue; el.src = n.currentSrc || n.src; el.alt = n.alt; }
      if (n.tagName === 'A' && /^https?:/.test(n.href)) el.href = n.href;
      copy(n, el);
      to.append(el);
    }
  };
  copy(best[0], article);
  page.append(article);
  root.append(style, page);
  document.documentElement.append(host);
  document.documentElement.style.overflow = 'hidden';
  return 'on';
})()
