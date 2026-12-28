// Bloqueio de anúncios do YouTube. Executa antes dos scripts da página.
(() => {
  const host = location.hostname;
  if (!/(^|\.)youtube(-nocookie)?\.com$/.test(host)) return;

  const KEYS = ['adPlacements', 'playerAds', 'adSlots', 'adBreakHeartbeatParams'];
  const prune = o => {
    if (!o || typeof o !== 'object') return o;
    for (const t of [o, o.playerResponse, o.response]) {
      if (t && typeof t === 'object') for (const k of KEYS) if (k in t) delete t[k];
    }
    if (Array.isArray(o)) o.forEach(i => i && i.playerResponse && prune(i));
    return o;
  };

  // 1. Remove os anúncios dos dados do player antes que ele os leia.
  const parse = JSON.parse;
  JSON.parse = function (...a) { return prune(parse.apply(this, a)); };
  const json = Response.prototype.json;
  Response.prototype.json = function (...a) { return json.apply(this, a).then(prune); };
  let initial;
  Object.defineProperty(window, 'ytInitialPlayerResponse', {
    configurable: true,
    get: () => initial,
    set: v => { initial = prune(v); }
  });

  // 2. Esconde banners e cartões patrocinados.
  const css = `ytd-ad-slot-renderer, ytd-in-feed-ad-layout-renderer, ytd-banner-promo-renderer,
    ytd-statement-banner-renderer, ytd-promoted-sparkles-web-renderer, ytd-promoted-video-renderer,
    ytd-display-ad-renderer, ytd-companion-slot-renderer, ytd-action-companion-ad-renderer,
    ytd-player-legacy-desktop-watch-ads-renderer, #masthead-ad, #player-ads,
    .ytp-ad-overlay-container, .ytp-ad-overlay-slot,
    ytd-rich-item-renderer:has(ytd-ad-slot-renderer),
    ytd-engagement-panel-section-list-renderer[target-id="engagement-panel-ads"],
    ytm-promoted-sparkles-web-renderer, ytm-companion-ad-renderer { display: none !important }`;
  const addStyle = () => {
    const s = document.createElement('style');
    s.textContent = css;
    document.documentElement.appendChild(s);
  };

  // 3. Reserva: se um anúncio ainda tocar, silencia, avança até o fim e pula.
  let wasAd = false, muted = false;
  const skip = () => {
    if (document.hidden && !wasAd) return;
    const player = document.querySelector('.html5-video-player');
    const video = player && player.querySelector('video');
    if (!video) return;
    const ad = player.classList.contains('ad-showing');
    if (ad) {
      if (!wasAd) muted = video.muted;
      video.muted = true;
      if (isFinite(video.duration) && video.duration > 0 && video.currentTime < video.duration - 0.2)
        video.currentTime = video.duration - 0.1;
      document.querySelector('.ytp-ad-skip-button, .ytp-ad-skip-button-modern, .ytp-skip-ad-button')?.click();
    } else if (wasAd) {
      video.muted = muted;
    }
    wasAd = ad;
  };

  const start = () => { addStyle(); setInterval(skip, 300); };
  if (document.documentElement) start(); else addEventListener('DOMContentLoaded', start, { once: true });
})();
