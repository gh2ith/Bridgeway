/* Student opportunities: searchable list and optional tactile flip-card deck. */
(() => {
  'use strict';
  window.BridgewayOpportunityDeck = (host, {C, roleFit, applyAction, placed}) => {
    const {E, A, B} = C, reduced = matchMedia('(prefers-reduced-motion: reduce)');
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
    const sort = E('select');
    sort.id = 'opportunitySort';
    [['title', 'A to Z'], ['deadline', 'Soonest']].forEach(([value, text]) => {
      const option = E('option', text);option.value = value;sort.append(option);
    });
    const sortField = A(E('label', null, 'opportunity-filter'), E('span', 'Sort by'), sort);
    const reset = B('Clear filters', () => {
      search.value = '';company.value = '';visible = 12;renderCatalog();search.focus();
    });
    reset.classList.add('opportunity-clear');
    const listView = B('List', () => setView('list'));
    const flipView = B('Flip cards', () => setView('deck', true));
    const flipViewIcon = E('i', null, 'bi bi-layers');flipViewIcon.setAttribute('aria-hidden', 'true');flipView.prepend(flipViewIcon);
    const viewSwitch = A(E('div', null, 'opportunity-view-toggle'), listView, flipView);
    viewSwitch.setAttribute('role', 'group');viewSwitch.setAttribute('aria-label', 'Choose opportunity view');
    const tools = A(E('div', null, 'opportunity-filters'), searchField, companyField, sortField);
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
    const flip = B('See the 8-week plan', () => flipCard());flip.setAttribute('aria-pressed', 'false');
    const details = B('View internship', () => deckRoles[deckIndex] && openRole(deckRoles[deckIndex]));details.classList.add('is-primary');
    const deckNavigation = A(E('div', null, 'opportunity-flip-navigation'), previous, flip, next);
    const deckControls = A(E('div', null, 'opportunity-flip-controls'), deckNavigation, details);
    const deckHint = E('p', 'Select the card to flip it. Use the arrows to browse.', 'gallery-hint');
    const announcement = E('p', '', 'gallery-announcement');announcement.setAttribute('role', 'status');announcement.setAttribute('aria-live', 'polite');
    deck.append(deckHeading, stage, deckControls, deckHint, announcement);deck.hidden = true;
    catalog.append(tools, summary, grid, deck, empty, more);host.append(catalog);
    let allRoles = [], visible = 12, deckRoles = [], deckCards = [], deckIndex = 0;
    let currentView = (() => {try{return localStorage.getItem('bridgeway:opportunity-view') === 'deck' ? 'deck' : 'list';}catch{return 'list';}})();
    const skillsFor = listing => String(listing.skills || '').split(',').map(skill => skill.trim()).filter(Boolean);
    const date = value => value && Number.isFinite(Date.parse(value)) ? C.date(value) : 'Not specified';
    const applicationFor = listing => C.state.applications.find(record => record.student === window.BridgewayStudent.current().id && record.listing === listing.id && record.status !== 'Withdrawn');
    const plans = {
      software: ['Meet the team and tools', 'Understand the architecture', 'Build the foundations', 'Develop a feature', 'Connect the services', 'Test and improve', 'Prepare the delivery', 'Present your work'],
      cloud: ['Cloud foundations', 'Linux and networking', 'Containers', 'Delivery pipelines', 'Infrastructure as code', 'Monitoring and reliability', 'Deployment practice', 'Delivery and handover']
    };
    const syllabus = listing => window.BridgewayTrainingHours.schedule(listing).map(week=>`${week.title} · ${week.hours} h`);
    const planNote = listing => 'Company-provided weekly schedule';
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
      flip.setAttribute('aria-pressed', String(card.flipped));flip.textContent = card.flipped ? 'Back to opportunity' : 'See the 8-week plan';
      card.node.setAttribute('aria-label', `${card.flipped ? 'Training plan for' : 'Opportunity'} ${card.listing.title}. Press Enter to ${card.flipped ? 'return to the opportunity' : 'see the 8-week plan'}.`);
    }
    function chooseDeck(nextIndex) {
      if(!deckRoles.length)return;
      deckIndex = Math.max(0, Math.min(nextIndex, deckRoles.length - 1));
      deckCards.forEach(card => {card.flipped = false;card.inner.classList.remove('is-flipped');card.front.setAttribute('aria-hidden', 'false');card.back.setAttribute('aria-hidden', 'true');});
      flip.textContent = 'See the 8-week plan';flip.setAttribute('aria-pressed', 'false');previous.disabled = deckIndex === 0;next.disabled = deckIndex === deckRoles.length - 1;
      deckHeading.lastChild.textContent = `${deckIndex + 1} of ${deckRoles.length}`;announcement.textContent = `${deckRoles[deckIndex].title}, ${deckIndex + 1} of ${deckRoles.length}`;
      deckCards[deckIndex]?.node.setAttribute('aria-label', `Opportunity ${deckRoles[deckIndex].title}. Press Enter to see the 8-week plan.`);paintDeck();
    }
    function makeDeckCard(listing, index) {
      const node = E('article', null, 'gallery-card');node.setAttribute('role', 'button');node.setAttribute('aria-label', `Opportunity ${listing.title}. Select this card to view it.`);node.dataset.family = listing.category;
      node.style.setProperty('--card-color', ({'company-1':'#2052c4','company-2':'#5442a6','company-3':'#086c72'})[listing.company] || '#2052c4');
      const inner = E('div', null, 'gallery-card-inner'), front = E('div', null, 'gallery-card-front'), back = E('div', null, 'gallery-card-back');
      const companyName = C.org(listing.company), mark = E('span', companyName.split(' ').map(value => value[0]).slice(0, 2).join(''), 'gallery-company-mark');
      const header = A(E('header'), mark, E('span', companyName));
      const application = applicationFor(listing);
      if(application)header.append(E('span', application.status === 'Accepted' ? 'Offer received' : `Application ${String(application.status).toLowerCase()}`, 'gallery-card-application'));
      front.append(header);
      const art = E('div', null, 'gallery-art');art.setAttribute('aria-hidden', 'true');for(let n = 0; n < 4; n += 1)art.append(E('span'));art.append(E('i', null, listing.category === 'cloud' ? 'bi bi-cloud' : 'bi bi-code-slash'));
      front.append(art, E('p', listing.categoryLabel || (listing.category === 'cloud' ? 'Cloud and infrastructure' : 'Software and technology'), 'gallery-family'), E('h2', listing.title), E('p', listing.location || 'Location not specified', 'gallery-location'));
      const tags = E('div', null, 'gallery-tags');skillsFor(listing).slice(0, 3).forEach(skill => tags.append(E('span', skill)));front.append(tags, A(E('footer'), E('span', date(listing.deadline)), E('span', `${listing.capacity} ${Number(listing.capacity) === 1 ? 'place' : 'places'}`, 'role-seat-count')));
      back.append(E('p', 'Your 8-week plan'), E('h2', 'From first day to final delivery.'), E('small', planNote(listing)));
      const weeks = E('ol');syllabus(listing).forEach(week => weeks.append(E('li', week)));back.append(weeks);back.setAttribute('aria-hidden', 'true');inner.append(front, back);node.append(inner);
      node.addEventListener('click', () => index === deckIndex ? flipCard() : chooseDeck(index));
      node.addEventListener('keydown', event => {if(event.key === 'Enter' || event.key === ' '){event.preventDefault();event.stopPropagation();index === deckIndex ? flipCard() : chooseDeck(index);}});
      return {node, inner, front, back, listing, flipped:false};
    }
    function renderDeck(listings) {
      const selectedId = deckRoles[deckIndex]?.id;deckRoles = listings;deckCards = deckRoles.map(makeDeckCard);track.replaceChildren(...deckCards.map(card => card.node));
      deckIndex = Math.max(0, deckRoles.findIndex(listing => listing.id === selectedId));chooseDeck(deckIndex);
    }
    stage.addEventListener('keydown', event => {
      if(event.key === 'ArrowLeft' || event.key === 'ArrowRight'){event.preventDefault();chooseDeck(deckIndex + (event.key === 'ArrowRight' ? 1 : -1));}
      else if(event.key === 'Enter' || event.key === ' '){event.preventDefault();flipCard();}
      else if(event.key === 'ArrowUp' && deckRoles[deckIndex]){event.preventDefault();openRole(deckRoles[deckIndex]);}
      else if(event.key === 'Escape' && deckCards[deckIndex]?.flipped){event.preventDefault();flipCard(true);}
    });
    new ResizeObserver(paintDeck).observe(stage);
    function openRole(listing) {
      const body = E('section', null, 'gallery-dossier opportunity-details');
      body.append(E('h3', listing.title), E('p', `${C.org(listing.company)}, ${listing.location || 'Location not specified'}`, 'gallery-detail-company'));
      const facts = E('dl', null, 'gallery-facts');
      [['Duration', window.BridgewayTrainingHours.schedule(listing).length+' weeks'], ['Planned hours', window.BridgewayTrainingHours.total(window.BridgewayTrainingHours.schedule(listing))+' hours'], ['Application deadline', date(listing.deadline)], ['Listed places', String(listing.capacity)]].forEach(([label, value]) => facts.append(A(E('div'), E('dt', label), E('dd', value))));
      body.append(facts, A(E('section', null, 'gallery-description'), E('h3', 'About this internship'), E('p', listing.description || 'Contact the company for more information.')));
      const skills = E('div', null, 'studio-skills');skillsFor(listing).forEach(skill => skills.append(E('span', skill)));
      if(skills.childElementCount)body.append(A(E('section'), E('h3', 'Skills and requirements'), skills));
      if(listing.prerequisites?.length) {
        const requirements = E('ul');listing.prerequisites.forEach(text => requirements.append(E('li', text)));
        body.append(A(E('section'), E('h3', 'Prerequisites'), requirements));
      }
      if(listing.questions?.length)body.append(E('p', `The company asks ${listing.questions.length} application ${listing.questions.length === 1 ? 'question' : 'questions'}. You can answer when you apply.`, 'cycle-muted'));
      body.append(roleFit(listing, true));
      const eligibility=window.BridgewayTrainingHours.eligibility(listing,window.BridgewayStudent.current());body.append(E('p',eligibility.ok?'Meets your college’s training requirements':eligibility.reasons.join(' '),'cycle-muted'));const scheduleList=E('ol');window.BridgewayTrainingHours.schedule(listing).forEach((w,i)=>scheduleList.append(E('li',`Week ${i+1}: ${w.title} · ${w.hours} hours`)));const scheduleDetails=E('details');scheduleDetails.append(E('summary','Weekly schedule'),scheduleList);body.append(scheduleDetails);
      const action = placed ? B('Continue my training', () => {body.closest('dialog')?.close();window.switchTab('tab-progress');}, true) : applyAction(listing);
      body.append(A(E('footer', null, 'gallery-detail-footer'), action, E('p', placed ? 'You have an active internship. You can still browse these listings.' : 'Applying creates a pending application. The company makes the hiring decision.')));
      C.dialog('Internship details', body);
    }
    function renderCatalog() {
      const query = search.value.trim().toLocaleLowerCase();
      const filtered = allRoles.filter(listing => (!company.value || listing.company === company.value) && `${listing.title} ${listing.skills || ''} ${C.org(listing.company)} ${listing.location || ''}`.toLocaleLowerCase().includes(query));
      filtered.sort((a, b) => sort.value === 'deadline' ? String(a.deadline || '9999').localeCompare(String(b.deadline || '9999')) || a.title.localeCompare(b.title) : a.title.localeCompare(b.title));
      grid.replaceChildren();
      filtered.slice(0, visible).forEach(listing => {
        const card = E('article', null, 'role-catalog-card');
        const application = applicationFor(listing);
        const heading = E('div', null, 'opportunity-card-heading');
        const identity = A(E('div'), E('h2', listing.title, 'opportunity-title'), E('p', C.org(listing.company), 'role-catalog-company'));
        heading.append(identity);
        if(application){
          const label = application.status === 'Accepted' ? 'Offer received' : application.status === 'Placed' ? 'Training active' : `Application ${String(application.status).toLowerCase()}`;
          const state = E('span', label, 'opportunity-card-status');
          if(['Accepted','Placed'].includes(application.status))state.classList.add('is-positive');
          heading.append(state);
        }
        const meta = E('div', null, 'role-catalog-meta');
        [['geo-alt', listing.location || 'Location not specified'], ['people', `${listing.capacity} ${Number(listing.capacity) === 1 ? 'place' : 'places'}`], ['calendar-event', listing.deadline ? `Apply by ${date(listing.deadline)}` : 'Deadline not specified']].forEach(([name, text]) => {
          const item = E('span', text), icon = E('i', null, 'bi bi-' + name);icon.setAttribute('aria-hidden', 'true');item.prepend(icon);meta.append(item);
        });
        card.append(heading, meta, E('p', listing.description || 'View the internship details for requirements and application information.', 'role-catalog-description'));
        const skills = E('div', null, 'studio-skills');skills.setAttribute('aria-label', 'Skills');skillsFor(listing).slice(0, 4).forEach(skill => skills.append(E('span', skill)));
        const open = B('View internship', () => openRole(listing));
        open.className = 'opportunity-card-action';
        open.setAttribute('aria-label', `View ${listing.title} at ${C.org(listing.company)}`);
        card.append(A(E('footer'), skills, open));grid.append(card);
      });
      renderDeck(filtered);
      const noun = filtered.length === 1 ? 'opportunity' : 'opportunities';
      count.textContent = `Showing ${currentView === 'deck' ? filtered.length : Math.min(visible, filtered.length)} of ${filtered.length} ${noun}`;
      const hasFilters = Boolean(query || company.value);
      listView.setAttribute('aria-pressed', String(currentView === 'list'));flipView.setAttribute('aria-pressed', String(currentView === 'deck'));
      grid.hidden = currentView !== 'list' || !filtered.length;deck.hidden = currentView !== 'deck' || !filtered.length;
      reset.hidden = !hasFilters;more.hidden = currentView !== 'list' || visible >= filtered.length;empty.hidden = filtered.length > 0;
      empty.firstChild.textContent = allRoles.length ? 'No opportunities match your filters' : 'No opportunities available yet';
      empty.lastChild.textContent = allRoles.length ? 'Try a different role, company, or skill, or clear your filters.' : 'Published internships available to your college will appear here. Check again later.';
    }
    search.addEventListener('input', () => {visible = 12;renderCatalog();});
    company.addEventListener('change', () => {visible = 12;renderCatalog();});
    sort.addEventListener('change', () => {visible = 12;renderCatalog();});
    return {
      render(items) {
        allRoles = [...items];
        const selected = company.value;
        const option = E('option', 'All');option.value = '';company.replaceChildren(option);
        [...new Set(allRoles.map(listing => listing.company))].sort((a, b) => C.org(a).localeCompare(C.org(b))).forEach(id => {
          const option = E('option', C.org(id));option.value = id;company.append(option);
        });
        company.value = [...company.options].some(option => option.value === selected) ? selected : '';
        renderCatalog();
      }
    };
  };
})();
