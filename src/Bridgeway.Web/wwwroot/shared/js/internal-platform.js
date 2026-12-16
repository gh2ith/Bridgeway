/* Presentation composition only. Reuse existing controls, listeners, and form state. */
(() => {
  'use strict';
  document.addEventListener('DOMContentLoaded', () => {
    if (!document.body.classList.contains('platform-rework')) return;
    const restoreTicketDesign = () => document.body.classList.toggle('platform-rework', !document.body.classList.contains('is-ticket-page'));
    new MutationObserver(restoreTicketDesign).observe(document.body, {attributes: true, attributeFilter: ['class']});
    restoreTicketDesign();
    // Profile pages (company, student, account settings) ship their final layout in markup.
    if (document.body.id === 'page-admin-dashboard') {
      const records = document.querySelector('.placements-table-wrap');
      if (records) {
        records.tabIndex = 0;
        records.setAttribute('role', 'region');
        records.setAttribute('aria-label', 'Student internship records');
      }
    }
  });
})();
