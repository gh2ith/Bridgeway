/* Student opportunities: searchable list and optional tactile flip-card deck. */
(() => {
  'use strict';
  // Each field has its own icon and colour, in the list and on the flip cards.
  const FIELDS = {
    software: ['code-slash', '#1d52ce'], cloud: ['cloud', '#086c72'], cybersecurity: ['shield-lock', '#6b35c9'],
    data: ['bar-chart', '#0b7048'], mobile: ['phone', '#a8430c'], other: ['briefcase', '#475a78']
  };
  const fieldOf = listing => FIELDS[listing.category] || FIELDS.other;
  /* Whole days until the last day to apply; null when there is no deadline. */
  function daysLeft(listing) {
    const [year, month, day] = String(listing.applicationDeadline || '').slice(0, 10).split('-').map(Number);
    if (!year || !month || !day) return null;
    const now = new Date();
    return Math.round((Date.UTC(year, month - 1, day) - Date.UTC(now.getFullYear(), now.getMonth(), now.getDate())) / 864e5);
  }
  const closesSoon = listing => {const days = daysLeft(listing);return days !== null && days >= 0 && days <= 7;};
  function fieldIcon(listing) {
    const icon = document.createElement('i');
    icon.className = 'bi bi-' + fieldOf(listing)[0];
    icon.setAttribute('aria-hidden', 'true');
    return icon;
  }
  window.BridgewayOpportunityDeck = (host, {C, applicationFor, applyAction, loadListing}) => {
    const {E, A, B} = C;
    host.className = 'opportunity-listings';
    const catalog = E('section', null, 'role-catalog');
    catalog.setAttribute('aria-label', 'Listed internship opportunities');
    const grid = E('div', null, 'role-catalog-grid');
    const count = E('p', '', 'opportunity-result-count');
    count.setAttribute('role', 'status');
    count.setAttribute('aria-live', 'polite');
    const search = E('input');
    search.type = 'search';
    search.placeholder = 'Role, company, or skill';
    search.id = 'opportunitySearch';
    const searchIcon = E('i', null, 'bi bi-search');searchIcon.setAttribute('aria-hidden', 'true');
    const searchControl = A(E('div', null, 'opportunity-search-control'), searchIcon, search);
    const searchField = A(E('label', null, 'opportunity-filter opportunity-filter--search'), E('span', 'Search opportunities'), searchControl);
    const company = E('select');
    company.id = 'opportunityCompany';
    const companyField = A(E('label', null, 'opportunity-filter'), E('span', 'Company'), company);
    const category = E('select');
    category.id = 'opportunityCategory';
    const categoryField = A(E('label', null, 'opportunity-filter'), E('span', 'Category'), category);
    const sort = E('select');
    sort.id = 'opportunitySort';
    [['match', 'Best match'], ['title', 'A to Z'], ['deadline', 'Soonest']].forEach(([value, text]) => {
      const option = E('option', text);option.value = value;sort.append(option);
    });
    const sortField = A(E('label', null, 'opportunity-filter'), E('span', 'Sort by'), sort);
    const reset = B('Clear filters', () => {
      search.value = '';company.value = '';category.value = '';visible = 12;renderCatalog();search.focus();
    });
    reset.classList.add('opportunity-clear');
    const listView = B('List', () => setView('list'));
    const flipView = B('Flip cards', () => setView('deck', true));
    const flipViewIcon = E('i', null, 'bi bi-layers');flipViewIcon.setAttribute('aria-hidden', 'true');flipView.prepend(flipViewIcon);
    const viewSwitch = A(E('div', null, 'opportunity-view-toggle'), listView, flipView);
    viewSwitch.setAttribute('role', 'group');viewSwitch.setAttribute('aria-label', 'Choose opportunity view');
    const tools = A(E('div', null, 'opportunity-filters'), searchField, companyField, categoryField, sortField);
    tools.setAttribute('aria-label', 'Filter opportunities');
    const summaryActions = A(E('div', null, 'opportunity-result-actions'), reset, viewSwitch);
    const summary = A(E('div', null, 'opportunity-results'), count, summaryActions);
    const empty = A(E('div', null, 'opportunity-empty'), E('h2'), E('p'));
    const more = B('Load more opportunities', () => {
      const first = visible;visible += 12;renderCatalog();
      grid.children[first]?.querySelector('button')?.focus({preventScroll:true});
    });
    const deck = E('section', null, 'opportunity-flip-view role-gallery');
    deck.setAttribute('aria-label', 'Flip-card opportunity browser');
    const deckHeading = A(E('div', null, 'gallery-heading'), E('span', 'Opportunity cards'), E('span', '', 'gallery-count'));
    const stage = E('div', null, 'gallery-stage'), track = E('div', null, 'gallery-track');
    stage.tabIndex = 0;stage.setAttribute('role', 'region');stage.setAttribute('aria-label', 'Opportunity cards. Use left and right arrows to browse. Press Enter to flip the selected card.');stage.append(track);
    const previous = B('←', () => chooseDeck(deckIndex - 1)), next = B('→', () => chooseDeck(deckIndex + 1));
    previous.setAttribute('aria-label', 'Previous opportunity');next.setAttribute('aria-label', 'Next opportunity');
    const flip = B('See the weekly plan', () => flipCard());flip.setAttribute('aria-pressed', 'false');
    const details = B('View internship', () => deckRoles[deckIndex] && openRole(deckRoles[deckIndex]));details.classList.add('is-primary');
    const deckNavigation = A(E('div', null, 'opportunity-flip-navigation'), previous, flip, next);
    const deckControls = A(E('div', null, 'opportunity-flip-controls'), deckNavigation, details);
    const deckHint = E('p', 'Select the card to flip it. Use the arrows to browse.', 'gallery-hint');
    const announcement = E('p', '', 'gallery-announcement');announcement.setAttribute('role', 'status');announcement.setAttribute('aria-live', 'polite');
    deck.append(deckHeading, stage, deckControls, deckHint, announcement);deck.hidden = true;
    const hasMatch = role => Number.isInteger(role.matchPercent);
    const matchLabel = role => role.matchPercent + '% match';
    function showMatch(parent, role) {
      if (role.matchLocked) {
        const unlock = window.BridgewayPlus.link('Score hidden', 'match-hidden');
        const lock = E('i', null, 'bi bi-lock');lock.setAttribute('aria-hidden', 'true');unlock.prepend(lock);
        unlock.setAttribute('aria-label', `Match score hidden for ${role.title}. See Student Plus`);
        parent.append(unlock);
      }
      if (hasMatch(role)) parent.append(E('span', matchLabel(role), 'opportunity-match'));
    }
    catalog.append(tools, summary, grid, deck, empty, more);host.append(catalog);
    let allRoles = [], visible = 12, deckRoles = [], deckCards = [], deckIndex = 0;
    let currentView = (() => {try{return localStorage.getItem('bridgeway:opportunity-view') === 'deck' ? 'deck' : 'list';}catch{return 'list';}})();
    const date = value => value && Number.isFinite(Date.parse(value)) ? C.date(value) : 'Not specified';
    const locationFor = listing => [listing.city, listing.workplaceMode].filter(Boolean).join(' · ') || 'Location not specified';
    const applicationLabel = record => record.status === 'Pending' ? 'Applied' : `Application ${record.status.toLowerCase()}`;
    function setView(view, moveFocus = false) {
      currentView = view === 'deck' ? 'deck' : 'list';
      try{localStorage.setItem('bridgeway:opportunity-view', currentView);}catch{}
      listView.setAttribute('aria-pressed', String(currentView === 'list'));
      flipView.setAttribute('aria-pressed', String(currentView === 'deck'));
      renderCatalog();
      if(moveFocus && currentView === 'deck' && deckRoles.length)requestAnimationFrame(() => stage.focus({preventScroll:true}));
    }
    function paintDeck() {
      const spacing = Math.min(stage.clientWidth >= 1200 ? 150 : 116, stage.clientWidth * .18);
      deckCards.forEach((card, index) => {
        const distance = index - deckIndex, absolute = Math.abs(distance), near = Math.min(absolute, 2), selected = index === deckIndex;
        card.node.style.transform = `translate3d(calc(-50% + ${distance * spacing}px),${near * 13 - (selected ? 16 : 0)}px,${-near * 50}px) rotateY(${-Math.max(-1, Math.min(1, distance)) * 8}deg) rotateZ(${Math.max(-2, Math.min(2, distance)) * 9}deg) scale(${1 - near * .045})`;
        card.node.style.zIndex = String(20 - Math.round(absolute * 4));card.node.style.opacity = String(Math.max(0, 1 - Math.max(0, absolute - 2) * 2));
        card.node.style.pointerEvents = absolute > 2.2 ? 'none' : 'auto';card.node.classList.toggle('is-selected', selected);card.node.setAttribute('aria-pressed', String(selected));card.node.tabIndex = selected ? 0 : -1;
      });
    }
    function flipCard(forceFront = false) {
      const card = deckCards[deckIndex];if(!card)return;
      card.flipped = forceFront ? false : !card.flipped;card.inner.classList.toggle('is-flipped', card.flipped);
      card.front.setAttribute('aria-hidden', String(card.flipped));card.back.setAttribute('aria-hidden', String(!card.flipped));
      flip.setAttribute('aria-pressed', String(card.flipped));flip.textContent = card.flipped ? 'Back to opportunity' : 'See the weekly plan';
      card.node.setAttribute('aria-label', `${card.flipped ? 'Training plan for' : 'Opportunity'} ${card.listing.title}. ${hasMatch(card.listing) ? matchLabel(card.listing) + '. ' : ''}Press Enter to ${card.flipped ? 'return to the opportunity' : 'see the weekly plan'}.`);
    }
    function chooseDeck(nextIndex) {
      if(!deckRoles.length)return;
      deckIndex = Math.max(0, Math.min(nextIndex, deckRoles.length - 1));
      deckCards.forEach(card => {card.flipped = false;card.inner.classList.remove('is-flipped');card.front.setAttribute('aria-hidden', 'false');card.back.setAttribute('aria-hidden', 'true');});
      flip.textContent = 'See the weekly plan';flip.setAttribute('aria-pressed', 'false');previous.disabled = deckIndex === 0;next.disabled = deckIndex === deckRoles.length - 1;
      deckHeading.lastChild.textContent = `${deckIndex + 1} of ${deckRoles.length}`;announcement.textContent = `${deckRoles[deckIndex].title}, ${deckIndex + 1} of ${deckRoles.length}`;
      deckCards[deckIndex]?.node.setAttribute('aria-label', `Opportunity ${deckRoles[deckIndex].title}. Press Enter to see the weekly plan.`);paintDeck();
    }
    function makeDeckCard(listing, index) {
      const node = E('article', null, 'gallery-card');node.setAttribute('role', 'button');node.setAttribute('aria-label', `Opportunity ${listing.title}. ${hasMatch(listing) ? matchLabel(listing) + '. ' : ''}Select this card to view it.`);node.dataset.family = listing.category;
      node.style.setProperty('--card-color', fieldOf(listing)[1]);
      const inner = E('div', null, 'gallery-card-inner'), front = E('div', null, 'gallery-card-front'), back = E('div', null, 'gallery-card-back');
      const companyName = listing.companyName, mark = E('span', companyName.split(' ').map(value => value[0]).slice(0, 2).join(''), 'gallery-company-mark');
      const header = A(E('header'), mark, E('span', companyName));
      const application = applicationFor(listing);
      if(application)header.append(E('span', applicationLabel(application), 'gallery-card-application'));
      front.append(header);
      const art = E('div', null, 'gallery-art');art.setAttribute('aria-hidden', 'true');for(let n = 0; n < 4; n += 1)art.append(E('span'));art.append(fieldIcon(listing));
      front.append(art, E('p', [listing.categoryLabel || listing.category, listing.matchLocked ? 'Score hidden' : hasMatch(listing) && matchLabel(listing)].filter(Boolean).join(' · '), 'gallery-family'), E('h2', listing.title), E('p', locationFor(listing), 'gallery-location'));
      const tags = E('div', null, 'gallery-tags');listing.skills.slice(0, 3).forEach(skill => tags.append(E('span', skill)));front.append(tags, A(E('footer'), E('span', date(listing.applicationDeadline)), E('span', `${listing.capacity} ${Number(listing.capacity) === 1 ? 'place' : 'places'}`, 'role-seat-count')));
      back.append(E('h2', 'Weekly training plan'), E('small', `${listing.schedule.length} weeks · ${listing.totalHours} hours`));
      const weeks = E('ol');listing.schedule.forEach(week => weeks.append(E('li', `${week.title} · ${week.allocatedHours} h`)));back.append(weeks);back.setAttribute('aria-hidden', 'true');inner.append(front, back);node.append(inner);
      node.addEventListener('click', () => index === deckIndex ? flipCard() : chooseDeck(index));
      node.addEventListener('keydown', event => {if(event.key === 'Enter' || event.key === ' '){event.preventDefault();event.stopPropagation();index === deckIndex ? flipCard() : chooseDeck(index);}});
      return {node, inner, front, back, listing, flipped:false};
    }
    function renderDeck(listings) {
      const selectedId = deckRoles[deckIndex]?.listingId;deckRoles = listings;deckCards = deckRoles.map(makeDeckCard);track.replaceChildren(...deckCards.map(card => card.node));
      deckIndex = Math.max(0, deckRoles.findIndex(listing => listing.listingId === selectedId));chooseDeck(deckIndex);
    }
    stage.addEventListener('keydown', event => {
      if(event.key === 'ArrowLeft' || event.key === 'ArrowRight'){event.preventDefault();chooseDeck(deckIndex + (event.key === 'ArrowRight' ? 1 : -1));}
      else if(event.key === 'Enter' || event.key === ' '){event.preventDefault();flipCard();}
      else if(event.key === 'ArrowUp' && deckRoles[deckIndex]){event.preventDefault();openRole(deckRoles[deckIndex]);}
      else if(event.key === 'Escape' && deckCards[deckIndex]?.flipped){event.preventDefault();flipCard(true);}
    });
    new ResizeObserver(paintDeck).observe(stage);
    async function openRole(summary) {
      const body = E('section', null, 'gallery-dossier opportunity-details');
      const feedback = E('p', 'Loading internship details…', 'cycle-muted');
      feedback.setAttribute('role', 'status');
      body.append(feedback);
      const dialog = C.dialog('Internship details', body);
      try {
        const listing = await loadListing(summary.listingId);
        if (dialog.open) renderDetails(body, {...listing, matchPercent: summary.matchPercent, matchLocked: summary.matchLocked, missingSkills: summary.missingSkills}, dialog);
      } catch (failure) {
        feedback.textContent = failure.message;
      }
    }

    function renderDetails(body, listing, dialog) {
      body.replaceChildren();
      showMatch(body, listing);
      body.append(E('h3', listing.title), E('p', `${listing.companyName}, ${locationFor(listing)}`, 'gallery-detail-company'));
      const facts = E('dl', null, 'gallery-facts');
      [['Duration', `${listing.schedule.length} weeks`], ['Planned hours', `${listing.totalHours} hours`], ['Application deadline', date(listing.applicationDeadline)], ['Listed places', String(listing.capacity)]].forEach(([label, value]) => facts.append(A(E('div'), E('dt', label), E('dd', value))));
      body.append(facts, A(E('section', null, 'gallery-description'), E('h3', 'About this internship'), E('p', listing.description || 'Contact the company for more information.')));
      const skills = E('div', null, 'studio-skills');listing.skills.forEach(skill => skills.append(E('span', skill)));
      if(skills.childElementCount)body.append(A(E('section'), E('h3', 'Skills and requirements'), skills));
      if (listing.missingSkills && listing.skills.length) {
        body.append(A(E('section', null, 'opportunity-gap'), E('h4', 'Skill gap analysis'),
          E('p', listing.missingSkills.length
            ? 'Not found in your saved skills or CV: ' + listing.missingSkills.join(', ')
            : 'All listed skills were found in your profile or CV.')));
      }
      else if (listing.skills.length && (listing.matchLocked || hasMatch(listing))) {
        body.append(A(E('section', null, 'opportunity-gap'), E('h4', 'Are you missing any of these skills?'),
          E('p', 'Student Plus checks this internship’s listed skills against your CV and profile.'),
          window.BridgewayPlus.link('See what Plus adds')));
      }
      if(listing.prerequisites?.length) {
        const requirements = E('ul');listing.prerequisites.forEach(text => requirements.append(E('li', text)));
        body.append(A(E('section'), E('h3', 'Prerequisites'), requirements));
      }
      if(listing.questions?.length)body.append(E('p', `The company asks ${listing.questions.length} application ${listing.questions.length === 1 ? 'question' : 'questions'}. You can answer when you apply.`, 'cycle-muted'));
      const scheduleList = E('ol');
      listing.schedule.forEach(week => scheduleList.append(E('li', `Week ${week.weekNumber}: ${week.title} · ${week.allocatedHours} hours`)));
      body.append(A(E('details'), E('summary', 'Weekly schedule'), scheduleList));
      body.append(A(E('footer', null, 'gallery-detail-footer'), applyAction(listing, dialog),
        E('p', 'Applying creates a pending application. The company makes the hiring decision.')));
    }
    function renderCatalog() {
      const query = search.value.trim().toLocaleLowerCase();
      const filtered = allRoles.filter(listing => {
        const text = [listing.title, listing.companyName, locationFor(listing), ...listing.skills].join(' ').toLocaleLowerCase();
        return (!company.value || listing.companyId === company.value)
          && (!category.value || listing.category === category.value)
          && text.includes(query);
      });
      filtered.sort((a, b) => {
        const order = sort.value === 'match' ? (b.matchPercent ?? -1) - (a.matchPercent ?? -1)
          : sort.value === 'deadline' ? String(a.applicationDeadline || '9999').localeCompare(String(b.applicationDeadline || '9999')) : 0;
        return order || a.title.localeCompare(b.title);
      });
      grid.replaceChildren();
      filtered.slice(0, visible).forEach(listing => {
        const card = E('article', null, 'role-catalog-card');
        card.style.setProperty('--field', fieldOf(listing)[1]);
        const application = applicationFor(listing);
        const heading = E('div', null, 'opportunity-card-heading');
        const identity = A(E('div'), E('h2', listing.title, 'opportunity-title'), E('p', listing.companyName, 'role-catalog-company'));
        showMatch(identity, listing);
        const tile = E('span', null, 'opportunity-field');tile.title = listing.categoryLabel || listing.category;tile.append(fieldIcon(listing));
        heading.append(tile, identity);
        if(application){
          const state = E('span', applicationLabel(application), 'opportunity-card-status');
          if(['Accepted','Placed'].includes(application.status))state.classList.add('is-positive');
          heading.append(state);
        }
        const meta = E('div', null, 'role-catalog-meta');
        const days = daysLeft(listing), soon = closesSoon(listing);
        const deadline = soon ? days === 0 ? 'Closes today' : days === 1 ? 'Closes tomorrow' : `Closes in ${days} days`
          : listing.applicationDeadline ? `Apply by ${date(listing.applicationDeadline)}` : 'Deadline not specified';
        [['geo-alt', locationFor(listing)], ['people', `${listing.capacity} ${Number(listing.capacity) === 1 ? 'place' : 'places'}`], [soon ? 'alarm' : 'calendar-event', deadline]].forEach(([name, text]) => {
          const item = E('span', text), icon = E('i', null, 'bi bi-' + name);icon.setAttribute('aria-hidden', 'true');item.prepend(icon);meta.append(item);
        });
        if (soon) meta.lastChild.className = 'is-closing';
        card.append(heading, meta, E('p', listing.description || 'View the internship details for requirements and application information.', 'role-catalog-description'));
        const skills = E('div', null, 'studio-skills');skills.setAttribute('aria-label', 'Skills');listing.skills.slice(0, 4).forEach(skill => skills.append(E('span', skill)));
        const open = B('View internship', () => openRole(listing));
        open.className = 'opportunity-card-action';
        open.setAttribute('aria-label', `View ${listing.title} at ${listing.companyName}`);
        card.append(A(E('footer'), skills, open));grid.append(card);
        // The whole card opens the internship; the button stays the keyboard and screen reader control.
        card.addEventListener('click', event => {
          if (event.target.closest('button, a') || String(getSelection())) return;
          open.focus({preventScroll:true});open.click();
        });
      });
      renderDeck(filtered);
      const noun = filtered.length === 1 ? 'opportunity' : 'opportunities';
      count.textContent = `Showing ${currentView === 'deck' ? filtered.length : Math.min(visible, filtered.length)} of ${filtered.length} ${noun}`;
      const hasFilters = Boolean(query || company.value || category.value);
      listView.setAttribute('aria-pressed', String(currentView === 'list'));flipView.setAttribute('aria-pressed', String(currentView === 'deck'));
      grid.hidden = currentView !== 'list' || !filtered.length;deck.hidden = currentView !== 'deck' || !filtered.length;
      reset.hidden = !hasFilters;more.hidden = currentView !== 'list' || visible >= filtered.length;empty.hidden = filtered.length > 0;
      empty.firstChild.textContent = allRoles.length ? 'No opportunities match your filters' : 'No opportunities available yet';
      empty.lastChild.textContent = allRoles.length ? 'Try a different search or clear your filters.' : 'Published internships available to your college will appear here. Check again later.';
    }
    search.addEventListener('input', () => {visible = 12;renderCatalog();});
    company.addEventListener('change', () => {visible = 12;renderCatalog();});
    category.addEventListener('change', () => {visible = 12;renderCatalog();});
    sort.addEventListener('change', () => {visible = 12;renderCatalog();});
    function setOptions(control, values) {
      const selected = control.value;
      const all = E('option', 'All');
      all.value = '';
      control.replaceChildren(all);
      [...values].sort((a, b) => a[1].localeCompare(b[1])).forEach(([value, label]) => {
        const option = E('option', label);
        option.value = value;
        control.append(option);
      });
      control.value = values.has(selected) ? selected : '';
    }
    return {
      openRole,
      render(items) {
        allRoles = [...items];
        const canMatch = allRoles.some(hasMatch);
        const matchOption = sort.options[0];
        if (!canMatch && sort.value === 'match') sort.value = 'title';
        if (canMatch && matchOption.disabled) sort.value = 'match';
        matchOption.disabled = !canMatch;
        window.BridgewayPlus.update(allRoles, openRole);
        setOptions(company, new Map(allRoles.map(listing => [listing.companyId, listing.companyName])));
        setOptions(category, new Map(allRoles.map(listing => [listing.category, listing.categoryLabel || listing.category])));
        renderCatalog();
      }
    };
  };
})();
