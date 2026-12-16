/* Sections can expose a current server-issued version on the sidebar item or its panel. */
(() => {
  'use strict';
  const endpoint = '/api/activity/seen';

  document.addEventListener('DOMContentLoaded', () => {
    const api = window.BridgewayApi;
    if (!api) return;
    let seen;
    let requests = Promise.resolve();
    const active = new Map();
    const pending = new Map();

    function report(error) {
      window.showPortalToast?.(error.message, 'bi-exclamation-circle-fill');
    }

    function mark(section, version) {
      if (!seen || seen[section] === version || pending.get(section) === version) return;
      pending.set(section, version);
      requests = requests.then(async () => {
        try {
          seen = await api.put(endpoint, {section, version});
        } catch (error) {
          report(error);
        } finally {
          if (pending.get(section) === version) pending.delete(section);
          sync();
        }
      });
    }

    function present(nav, fresh) {
      let dot = nav.querySelector('.bw-nav-activity');
      if (!dot && fresh) {
        dot = document.createElement('span');
        dot.className = 'bw-nav-activity';
        dot.setAttribute('aria-hidden', 'true');
        nav.append(dot);
      }
      if (dot) dot.hidden = !fresh;
      const label = nav.querySelector('span:not(.bw-tab-badge, .company-nav-count, .deck-application-count, .bw-nav-activity)')?.textContent.trim()
        || nav.getAttribute('aria-label')?.replace(/, new activity$/, '') || 'Workspace';
      nav.setAttribute('aria-label', label + (fresh ? ', new activity' : ''));
      nav.title = label + (fresh ? ' · New activity' : '');
    }

    function sync() {
      const openSections = new Map();
      document.querySelectorAll('.bw-masar-nav [data-tab]').forEach(nav => {
        const section = nav.dataset.tab;
        const panel = document.getElementById(section);
        const version = nav.dataset.activityVersion || panel?.dataset.activityVersion;
        if (panel?.classList.contains('is-active') && !panel.hidden) {
          // A version can arrive after the section first opens.
          const openedVersion = active.get(section);
          openSections.set(section, openedVersion || version);
          if (version && !openedVersion) mark(section, version);
        }
        present(nav, !!(seen && version && seen[section] !== version));
      });
      if (!seen) return;
      active.clear();
      openSections.forEach((version, section) => active.set(section, version));
    }

    function refresh() {
      requests = requests.then(async () => {
        try {
          seen = await api.get(endpoint);
          sync();
        } catch (error) {
          report(error);
        }
      });
    }

    const observer = new MutationObserver(records => {
      if (records.some(record => {
        if (record.type === 'attributes') {
          return record.attributeName === 'data-activity-version' || record.target.matches('.bw-tab-panel');
        }
        return [...record.addedNodes, ...record.removedNodes].some(node => node.nodeType === 1 &&
          (node.matches('.bw-tab-panel, .bw-masar-nav, [data-tab]') || node.querySelector('.bw-tab-panel, .bw-masar-nav, [data-tab]')));
      })) sync();
    });
    observer.observe(document.body, {
      subtree: true, childList: true, attributes: true,
      attributeFilter: ['class', 'hidden', 'data-activity-version']
    });
    document.addEventListener('click', event => {
      const nav = event.target.closest('.bw-masar-nav [data-tab]');
      if (!nav) return;
      // Let the workspace finish opening the section before acknowledging it.
      queueMicrotask(() => {
        const section = nav.dataset.tab;
        const panel = document.getElementById(section);
        const version = nav.dataset.activityVersion || panel?.dataset.activityVersion;
        if (version && panel?.classList.contains('is-active') && !panel.hidden) mark(section, version);
      });
    });
    window.addEventListener('hashchange', sync);
    window.addEventListener('focus', refresh);
    sync();
    refresh();
  });
})();
