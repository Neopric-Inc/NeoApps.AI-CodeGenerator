// Recipes page: filter the server-rendered cards by search words and collection. Works without JS (all cards shown).
(() => {
  const search = document.getElementById('recipe-search');
  const pick = document.getElementById('recipe-collection');
  const count = document.getElementById('recipe-count');
  const empty = document.querySelector('.recipe-empty');
  const cards = [...document.querySelectorAll('.recipe')];
  const sections = [...document.querySelectorAll('.recipe-collection')];
  if (!search || !pick) return;
  // search the recipe itself, not the closing instructions every recipe shares
  const text = c => c.textContent.toLowerCase().split('ask me a few questions, then show me')[0].split('shared build instructions:')[0];
  const ids = new Set([...pick.options].map(o => o.value));
  const fromHash = () => {
    const h = decodeURIComponent(location.hash.slice(1));
    if (ids.has(h)) pick.value = h;
    else if (h.startsWith('r-')) { const c = document.getElementById(h); if (c) { c.querySelector('details')?.setAttribute('open', ''); } }
  };
  const apply = () => {
    const words = search.value.toLowerCase().split(/\s+/).filter(Boolean);
    const coll = pick.value;
    let shown = 0;
    cards.forEach(c => {
      const ok = (coll === 'all' || c.dataset.collection === coll) && words.every(w => (c._t ??= text(c)).includes(w));
      c.hidden = !ok; if (ok) shown++;
    });
    sections.forEach(s => { s.hidden = !s.querySelector('.recipe:not([hidden])'); });
    count.textContent = shown === cards.length ? `${shown} recipes` : `${shown} of ${cards.length} recipes`;
    if (empty) empty.hidden = shown > 0;
  };
  search.addEventListener('input', apply);
  pick.addEventListener('change', () => { apply(); if (pick.value !== 'all') history.replaceState(null, '', '#' + pick.value); });
  window.addEventListener('hashchange', () => { fromHash(); apply(); });
  fromHash(); apply();
})();
