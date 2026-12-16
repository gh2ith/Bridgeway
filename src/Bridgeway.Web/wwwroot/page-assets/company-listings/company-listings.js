document.addEventListener('DOMContentLoaded', () => {
  const root = document.getElementById('companyListingsPage');
  if (!root) return;

  const api = window.BridgewayApi;
  const collection = '/api/listings';
  const pageSize = 10;
  const dateFormat = new Intl.DateTimeFormat('en-GB', { dateStyle: 'medium', timeZone: 'UTC' });
  let submittedId = new URLSearchParams(location.search).get('submitted');
  let listings = [];
  let page = 1;
  let loading = false;
  let deleting = false;

  function element(tag, text, className) {
    const node = document.createElement(tag);
    if (text != null) node.textContent = text;
    if (className) node.className = className;
    return node;
  }

  function button(label, className, action) {
    const control = element('button', label, className);
    control.type = 'button';
    control.addEventListener('click', action);
    return control;
  }

  function icon(name) {
    const glyph = element('i', null, `bi bi-${name}`);
    glyph.setAttribute('aria-hidden', 'true');
    return glyph;
  }

  document.querySelector('.portal-notifications')?.remove();
  const accountName = document.getElementById('portalAccountName').textContent.trim();
  document.getElementById('portalInitials').textContent = accountName.split(/\s+/).slice(0, 2)
    .map(word => Array.from(word)[0]).join('').toUpperCase();

  const panel = element('section', null, 'cycle-section publication-review-desk company-publications');
  const heading = element('header', null, 'company-listing-heading');
  const copy = element('div');
  copy.append(element('h1', 'Internship listings'), element('p', 'Track your listings and their publication status.', 'cycle-muted'));
  heading.append(copy);

  const statuses = ['All', 'Published', 'Pending review', 'Paused', 'Rejected'];
  const filter = { value: 'All' };
  const filterBar = element('div', null, 'company-publication-filter');
  filterBar.setAttribute('role', 'group');
  filterBar.setAttribute('aria-label', 'Filter by publication status');
  const filterButtons = new Map();
  for (const status of statuses) {
    const option = button('', 'listing-filter', () => {
      if (filter.value === status) return;
      filter.value = status;
      page = 1;
      render();
    });
    option.dataset.status = status;
    option.append(element('span', status), element('span', '0', 'listing-filter-count'));
    filterButtons.set(status, option);
    filterBar.append(option);
  }
  filterBar.hidden = true;

  const notice = element('p', '', 'cycle-muted');
  notice.setAttribute('role', 'status');
  const error = element('p', '', 'cycle-form-error');
  error.setAttribute('role', 'alert');
  const retry = button('Reload listings', 'cycle-button', () => loadListings());
  retry.hidden = true;
  const list = element('div', null, 'publication-table-wrap cycle-publications is-company-posts');
  list.tabIndex = -1;
  const pager = element('nav', null, 'product-pagination publication-pagination');
  pager.setAttribute('aria-label', 'Listing pages');
  pager.hidden = true;
  const pageSummary = element('span', '', 'product-pagination__summary');
  const actions = element('span', null, 'product-pagination__actions');
  const previous = button('Previous', 'product-pagination__button', () => changePage(-1));
  const next = button('Next', 'product-pagination__button', () => changePage(1));
  actions.append(previous, next);
  pager.append(pageSummary, actions);
  panel.append(heading, filterBar, notice, error, retry, list, pager);
  root.append(panel);

  function fact(label, value) {
    const item = element('div');
    const detail = element('dd');
    detail.append(value);
    item.append(element('dt', label), detail);
    return item;
  }

  function closeMenus(except) {
    for (const menu of list.querySelectorAll('details[open]')) {
      if (menu !== except) menu.open = false;
    }
  }

  function card(listing) {
    const article = element('article', null, 'company-post-card');
    article.dataset.listingId = listing.listingId;
    const header = element('header', null, 'company-post-card-heading');
    const tone = { Published: 'is-good', 'Pending review': 'is-wait', Rejected: 'is-danger', Paused: 'is-paused' }[listing.status] || '';
    const badge = element('span', listing.status, `cycle-status ${tone}`);
    const editUrl = `/Company/PostInternship?listing=${encodeURIComponent(listing.listingId)}`;
    const menu = element('details', null, 'publication-menu cycle-post-menu');
    const trigger = element('summary');
    trigger.setAttribute('aria-label', `Actions for ${listing.title}`);
    trigger.append(icon('three-dots'));
    const options = element('div', null, 'publication-menu-options cycle-post-menu-options');
    const edit = element('a', 'Edit listing', 'cycle-button');
    edit.href = editUrl;
    const remove = button('Delete listing', 'cycle-button is-danger publication-delete-action', () => deleteListing(listing, trigger, remove));
    remove.dataset.confirmation = 'custom';
    remove.setAttribute('aria-haspopup', 'dialog');
    options.append(edit, remove);
    menu.append(trigger, options);
    menu.addEventListener('toggle', () => { if (menu.open) closeMenus(menu); });
    menu.addEventListener('keydown', event => {
      if (event.key !== 'Escape' || !menu.open) return;
      event.stopPropagation();
      menu.open = false;
      trigger.focus();
    });
    header.append(badge, menu);

    const title = element('h3');
    const titleLink = element('a', listing.title, 'company-post-title');
    titleLink.href = editUrl;
    title.append(titleLink);
    const workplace = element('p', null, 'company-post-card-location');
    workplace.append(icon('geo-alt'), element('span', `${listing.city} · ${listing.workplaceMode}`));
    const skills = element('div', null, 'company-post-card-skills');
    skills.setAttribute('aria-label', 'Skills');
    for (const skill of listing.skills.slice(0, 3)) skills.append(element('span', skill));
    if (listing.skills.length > 3) skills.append(element('span', `+${listing.skills.length - 3} more`));
    const deadline = element('time', dateFormat.format(new Date(`${listing.applicationDeadline}T00:00:00Z`)));
    deadline.dateTime = listing.applicationDeadline;
    const facts = element('dl', null, 'company-post-card-facts');
    facts.append(fact('Open places', String(listing.capacity)), fact('Deadline', deadline),
      fact('Training hours', String(listing.totalHours)));
    article.append(header, title, workplace, element('p', listing.description, 'company-post-card-description'), skills);
    if (['Rejected', 'Paused'].includes(listing.status) && listing.decisionReason) {
      const reason = element('div', null, `company-post-card-review is-${listing.status.toLowerCase()}`);
      const label = element('strong');
      label.append(icon(listing.status === 'Rejected' ? 'x-circle' : 'pause-circle'),
        element('span', listing.status === 'Rejected' ? 'Reason for rejection' : 'Reason for pause'));
      reason.append(label, element('p', listing.decisionReason));
      if (listing.status === 'Rejected') {
        const fix = element('a', 'Edit and resubmit', 'company-post-card-review-action');
        fix.href = editUrl;
        reason.append(fix);
      }
      article.append(reason);
    }
    article.append(facts);
    return article;
  }

  function render() {
    const matches = filter.value === 'All' ? listings : listings.filter(listing => listing.status === filter.value);
    for (const [status, option] of filterButtons) {
      const count = status === 'All' ? listings.length : listings.filter(listing => listing.status === status).length;
      option.lastChild.textContent = String(count);
      option.setAttribute('aria-pressed', String(status === filter.value));
      option.hidden = status !== 'All' && status !== filter.value && count === 0;
    }
    const pages = Math.max(1, Math.ceil(matches.length / pageSize));
    page = Math.min(page, pages);
    const start = (page - 1) * pageSize;
    list.replaceChildren(...matches.slice(start, start + pageSize).map(card));
    filterBar.hidden = listings.length === 0;
    pager.hidden = pages === 1;
    previous.disabled = page === 1;
    next.disabled = page === pages;
    pageSummary.textContent = `Showing ${start + 1} to ${Math.min(start + pageSize, matches.length)} of ${matches.length}`;
    if (!matches.length) {
      const empty = element('div', null, 'publication-empty');
      empty.append(icon('briefcase'), element('strong', listings.length ? 'No listings with this status' : 'No internships posted yet'),
        element('p', listings.length ? 'Choose another status to see your other listings.' : 'Listings you post appear here with their publication status.', 'cycle-muted'));
      if (listings.length) empty.append(button('Show all listings', 'cycle-button', () => { filter.value = 'All'; page = 1; render(); }));
      list.append(empty);
    }
  }

  function changePage(delta) {
    page += delta;
    render();
    list.scrollIntoView({ block: 'nearest' });
  }

  async function loadListings({ preserveError = false } = {}) {
    if (loading) return;
    loading = true;
    retry.hidden = true;
    if (!preserveError) error.textContent = '';
    list.setAttribute('aria-busy', 'true');
    try {
      if (!api) throw new Error('The listings service is unavailable. Reload the page to try again.');
      const results = await api.get(collection);
      if (!Array.isArray(results)) throw new Error('The server did not return your listings. Try again.');
      listings = results;
      render();
      if (submittedId && listings.some(listing => listing.listingId === submittedId)) {
        notice.textContent = 'Internship submitted for Platform Admin approval.';
        submittedId = null;
        const url = new URL(location.href);
        url.searchParams.delete('submitted');
        history.replaceState(history.state, '', url);
      } else if (notice.textContent === 'Loading internships…') {
        notice.textContent = '';
      }
    } catch (failure) {
      if (notice.textContent === 'Loading internships…') notice.textContent = '';
      error.textContent = preserveError ? `${error.textContent} Could not refresh listings. ${failure.message}` : failure.message;
      retry.hidden = !api;
    } finally {
      list.removeAttribute('aria-busy');
      loading = false;
    }
  }

  async function deleteListing(listing, trigger, control) {
    if (deleting || loading) return;
    deleting = true;
    error.textContent = '';
    let changed = false;
    try {
      const confirmed = await window.BridgewayUX.confirmAction({
        title: 'Delete this internship?',
        message: `${listing.title} will be removed from your listings. Existing applications and training will be kept.`,
        action: 'Delete listing'
      });
      if (!confirmed) return;
      control.disabled = true;
      if (await api.request('DELETE', `${collection}/${encodeURIComponent(listing.listingId)}`) !== true) {
        throw new Error('The server did not confirm the deletion. Reload your listings before retrying.');
      }
      listings = listings.filter(item => item.listingId !== listing.listingId);
      notice.textContent = 'Internship deleted.';
      render();
      changed = true;
      await loadListings();
    } catch (failure) {
      error.textContent = failure.message;
      if (failure.code === 'conflict') {
        error.textContent += ' The listing changed. Refreshing your listings.';
        await loadListings({ preserveError: true });
      }
    } finally {
      deleting = false;
      control.disabled = false;
      if (changed || !trigger.isConnected) (filterBar.hidden ? list : filterButtons.get(filter.value)).focus();
      else if (trigger.parentElement.open) control.focus();
      else trigger.focus();
    }
  }

  document.addEventListener('click', event => {
    for (const menu of list.querySelectorAll('details[open]')) {
      if (!menu.contains(event.target)) menu.open = false;
    }
  });
  notice.textContent = 'Loading internships…';
  loadListings();
});
