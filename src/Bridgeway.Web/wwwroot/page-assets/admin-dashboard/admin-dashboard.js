// Show header creation actions only in their relevant college views.
document.addEventListener('DOMContentLoaded',()=>{
  const header=document.querySelector('.bw-page-header');
  const student=header.querySelector('[data-open-modal="registerStudentModal"]');
  const supervisor=header.querySelector('[data-open-modal="addSupervisorModal"]');
  const update=tab=>{student.hidden=tab!=='tab-overview';supervisor.hidden=tab!=='tab-overview';};
  document.addEventListener('click',event=>{const button=event.target.closest('.bw-masar-nav [data-tab]');if(button)update(button.dataset.tab);});
  update(location.hash.slice(1)||'tab-overview');
});
// Explicit handlers keep HTML presentation-only and preserve native event semantics.
(function () {
  document.querySelectorAll('[data-onclick="querySelector--1"]').forEach(element => {
    element.onclick = function(event) { document.querySelector('[data-tab=\'tab-users\']')?.click(); };
  });
  document.querySelectorAll('[data-onclick="querySelector--2"]').forEach(element => {
    element.onclick = function(event) { document.querySelector('[data-tab=\'tab-students\']')?.click(); };
  });
  document.querySelectorAll('[data-onclick="querySelector--3"]').forEach(element => {
    element.onclick = function(event) { document.querySelector('[data-tab=\'tab-companies\']')?.click(); };
  });
  document.querySelectorAll('[data-onclick="querySelector--4"]').forEach(element => {
    element.onclick = function(event) { document.querySelector('[data-tab=\'tab-supervisors\']')?.click(); };
  });
  document.querySelectorAll('[data-onclick="querySelector--5"]').forEach(element => {
    element.onclick = function(event) { document.querySelector('[data-tab=\'tab-posts\']')?.click(); };
  });
  document.querySelectorAll('[data-onclick="querySelector--6"]').forEach(element => {
    element.onclick = function(event) { document.querySelector('[data-tab=\'tab-approved\']')?.click(); };
  });
  document.querySelectorAll('[data-onclick="switchTab-tab-students-7"]').forEach(element => {
    element.onclick = function(event) { window.switchTab('tab-students') };
  });
  document.querySelectorAll('[data-onclick="switchTab-tab-supervisors-8"]').forEach(element => {
    element.onclick = function(event) { window.switchTab('tab-supervisors') };
  });
  document.querySelectorAll('[data-onclick="switchTab-tab-approved-9"]').forEach(element => {
    element.onclick = function(event) { window.switchTab('tab-approved') };
  });
})();

