/* portal-unified */
/* Shared page-only navigation. No session or persistent state. */
document.addEventListener('DOMContentLoaded', () => {
  const button = document.getElementById('portalAccountToggle');
  const menu = document.getElementById('portalAccountDropdown');
  const wrap = button?.parentElement;
  function closeAccount() { if (menu) menu.hidden = true; button?.setAttribute('aria-expanded', 'false'); }
  button?.addEventListener('click', () => { menu.hidden = !menu.hidden; button.setAttribute('aria-expanded', String(!menu.hidden)); });
  button?.addEventListener('keydown', event => {
    if (event.key === 'ArrowDown') { event.preventDefault(); menu.hidden = false; button.setAttribute('aria-expanded','true'); menu.querySelector('a').focus(); }
  });
  document.addEventListener('click', event => { if (wrap && !wrap.contains(event.target)) closeAccount(); });
  document.addEventListener('focusin', event => { if (wrap && !wrap.contains(event.target)) closeAccount(); });
  document.addEventListener('keydown', event => { if (event.key === 'Escape' && menu && !menu.hidden) { closeAccount(); button.focus(); } });
  const role = document.body.dataset.portalRole;
  document.querySelectorAll('a[href="/Account/Settings"]').forEach(link => link.href = `/Account/Settings?role=${role}`);
  document.querySelectorAll('.bw-masar-nav [data-tab]').forEach(item => {
    item.title = item.textContent.trim().replace(/\s+/g,' ');
    item.addEventListener('click', () => {
      document.querySelectorAll('.bw-masar-nav [data-tab]').forEach(other => {
        if (item === other) other.setAttribute('aria-current','page'); else other.removeAttribute('aria-current');
      });
    });
  });
  document.querySelectorAll('.bw-kpi-card[data-onclick]').forEach(card => {
    if (card.tagName !== 'BUTTON') {
      card.tabIndex = 0; card.setAttribute('role','button');
      card.addEventListener('keydown', event => { if (event.key === 'Enter' || event.key === ' ') { event.preventDefault(); card.click(); } });
    }
  });
});
