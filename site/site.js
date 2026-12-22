// The theme (light, dark, or as the system says) is the feature demos' own setting: the same key.
(() => {
  const root = document.documentElement;
  const get = () => { try { return localStorage.getItem('theme') || 'system'; } catch { return 'system'; } };
  const apply = (theme) => { if (theme === 'light' || theme === 'dark') root.dataset.theme = theme; else delete root.dataset.theme; };
  apply(get());
  document.addEventListener('DOMContentLoaded', () => {
    const button = document.getElementById('theme');
    let theme = get();
    const show = () => {
      button.textContent = { dark: 'Dark', light: 'Light' }[theme] ?? 'Auto';
      button.setAttribute('aria-label', `Theme: ${theme}`);
    };
    show();
    button.addEventListener('click', () => {
      theme = { system: 'dark', dark: 'light' }[theme] ?? 'system';
      try { localStorage.setItem('theme', theme); } catch { /* private mode */ }
      apply(theme);
      show();
    });
    // Code to copy.
    for (const pre of document.querySelectorAll('pre')) {
      const copy = Object.assign(document.createElement('button'), { type: 'button', className: 'copy', textContent: 'Copy' });
      copy.addEventListener('click', async () => {
        try { await navigator.clipboard.writeText(pre.querySelector('code').textContent); copy.textContent = 'Copied'; } catch { copy.textContent = 'Not copied'; }
        setTimeout(() => { copy.textContent = 'Copy'; }, 1500);
      });
      const box = Object.assign(document.createElement('div'), { className: 'code' });
      pre.replaceWith(box);
      pre.tabIndex = 0;
      box.append(pre, copy);
    }
  });
})();
