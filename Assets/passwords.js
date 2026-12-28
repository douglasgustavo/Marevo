// Avisa o Marevo quando um login é enviado, para oferecer salvar a senha.
(() => {
  if (window !== top || !window.chrome?.webview) return;
  let last = '';
  const visible = e => e.offsetParent !== null;
  const capture = () => {
    const pass = [...document.querySelectorAll('input[type=password]')].find(e => e.value && visible(e));
    if (!pass) return;
    const inputs = [...(pass.form || document).querySelectorAll('input')];
    const user = inputs.slice(0, inputs.indexOf(pass)).reverse()
      .find(e => ['text', 'email', 'tel', ''].includes((e.getAttribute('type') || '').toLowerCase()) && e.value);
    const key = (user?.value || '') + '\n' + pass.value;
    if (key === last) return;
    last = key;
    chrome.webview.postMessage({ type: 'xb-credential', user: user?.value || '', password: pass.value });
  };
  addEventListener('submit', capture, true);
  addEventListener('keydown', e => { if (e.key === 'Enter' && e.target?.type === 'password') capture(); }, true);
  addEventListener('click', e => { if (e.target?.closest?.('button, input[type=submit], [role=button]')) capture(); }, true);
})();
