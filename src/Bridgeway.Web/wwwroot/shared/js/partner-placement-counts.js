/* Shared partnership controls. Dashboard totals are supplied by dashboard-overview.js. */
(() => {
  'use strict';
  const api = window.BridgewayApi;
  const list = () => api.get('/api/partnerships');

  async function toggle(partnership) {
    const pause = partnership.status === 'Active';
    if (pause && !await window.confirmPartnershipPause(
      'Pause the partnership between ' + partnership.collegeName + ' and ' + partnership.companyName +
      '? Existing placements, reports, and evaluations will remain available.'
    )) return false;
    await api.put('/api/partnerships/' + encodeURIComponent(partnership.collegeId) + '/' + encodeURIComponent(partnership.companyId), {
      status: pause ? 'Inactive' : 'Active', rowVersion: partnership.rowVersion
    });
    document.dispatchEvent(new Event('bridgeway:dashboard-refresh'));
    return true;
  }

  window.BridgewayPartnerCounts = { list, toggle };
  document.addEventListener('DOMContentLoaded', () => {
    const C = window.BridgewayCycle, role = api?.user()?.role;
    if (!C || !['CollegeAdmin', 'CompanyAdmin'].includes(role)) return;
    const { E, A, B } = C;
    const company = role === 'CompanyAdmin';
    const title = company ? 'Partner colleges' : 'Partner companies';
    const id = company ? 'tab-partners' : 'tab-companies';
    let panel = document.getElementById(id);
    if (!panel) {
      panel = E('section', null, 'bw-tab-panel');
      panel.id = id;
      document.querySelector('.bw-main-content').append(panel);
      const nav = B('', () => {
        const main = panel.closest('.bw-main-content');
        main.querySelectorAll('.bw-tab-panel').forEach(tab => tab.classList.toggle('is-active', tab === panel));
        document.querySelectorAll('.bw-masar-nav [data-tab]').forEach(button => {
          button.classList.toggle('is-active', button === nav);
          if (button === nav) button.setAttribute('aria-current', 'page');
          else button.removeAttribute('aria-current');
        });
        history.replaceState(null, '', '#' + id);
      });
      nav.className = 'bw-masar-item bw-tab-btn';
      nav.dataset.tab = id;
      nav.append(E('i', null, 'bi bi-link-45deg'), E('span', title));
      document.querySelector('.bw-masar-nav').append(nav);
    }
    const rows = E('div');
    const feedback = E('p', '', 'cycle-muted');
    feedback.setAttribute('role', 'status');
    const card = A(E('section', null, 'partner-panel'), E('h2', title), feedback, rows);
    panel.replaceChildren(card);

    let version = 0;
    async function load() {
      const request = ++version;
      feedback.textContent = 'Loading partnerships…';
      try {
        const records = await list();
        if (request !== version) return;
        rows.replaceChildren(...records.map(partnership => {
          const name = company ? partnership.collegeName : partnership.companyName;
          const active = partnership.status === 'Active';
          const badge = E('span', active ? 'Active' : 'Paused', 'bw-badge');
          const controls = A(E('div', null, 'partner-controls'), badge);
          if (!company || active) {
            const button = B(active ? 'Pause partnership' : 'Resume partnership', async () => {
              if (button.disabled) return;
              button.disabled = true;
              feedback.textContent = '';
              try {
                if (await toggle(partnership)) await load();
              } catch (error) {
                if (error.code === 'conflict') await load();
                feedback.textContent = error.message;
              } finally {
                button.disabled = false;
              }
            });
            button.className = 'bw-tag-btn partnership-toggle';
            button.dataset.confirmation = 'custom';
            controls.append(button);
          }
          return A(E('div', null, 'partner-row'), E('strong', name), controls);
        }));
        feedback.textContent = records.length ? '' : 'No partnerships found.';
      } catch (error) {
        if (request !== version) return;
        feedback.replaceChildren(error.message, ' ', B('Retry', load));
      }
    }
    new MutationObserver(() => { if (panel.classList.contains('is-active')) load(); })
      .observe(panel, { attributes: true, attributeFilter: ['class'] });
    if (location.hash === '#' + id) window.switchTab(id);
    if (panel.classList.contains('is-active')) load();
  });
})();
