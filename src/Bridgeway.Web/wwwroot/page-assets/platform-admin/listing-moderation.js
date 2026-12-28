/* Platform publication decisions use the server's listing revisions and transitions. */
document.addEventListener('DOMContentLoaded', () => {
  'use strict';
  const api = window.BridgewayApi;
  const C = window.BridgewayCycle;
  const panel = document.getElementById('platform-publications');
  if (!C || !panel || api?.user()?.role !== 'PlatformAdmin') return;

  const { E, A, B, field, select } = C;
  const base = '/api/moderation/listings';
  const transitions = {
    'Pending review': [['Published', 'Publish'], ['Rejected', 'Reject']],
    Published: [['Paused', 'Pause']],
    Paused: [['Published', 'Resume']]
  };
  const options = [['', 'All listings'], 'Pending review', 'Published', 'Paused', 'Rejected'];
  const status = select('Publication status', options, 'Pending review');
  const search = field('Search listings', '', 'search');
  search.input.placeholder = 'Role, company, or skill';
  const body = E('tbody');
  const headings = ['Internship', 'Company', 'Status', 'Content revision', 'Actions'];
  const table = A(E('table', null, 'bw-table publication-table'),
    A(E('thead'), A(E('tr'), ...headings.map(label => Object.assign(E('th', label), { scope: 'col' })))), body);
  const message = E('p', '', 'publication-result');
  message.setAttribute('role', 'status');
  const desk = C.section('Listing review desk', 'Review company listings and manage their publication.');
  desk.classList.add('publication-review-desk');
  desk.append(A(E('div', null, 'publication-toolbar'), status.wrap, search.wrap),
    A(E('div', null, 'publication-table-wrap'), table), A(E('footer', null, 'publication-table-footer'), message));
  // Keep the existing tab and navigation created by the shared workspace.
  panel.replaceChildren(desk);

  let listings = [];
  let loadVersion = 0;
  let loading = false;
  let loadError = '';

  function listingDetails(listing) {
    const content = E('article', null, 'listing-review');
    const meta = A(E('div', null, 'review-meta'), C.status(listing.status),
      E('span', 'Content revision ' + listing.contentRevision));
    content.append(meta, E('h3', listing.title), E('p', listing.companyName, 'review-company'));

    const facts = E('dl', null, 'review-facts');
    const values = [
      ['Category', listing.categoryLabel || listing.category], ['Location', listing.city],
      ['Workplace', listing.workplaceMode], ['Capacity', listing.capacity],
      ['Deadline', listing.applicationDeadline ? C.date(listing.applicationDeadline) : '—'],
      ['Planned hours', listing.totalHours], ['Schedule duration', listing.schedule.length + (listing.schedule.length === 1 ? ' week' : ' weeks')]
    ];
    for (const [label, value] of values) facts.append(A(E('div'), E('dt', label), E('dd', value)));
    content.append(facts);

    function addSection(title, body) {
      content.append(A(E('section'), E('h4', title), body));
    }
    if (listing.decisionReason) addSection('Latest decision reason', E('p', listing.decisionReason));
    addSection('Description', E('p', listing.description));
    const colleges = listing.colleges?.map(c => c.partnershipActive === false ? c.name + ' (partnership paused)' : c.name);
    for (const [label, items, tag, style] of [
      ['Skills', listing.skills, 'ul', 'review-skills'],
      ['Prerequisites', listing.prerequisites, 'ul'],
      ['Target colleges', colleges, 'ul'],
      ['Application questions', listing.questions, 'ol']
    ]) {
      if (items?.length) addSection(label, A(E(tag, null, style), ...items.map(item => E('li', item))));
    }
    if (listing.schedule.length) {
      const weeks = E('ol', null, 'review-weeks');
      for (const week of listing.schedule) {
        weeks.append(A(E('li'), E('strong', 'Week ' + week.weekNumber), E('span', week.title),
          E('span', week.allocatedHours + (week.allocatedHours === 1 ? ' hour' : ' hours'))));
      }
      addSection('Weekly schedule', weeks);
    }
    return content;
  }

  function review(listing) {
    const content = listingDetails(listing);
    const actions = E('div', null, 'cycle-actions');
    const dialog = C.dialog('Listing details', content);
    dialog.classList.add('listing-review-dialog');
    content.tabIndex = 0;
    content.setAttribute('aria-label', listing.title);
    for (const [decision, label] of transitions[listing.status] || []) {
      const button = B(label, () => { dialog.close(); moderate(listing, decision, label); }, decision === 'Published');
      button.dataset.confirmation = 'custom';
      actions.append(button);
    }
    if (actions.childElementCount) dialog.append(actions);
  }

  function moderate(listing, decision, label) {
    const requiresReason = decision !== 'Published';
    const form = E('form', null, 'cycle-form');
    const reason = field('Reason', '', 'textarea');
    reason.input.required = true;
    reason.input.maxLength = 2000;
    const error = E('p', '', 'cycle-form-error');
    error.setAttribute('role', 'alert');
    const save = E('button', label + ' listing', 'cycle-button is-primary');
    save.type = 'submit';
    save.dataset.confirmation = 'custom';
    const latest = E('div');
    form.append(E('p', `${listing.title} · ${listing.companyName}`),
      ...(requiresReason ? [reason.wrap] : []), error, latest, save);
    const dialog = C.dialog(label + ' this listing?', form);
    let available = true;
    let rowVersion = listing.rowVersion;
    form.addEventListener('submit', async event => {
      event.preventDefault();
      if (save.disabled) return;
      const value = requiresReason ? reason.input.value.trim() : null;
      if (requiresReason && !value) {
        error.textContent = 'Enter a reason.';
        reason.input.focus();
        return;
      }
      save.disabled = true;
      error.textContent = '';
      try {
        const result = await api.put(base + '/' + encodeURIComponent(listing.listingId), { decision, reason: value, rowVersion });
        form.dataset.committed = 'true';
        dialog.close();
        await load();
        C.say(result?.message || `Listing ${decision.toLowerCase()}.`);
      } catch (problem) {
        error.textContent = problem.message;
        if (problem.status === 409 || problem.code === 'conflict') {
          await load();
          const current = listings.find(item => item.listingId === listing.listingId);
          available = Boolean(current && transitions[current.status]?.some(([next]) => next === decision));
          if (current) {
            rowVersion = current.rowVersion;
            latest.replaceChildren(E('h3', 'Latest listing details'), listingDetails(current));
          }
        }
      } finally {
        save.disabled = !available;
      }
    });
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
    const query = search.input.value.trim().toLowerCase();
    const matches = listings.filter(item => [item.title, item.companyName, ...(item.skills || [])].join(' ').toLowerCase().includes(query));
    for (const listing of matches) {
      const view = B('View', () => review(listing));
      view.setAttribute('aria-label', 'View ' + listing.title);
      // portal-usability.js folds these into one "⋯" row menu.
      const actions = A(E('div', null, 'managed-account-row-actions'), view);
      for (const [decision, label] of transitions[listing.status] || []) {
        const button = B(label, () => moderate(listing, decision, label), decision === 'Published');
        button.dataset.confirmation = 'custom';
        actions.append(button);
      }
      const row = A(E('tr'), E('td', listing.title), E('td', listing.companyName), A(E('td'), C.status(listing.status)),
        E('td', listing.contentRevision), A(E('td'), actions));
      [...row.cells].forEach((cell, index) => { cell.dataset.label = headings[index]; });
      body.append(row);
    }
    message.textContent = matches.length ? (matches.length < listings.length ? `${matches.length} of ${listings.length} listings` : '')
      : query ? 'No listings match your search.' : 'No listings with this status.';
  }

  async function load() {
    const version = ++loadVersion;
    const filter = status.input.value;
    loading = true;
    loadError = '';
    desk.setAttribute('aria-busy', 'true');
    render();
    try {
      const items = await api.get(base + (filter ? '?status=' + encodeURIComponent(filter) : ''));
      if (version === loadVersion) listings = items;
    } catch (error) {
      if (version === loadVersion) {
        listings = [];
        loadError = error.message;
      }
    } finally {
      if (version === loadVersion) {
        loading = false;
        desk.removeAttribute('aria-busy');
        render();
      }
    }
  }

  search.input.addEventListener('input', render);
  status.input.addEventListener('change', load);
  document.querySelector('[data-tab="platform-publications"]')?.addEventListener('click', load);
  if (location.hash === '#platform-publications') window.switchTab('platform-publications');
  else load();
});
