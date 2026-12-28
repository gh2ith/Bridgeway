/* The one sidebar list per role. Every page that shows a role's sidebar reads it from here: the Settings page,
   the secondary pages (Company listings, post internship and profile; Student profile) and the student shell.
   The dashboards still build their own items alongside their panels; on load they are checked against this list and
   any difference is reported in the console, so the two cannot drift apart unnoticed.
   Loaded from <head>, so it is defined before any page script runs. */
(() => {
  'use strict';
  // [label, Bootstrap icon, dashboard section, link (for items that are pages, not sections), tooltip]
  // `owner` marks items that a feature script adds on the dashboard together with its panel.
  const roles = {
    student: { dashboard: '/Student/Dashboard', items: [
      ['Opportunities', 'briefcase', 'tab-opportunities'],
      ['Applications', 'send', 'tab-applications'],
      ['My training', 'signpost-split', 'tab-progress'],
      ['Attendance', 'qr-code-scan', 'tab-attendance', null, null, 'attendance.js'],
      ['Zoom meetings', 'camera-video', 'tab-supervisor-meetings', null, null, 'supervisor-meetings.js'],
      ['Courses', 'journal-bookmark', 'tab-courses'],
      ['Support', 'chat-square-text', 'tab-tickets']
    ] },
    company: { dashboard: '/Company/Dashboard', items: [
      ['Dashboard', 'grid-fill', 'tab-posts'],
      ['Listings', 'briefcase', null, '/Company/Listings', 'Internship listings'],
      ['Applications', 'people-fill', 'tab-candidates'],
      ['Meetings', 'camera-video', 'tab-meetings'],
      ['Interns', 'person-check', 'tab-accepted-students'],
      ['Weekly training', 'calendar3', 'tab-weekly-reports'],
      ['Attendance', 'qr-code-scan', 'tab-attendance'],
      ['Evaluations', 'check2-square', 'tab-final-evaluation'],
      ['Progress monitor', 'clipboard-check', 'tab-progress-monitor'],
      ['Support', 'chat-square-text', 'tab-tickets'],
      ['Partner colleges', 'link-45deg', 'tab-partners']
    ] },
    admin: { dashboard: '/College/Dashboard', items: [
      ['Overview', 'speedometer2', 'tab-overview'],
      ['Early warning', 'heart-pulse', null, '/College/EarlyWarning'],
      ['Analytics & reports', 'bar-chart-line', null, '/College/Analytics'],
      ['College users', 'people', 'tab-users'],
      ['Students', 'mortarboard', 'tab-students'],
      ['Supervisors', 'person-video3', 'tab-supervisors'],
      ['Internship listings', 'briefcase', 'tab-posts'],
      ['Student internships', 'check-circle', 'tab-approved'],
      ['Attendance', 'qr-code-scan', 'tab-attendance'],
      ['Partner companies', 'buildings', 'tab-companies'],
      ['Support', 'chat-square-text', 'tab-tickets'],
      ['Progress monitor', 'clipboard-check', 'tab-progress-monitor'],
      ['Completion review', 'patch-check', 'tab-completion'],
      ['Training requirements', 'calendar-check', 'tab-training-program']
    ] },
    supervisor: { dashboard: '/Supervisor/Dashboard', items: [
      ['Assigned students', 'people', 'tab-roster'],
      ['Early warning', 'heart-pulse', null, '/Supervisor/EarlyWarning'],
      ['Weekly reports', 'calendar3', 'tab-reports'],
      ['Attendance', 'qr-code-scan', 'tab-attendance'],
      ['Zoom meetings', 'camera-video', 'tab-supervisor-meetings'],
      ['Evaluations', 'check2-square', 'tab-endorsement'],
      ['Progress monitor', 'clipboard-check', 'tab-progress-monitor'],
      ['Support', 'chat-square-text', 'tab-tickets']
    ] },
    platform_admin: { dashboard: '/Platform/Dashboard', items: [
      ['Overview', 'grid', 'platform-overview'],
      ['Companies', 'buildings', 'platform-companies'],
      ['Colleges', 'mortarboard', 'platform-colleges'],
      ['Courses', 'journal-bookmark', 'platform-courses'],
      ['Issues', 'chat-left-text', 'platform-issues'],
      ['Partnerships', 'link-45deg', 'platform-partnerships'],
      ['Audit log', 'clock-history', null, '/Platform/Activity'],
      ['Student register', 'people', 'platform-students'],
      ['Listing review', 'file-check', 'platform-publications']
    ] }
  };
  // Account roles (from the signed-in user) and portal roles (from <body data-portal-role>) name the same lists.
  const aliases = { Student: 'student', CompanyAdmin: 'company', CollegeAdmin: 'admin', Supervisor: 'supervisor', PlatformAdmin: 'platform_admin' };
  const key = role => roles[role] ? role : aliases[role];

  function items(role) {
    const list = roles[key(role)];
    if (!list) return [];
    return list.items.map(([label, icon, section, href, title, owner]) => ({
      label, icon, section, title: title || label, owner: owner || null,
      href: href || list.dashboard + '#' + section
    }));
  }

  function icon(name) {
    const glyph = document.createElement('i');
    glyph.className = 'bi bi-' + name;
    glyph.setAttribute('aria-hidden', 'true');
    return glyph;
  }

  // Links for a page that has no dashboard panels. `current` is the href of the item that is this page.
  function links(role, current, currentAria) {
    return items(role).map(item => {
      const link = document.createElement('a');
      const caption = document.createElement('span');
      link.className = 'bw-masar-item' + (item.href === current ? ' is-active' : '');
      link.href = item.href;
      if (item.href === current && currentAria) link.setAttribute('aria-current', 'page');
      link.title = item.title;
      caption.textContent = item.label;
      link.append(icon(item.icon), caption);
      return link;
    });
  }

  window.BridgewayRoleNavigation = { items, icon, links };

  document.addEventListener('DOMContentLoaded', () => {
    // Secondary pages leave their <nav> empty and name the role; it is filled before any other page script runs.
    document.querySelectorAll('nav[data-role-navigation]').forEach(nav => {
      nav.replaceChildren(...links(nav.dataset.roleNavigation, nav.dataset.current || null, nav.hasAttribute('data-current-aria')));
    });

    // Dashboards: report any drift between the sidebar they build and this list.
    const page = document.documentElement.dataset.page || '';
    if (!page.endsWith('-dashboard') && page !== 'platform-admin') return;
    window.addEventListener('load', () => setTimeout(() => {
      const nav = document.querySelector('.bw-masar-sidebar .bw-masar-nav');
      const role = document.body.dataset.portalRole;
      if (!nav || !roles[role]) return;
      const shown = [...nav.querySelectorAll('.bw-masar-item')].map(item => item.querySelector('span')?.textContent.trim());
      const expected = items(role).map(item => item.label);
      if (shown.join('|') !== expected.join('|')) console.warn('Sidebar differs from the shared list in role-navigation.js', { shown, expected });
    }, 3000));
  });
})();
