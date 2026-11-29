// Copy buttons on every page.
    document.addEventListener('click', async (event) => {
      const button = event.target.closest('.copy-button');
      if (!button) return;
      const box = button.closest('.prompt-box, .copy-inline');
      const text = box?.querySelector('.copy-text')?.textContent.trim();
      const status = box?.querySelector('.copy-status');
      if (!text || !status) return;
      button.dataset.defaultLabel ||= button.textContent.trim();
      try {
        await navigator.clipboard.writeText(text);
        status.textContent = 'Copied';
        button.textContent = 'Copied';
        window.setTimeout(() => { status.textContent = ''; button.textContent = button.dataset.defaultLabel; }, 1800);
      } catch {
        status.textContent = 'Open the preview and select the prompt to copy.';
      }
    });

// Respect reduced motion: show the poster instead of playing demo videos
if (window.matchMedia('(prefers-reduced-motion: reduce)').matches) {
  document.querySelectorAll('video[autoplay]').forEach(v => { v.removeAttribute('autoplay'); v.pause(); v.controls = true; });
}

// Videos load only when played (no YouTube requests until then)
document.addEventListener('click', (event) => {
  const play = event.target.closest('.yt-play');
  if (!play) return;
  const f = document.createElement('iframe');
  f.src = `https://www.youtube-nocookie.com/embed/${play.dataset.yt}?autoplay=1&rel=0`;
  f.title = play.getAttribute('aria-label') || 'Video';
  f.allow = 'autoplay; encrypted-media; picture-in-picture; fullscreen';
  f.allowFullscreen = true;
  play.replaceWith(f);
});

// get-started.html#claude (or #chatgpt, #codex, #gemini) opens that assistant's steps
const openFromHash = () => {
  const d = location.hash && document.getElementById(location.hash.slice(1));
  if (d && d.tagName === 'DETAILS') { d.open = true; d.scrollIntoView({ block: 'start' }); }
};
window.addEventListener('hashchange', openFromHash);
openFromHash();
