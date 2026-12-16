/* Change password: theme toggle (shared with the portals) and sign-out, so nobody is stuck here
   when they have forgotten their current password. */
(() => {
  'use strict';
  const root = document.documentElement;
  const toggle = document.getElementById('cpTheme');
  const show = () => {
    const dark = root.dataset.theme === 'dark';
    toggle.setAttribute('aria-label', dark ? 'Switch to light mode' : 'Switch to dark mode');
    toggle.title = toggle.getAttribute('aria-label');
    toggle.setAttribute('aria-pressed', String(dark));
  };
  toggle.addEventListener('click', () => {
    root.dataset.theme = root.dataset.theme === 'dark' ? 'light' : 'dark';
    try { localStorage.setItem('bridgeway:portal-theme', root.dataset.theme); } catch { /* storage blocked: this visit only */ }
    show();
  });
  show();

  const out = document.getElementById('cpSignOut');
  out.addEventListener('click', () => {
    if (!window.BridgewaySession) { location.href = '/Account/Login'; return; }
    out.disabled = true;
    out.textContent = 'Signing out…';
    window.BridgewaySession.signOut();
    // Clerk reports its own failure with an alert; let the person try again.
    setTimeout(() => { out.disabled = false; out.textContent = 'Sign out'; }, 6000);
  });
})();
