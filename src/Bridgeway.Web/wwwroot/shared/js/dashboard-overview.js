/* Presentation only: keep metric nodes in place for positional data updates. */
(() => {
  'use strict';
  document.addEventListener('DOMContentLoaded', () => {
    const grid = document.querySelector('[data-dashboard-overview]');
    if (!grid) return;
    const title = document.createElement('h2');
    title.id = 'dashboardOverviewTitle';
    title.className = 'dashboard-overview-title';
    title.textContent = 'At a glance';
    grid.prepend(title);
    grid.setAttribute('aria-labelledby', title.id);
    grid.querySelectorAll('.bw-kpi-card[data-onclick] .bw-kpi-desc').forEach(description => {
      const arrow = document.createElement('i');
      arrow.className = 'bi bi-arrow-right';
      arrow.setAttribute('aria-hidden', 'true');
      description.append(arrow);
    });
    const error = document.createElement('p');
    error.className = 'cycle-muted';
    error.setAttribute('role', 'status');
    error.hidden = true;
    grid.after(error);

    let version = 0;
    async function refresh() {
      const request = ++version;
      try {
        const data = await window.BridgewayApi.get('/api/dashboard/insights');
        if (request !== version) return;
        const { counts, weekStatuses, weeks } = data;
        const values = {
          ...counts,
          submittedReports: weekStatuses.Verified + weekStatuses.Revision + weekStatuses.Submitted,
          verifiedHours: weeks.reduce((sum, week) => sum + week.hours, 0) + ' h',
          reportsInReview: weekStatuses.Submitted
        };
        document.querySelectorAll('[data-insight-count]').forEach(node => {
          node.textContent = values[node.dataset.insightCount] ?? '—';
          if (node.dataset.insightCount === 'pendingApplications') node.closest('button')?.classList.toggle('has-pending', counts.pendingApplications > 0);
        });
        error.hidden = true;
        document.dispatchEvent(new CustomEvent('bridgeway:dashboard-insights', { detail: data }));
      } catch (failure) {
        if (request !== version) return;
        error.textContent = failure.message;
        error.hidden = false;
      }
    }
    document.addEventListener('bridgeway:dashboard-refresh', refresh);
    window.addEventListener('focus', refresh);
    const overview = document.getElementById({
      admin: 'tab-overview', company: 'tab-posts', supervisor: 'tab-roster', platform_admin: 'platform-overview'
    }[document.body.dataset.portalRole]);
    if (overview) new MutationObserver(() => {
      if (overview.classList.contains('is-active')) refresh();
    }).observe(overview, { attributes: true, attributeFilter: ['class'] });
    refresh();

    // Keep summary and next action ahead of secondary operational shortcuts.
    const platform = document.getElementById('platform-overview');
    if (platform) platform.prepend(grid);


    // A card may disappear when it opens a view. Move keyboard focus into that view.
    grid.addEventListener('click', event => {
      if (!event.target.closest('[data-onclick],button')) return;
      requestAnimationFrame(() => {
        if (grid.getClientRects().length) return;
        const heading = document.querySelector('.bw-tab-panel.is-active h2, .bw-tab-panel.is-active h1');
        if (heading) { heading.tabIndex = -1; heading.focus({preventScroll:true}); }
      });
    });
  });
})();