(() => {
  'use strict';

  // Mount after portal.js has passed its legacy directory initializer.
  document.addEventListener('DOMContentLoaded', () => {
    const template = document.querySelector('[data-college-students-body]');
    template.replaceWith(template.content);
    const bodies = {
      students: document.getElementById('adminStudentsTableBody'),
      supervisors: document.querySelector('#tab-supervisors tbody'),
      users: document.querySelector('#tab-users tbody')
    };
    const api = window.BridgewayApi;
    const name = api?.user()?.name;
    if (name) {
      document.getElementById('portalAccountName').textContent = name;
      document.getElementById('portalInitials').textContent = name.trim().split(/\s+/).slice(0, 2).map(word => word[0]).join('').toUpperCase();
    }
    function collegePath() {
      const college = api?.user()?.organizationId;
      if (!college) throw new Error('Your signed-in college could not be determined.');
      return '/api/colleges/' + encodeURIComponent(college);
    }
    const E = (tag, value, classes) => {
      const node = document.createElement(tag);
      if (value != null) node.textContent = value;
      if (classes) node.className = classes;
      return node;
    };
    let students = [], supervisors = [], loadVersion = 0;
    function syncDirectoryBadges() {
      for (const [panel, body] of Object.entries(bodies)) {
        const count = [...body.rows].filter(row => !row.hidden).length;
        for (const badge of document.querySelectorAll(`[data-tab="tab-${panel}"] .bw-tab-badge`)) {
          badge.textContent = count;
        }
        if (panel === 'users') {
          document.querySelector('#tab-users .bw-badge').textContent = count + ' College accounts';
        }
      }
    }
    // Directory search sets row visibility after the API render.
    const badgeObserver = new MutationObserver(syncDirectoryBadges);
    for (const body of Object.values(bodies)) {
      badgeObserver.observe(body, { childList: true, subtree: true, attributes: true, attributeFilter: ['hidden'] });
    }
    syncDirectoryBadges();
    function supervisorOptions() {
      const active = supervisors.filter(supervisor => supervisor.status === 'Active');
      const names = new Map();
      for (const { fullName } of active) names.set(fullName, (names.get(fullName) || 0) + 1);
      return active.map(({ supervisorId, fullName, email }) => [
        supervisorId, names.get(fullName) > 1 ? fullName + ' (' + email + ')' : fullName
      ]);
    }
    const setStatus = (userId, status) => api.put('/api/accounts/' + encodeURIComponent(userId) + '/status', { status });
    const assign = (studentId, supervisorId) => api.put('/api/students/' + encodeURIComponent(studentId) + '/supervisor', { supervisorId });

    function rowFor(account, cells) {
      const row = E('tr');
      row.dataset.accountId = account.userId;
      for (const value of cells) {
        const cell = E('td');
        if (value instanceof Node) cell.append(value);
        else cell.textContent = value ?? '';
        row.append(cell);
      }
      return row;
    }
    function statusBadge(status) {
      return E('span', status, 'bw-badge ' + (status === 'Suspended' ? 'bw-badge-danger' : 'bw-badge-success'));
    }
    function identity(account, student) {
      const info = E('div', null, 'managed-account-identity');
      const name = E('strong', account.fullName);
      name.dataset.style = 's16';
      name.dataset.presentation = 'font-weight font-weight-700';
      const email = E('small', account.email);
      email.dataset.style = 's17';
      info.append(name, email);
      if (student) {
        const number = E('span', account.studentNumber);
        number.hidden = true;
        info.append(number);
      }
      if (account.status === 'Suspended') info.append(statusBadge(account.status));
      return info;
    }
    function showActionError(error) {
      window.showPortalToast(error.message, 'bi-exclamation-circle text-danger');
    }
    function assignmentControl(student) {
      const wrap = E('div');
      wrap.dataset.style = 's18';
      const select = E('select', null, 'bw-select');
      select.dataset.style = 's19';
      select.setAttribute('aria-label', 'Assigned supervisor for ' + student.fullName);
      const current = student.supervisorId || '';
      select.append(new Option('Unassigned', ''));
      for (const [id, label] of supervisorOptions()) select.append(new Option(label, id));
      if (current && ![...select.options].some(option => option.value === current)) {
        select.append(new Option(student.supervisorName || 'Current supervisor', current));
      }
      select.value = current;
      select.addEventListener('change', async () => {
        select.disabled = true;
        try {
          await assign(student.studentId, select.value || null);
          window.showPortalToast('Supervisor assignment updated.');
          await refresh();
        } catch (error) {
          select.value = current;
          showActionError(error);
        } finally {
          select.disabled = false;
        }
      });
      wrap.append(select);
      return wrap;
    }
    function actions(type, account) {
      const controls = E('div', null, 'managed-account-row-actions');
      const edit = E('button', 'Edit details', 'bw-tag-btn');
      edit.type = 'button';
      edit.addEventListener('click', () => window.BridgewayAccountEditor.open(type, account));
      const suspending = account.status !== 'Suspended';
      const action = suspending ? 'Suspend' : 'Reactivate';
      const status = E('button', action, 'bw-tag-btn' + (suspending ? ' text-danger' : ''));
      status.type = 'button';
      status.dataset.confirmation = 'custom';
      status.addEventListener('click', async () => {
        const confirmed = await window.BridgewayUX.confirmAction({
          title: action + ' this account?',
          message: suspending ? account.fullName + ' will lose access.' : account.fullName + ' will regain access.',
          action
        });
        if (!confirmed || !status.isConnected) return;
        status.disabled = edit.disabled = true;
        try {
          await setStatus(account.userId, suspending ? 'Suspended' : 'Active');
          window.showPortalToast(suspending ? 'Account suspended.' : 'Account reactivated.');
          await refresh();
        } catch (error) {
          showActionError(error);
        } finally {
          status.disabled = edit.disabled = false;
        }
      });
      controls.append(edit, status);
      return controls;
    }
    function render(message) {
      bodies.students.replaceChildren(...students.map(student => rowFor(student, [
        identity(student, true), student.department, student.gpa?.toFixed(2), student.faculty,
        assignmentControl(student), actions('student', student)
      ])));
      bodies.supervisors.replaceChildren(...supervisors.map(supervisor => rowFor(supervisor, [
        identity(supervisor, false), supervisor.department, supervisor.faculty,
        E('span', supervisor.studentCount + (supervisor.studentCount === 1 ? ' student' : ' students'), 'bw-badge bw-badge-blue'),
        actions('supervisor', supervisor)
      ])));
      const users = [
        ...students.map(account => [account, 'Student']),
        ...supervisors.map(account => [account, 'Academic supervisor'])
      ];
      bodies.users.replaceChildren(...users.map(([account, role]) => rowFor(account, [
        account.fullName, E('strong', account.email), role, account.faculty, statusBadge(account.status)
      ])));
      for (const [panel, metric, count, emptyMessage] of [
        ['students', 2, students.length, 'No students registered yet.'],
        ['supervisors', 4, supervisors.length, 'No academic supervisors added yet.'],
        ['users', 1, users.length, 'No student or supervisor accounts yet.']
      ]) {
        const empty = document.getElementById('tab-' + panel + '-empty');
        if (empty) {
          empty.textContent = message || (count ? 'No matching ' + (panel === 'users' ? 'college users' : panel) + '. Clear the search to return to the directory.' : emptyMessage);
          empty.setAttribute('role', 'status');
        }
        const value = document.querySelector('[data-onclick="querySelector--' + metric + '"] .bw-kpi-value');
        if (value) value.textContent = message ? '—' : count;
      }
      syncDirectoryBadges();
    }
    async function refresh() {
      const version = ++loadVersion;
      try {
        const path = collegePath();
        const [studentRows, supervisorRows] = await Promise.all([api.get(path + '/students'), api.get(path + '/supervisors')]);
        if (version === loadVersion) {
          students = studentRows;
          supervisors = supervisorRows;
          render();
        }
        return [...studentRows, ...supervisorRows];
      } catch (error) {
        if (version === loadVersion) {
          students = [];
          supervisors = [];
          render(error.message + ' Reload the page to try again.');
        }
        return [];
      }
    }
    window.BridgewayCollegeDirectory = { collegePath, refresh, supervisorOptions, setStatus, assign };
    const ready = refresh();
    const open = type => ready.then(() => window.BridgewayAccountEditor.open(type));
    document.addEventListener('click', event => {
      const button = event.target.closest('[data-open-modal="registerStudentModal"],[data-open-modal="addSupervisorModal"]');
      if (!button) return;
      event.preventDefault();
      event.stopImmediatePropagation();
      open(button.dataset.openModal === 'registerStudentModal' ? 'student' : 'supervisor');
    }, true);
    if (new URLSearchParams(location.search).get('create') === 'student') open('student');
  });
})();


/* Published listings and availability scoped to the signed-in college. */
document.addEventListener('DOMContentLoaded', () => setTimeout(() => {
  const api = window.BridgewayApi;
  const C = window.BridgewayCycle;
  const user = api?.user();
  const template = document.getElementById('collegeListingsTemplate');
  if (!C || !template || user?.role !== 'CollegeAdmin') return;
  // Mount after the shared workspace's legacy listing initializer.
  template.replaceWith(template.content);
  const { E, A, B } = C;
  const body = document.getElementById('collegeListingsBody');
  const message = document.getElementById('collegeListingsState');
  const search = document.getElementById('tab-posts-search');
  const panel = document.getElementById('tab-posts');
  const base = '/api/colleges/' + encodeURIComponent(user.organizationId) + '/listings';
  const date = value => value ? C.date(value) : '—';
  let listings = [];
  let loading = false;
  let loadError = '';
  let loadVersion = 0;
  const changing = new Set();

  function details(listing) {
    const content = C.section(listing.title, [listing.companyName, listing.city, listing.workplaceMode].filter(Boolean).join(' · '));
    content.classList.add('college-internship-detail');
    const facts = E('dl', null, 'college-internship-facts');
    for (const [label, value] of [['Capacity', listing.capacity], ['Application deadline', date(listing.applicationDeadline)],
      ['Duration', listing.schedule.length + ' weeks'], ['Planned hours', listing.totalHours]]) {
      facts.append(A(E('div'), E('dt', label), E('dd', value)));
    }
    content.append(facts, E('h3', 'About this internship'), E('p', listing.description));
    for (const [label, items] of [['Skills', listing.skills], ['Prerequisites', listing.prerequisites],
      ['Application questions', listing.questions], ['Weekly schedule', listing.schedule.map(week => `Week ${week.weekNumber} · ${week.title} · ${week.allocatedHours} hours`)]]) {
      if (items?.length) content.append(E('h3', label), A(E('ul'), ...items.map(item => E('li', item))));
    }
    C.dialog('Internship details', content).classList.add('college-internship-dialog');
  }

  async function toggle(listing, button) {
    if (changing.has(listing.listingId)) return;
    changing.add(listing.listingId);
    button.disabled = true;
    const paused = !listing.pausedForCollege;
    try {
      if (paused && !await window.confirmPartnershipPause(
        `Pause “${listing.title}” for your college’s students only? Existing applications and training are retained.`,
        'Pause listing for your college?', 'Pause for my college')) return;
      const result = await api.put(`${base}/${encodeURIComponent(listing.listingId)}/availability`,
        { paused, rowVersion: listing.rowVersion });
      await load();
      C.say(result?.message || (paused ? 'Listing paused for your college.' : 'Listing resumed for your college.'));
    } catch (error) {
      if (error.status === 409 || error.code === 'conflict' || error.status === 404) await load();
      message.textContent = error.message;
      C.say(error.message);
    } finally {
      changing.delete(listing.listingId);
      button.disabled = false;
      body.querySelectorAll('[data-college-listing-toggle]').forEach(control => {
        if (control.closest('tr').dataset.listingId === listing.listingId) control.disabled = false;
      });
    }
  }

  function render() {
    body.replaceChildren();
    if (loading) {
      message.textContent = 'Loading listings…';
      return;
    }
    if (loadError) {
      message.replaceChildren(loadError, ' ', B('Retry', load));
      return;
    }
    const query = search.value.trim().toLowerCase();
    const matches = listings.filter(listing => `${listing.title} ${listing.companyName} ${listing.city}`.toLowerCase().includes(query));
    for (const listing of matches) {
      const row = E('tr');
      row.dataset.listingId = listing.listingId;
      for (const value of [listing.title, listing.companyName, listing.capacity, date(listing.applicationDeadline)]) row.append(E('td', value));
      const paused = listing.pausedForCollege;
      const status = E('span', paused ? 'Paused for your college' : 'Available', 'bw-badge ' + (paused ? 'bw-badge-danger' : 'bw-badge-success'));
      status.dataset.collegeListingStatus = '';
      const view = B('View details', () => details(listing));
      view.className = 'bw-tag-btn college-listing-details';
      const button = B(paused ? 'Resume' : 'Pause', () => toggle(listing, button));
      button.className = 'bw-tag-btn';
      button.dataset.collegeListingToggle = '';
      button.dataset.confirmation = 'custom';
      button.disabled = changing.has(listing.listingId);
      button.setAttribute('aria-label', `${button.textContent} ${listing.title} for your college`);
      row.append(A(E('td'), status), A(E('td'), A(E('div', null, 'managed-account-row-actions'), view, button)));
      body.append(row);
    }
    message.textContent = matches.length ? `${matches.length} of ${listings.length} listings`
      : query ? 'No listings match your search.' : 'No published listings are available.';
  }

  async function load() {
    const version = ++loadVersion;
    loading = true;
    loadError = '';
    panel.setAttribute('aria-busy', 'true');
    render();
    try {
      const items = await api.get(base);
      if (version === loadVersion) listings = items;
    } catch (error) {
      if (version === loadVersion) {
        listings = [];
        loadError = error.message;
      }
    } finally {
      if (version === loadVersion) {
        loading = false;
        panel.removeAttribute('aria-busy');
        render();
      }
    }
  }

  search.addEventListener('input', render);
  document.querySelector('[data-tab="tab-posts"]')?.addEventListener('click', load);
  load();
}, 0));
