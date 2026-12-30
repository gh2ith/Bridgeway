/* Student opportunity discovery and application management. */
(() => {
  'use strict';

  document.addEventListener('DOMContentLoaded', () => {
    const C = window.BridgewayCycle;
    if (!C) return;
    const { E, A, B, field, status } = C;
    const api = window.BridgewayApi;
    const collegeId = api?.user()?.organizationId;
    const applicationsUrl = '/api/applications';
    const main = document.querySelector('.bw-main-content');
    const oldNav = document.querySelector('.bw-masar-nav');
    const tabs = window.BridgewayStudentChrome(main, location.hash.slice(1) || 'tab-opportunities', id => {
      history.pushState(null, '', `#${id}`);
      window.switchTab(id);
      window.scrollTo({ top: 0, left: 0, behavior: 'instant' });
    });
    document.body.classList.add('student-gallery');

    const opportunities = document.getElementById('tab-opportunities');
    const scene = E('section');
    const listingNotice = E('p', 'Loading opportunities…', 'cycle-muted');
    listingNotice.setAttribute('role', 'status');
    const listingRetry = B('Retry loading opportunities', loadListings);
    listingRetry.hidden = scene.hidden = true;
    const matchPanel = E('section', null, 'match-panel');
    matchPanel.id = 'matchPanel';
    matchPanel.hidden = true;
    matchPanel.setAttribute('aria-label', 'Your matches');
    opportunities.replaceChildren(
      A(E('div', null, 'opportunities-intro'), E('p', 'Compare internships available to your college. Applications must meet your college’s training requirements.')),
      matchPanel,
      listingNotice, listingRetry, scene
    );

    const applications = document.getElementById('tab-applications');
    const applicationStudio = E('section', null, 'studio-applications');
    const applicationHeading = E('h1', 'Your applications');
    applicationHeading.tabIndex = -1;
    const applicationNotice = E('p', '', 'cycle-muted');
    applicationNotice.setAttribute('role', 'status');
    const applicationError = E('p', '', 'cycle-form-error');
    applicationError.setAttribute('role', 'alert');
    const applicationLoadState = E('p', '', 'cycle-muted');
    applicationLoadState.setAttribute('role', 'status');
    const applicationRetry = B('Retry loading applications', loadApplications);
    applicationRetry.hidden = true;
    const records = E('div', null, 'studio-application-list');
    records.hidden = true;
    applicationStudio.append(applicationHeading, applicationNotice, applicationError, applicationLoadState, applicationRetry, records);
    applications.prepend(applicationStudio);

    let listings = [];
    let applicationRecords = null;
    let applicationsByListing = new Map();
    let loadingListings = false;
    let applicationRequest = 0;
    let changingApplication = false;
    const applicationFor = listing => applicationsByListing.get(listing.listingId);
    const discovery = window.BridgewayOpportunityDeck(scene, {
      C,
      applicationFor,
      applyAction,
      loadListing: id => api.get(`/api/listings/${encodeURIComponent(id)}`)
    });

    function applyAction(listing, detailsDialog) {
      const record = applicationFor(listing);
      const alreadyApplied = record && record.status !== 'Withdrawn';
      const label = alreadyApplied ? `Application ${record.status.toLowerCase()}` : 'Apply for this role';
      const button = B(label, () => apply(listing, detailsDialog), true);
      button.disabled = Boolean(alreadyApplied);
      return button;
    }

    function apply(listing, detailsDialog) {
      const form = E('form', null, 'cycle-form');
      form.append(E('p', `${listing.title} at ${listing.companyName}`),
        E('p', 'If the company sends an offer, you can accept or decline it in Applications.', 'cycle-muted'));
      const inputs = listing.questions.map(question => {
        const answer = field(question, '', 'textarea');
        answer.input.required = true;
        answer.input.maxLength = 1000;
        form.append(answer.wrap);
        return answer.input;
      });
      const error = E('p', '', 'cycle-form-error');
      error.setAttribute('role', 'alert');
      const submit = E('button', 'Confirm application', 'cycle-button is-primary');
      submit.type = 'submit';
      form.append(error, submit);
      const dialog = C.dialog('Apply to the host company', form);
      const close = dialog.querySelector('header button');
      dialog.addEventListener('cancel', event => {
        if (submit.disabled) {
          event.preventDefault();
          event.stopImmediatePropagation();
        }
      }, true);

      form.addEventListener('submit', async event => {
        event.preventDefault();
        if (submit.disabled) return;
        const answers = inputs.map(input => input.value.trim());
        const invalid = answers.findIndex(answer => !answer || answer.length > 1000);
        if (invalid !== -1) {
          error.textContent = 'Enter an answer of 1–1000 characters for each question.';
          inputs[invalid].focus();
          return;
        }

        error.textContent = '';
        submit.disabled = close.disabled = true;
        try {
          const record = await api.post(applicationsUrl, { listingId: listing.listingId, answers });
          updateApplication(record);
          form.dataset.committed = 'true';
          dialog.close();
          detailsDialog.close();
          window.switchTab('tab-applications');
          applicationError.textContent = '';
          applicationNotice.textContent = 'Application submitted. It is pending the company’s decision.';
          applicationHeading.focus();
          await loadApplications();
        } catch (failure) {
          error.textContent = failure.message;
          if (failure.code === 'conflict') {
            error.textContent += ' Refreshing opportunities and applications. Your answers are still here.';
            await Promise.all([loadListings(), loadApplications()]);
          }
        } finally {
          submit.disabled = close.disabled = false;
        }
      });
    }

    let pendingMatchRefresh = false;
    window.addEventListener('bridgeway:matching-changed', () => {
      if (loadingListings) pendingMatchRefresh = true;
      else loadListings();
    });

    async function loadListings() {
      if (loadingListings) return;
      loadingListings = true;
      listingRetry.hidden = true;
      listingNotice.textContent = 'Loading opportunities…';
      try {
        if (!collegeId) throw new Error('Your college could not be identified.');
        listings = await api.get(`/api/colleges/${encodeURIComponent(collegeId)}/listings`);
        discovery.render(listings);
        scene.hidden = false;
        document.getElementById('kpiOpenOpps').textContent = String(listings.length);
        listingNotice.textContent = '';
      } catch (failure) {
        listingNotice.textContent = failure.message;
        listingRetry.hidden = false;
      } finally {
        loadingListings = false;
        if (pendingMatchRefresh) {
          pendingMatchRefresh = false;
          loadListings();
        }
      }
    }

    function renderApplications() {
      applicationsByListing = new Map();
      for (const record of applicationRecords) {
        const current = applicationsByListing.get(record.listingId);
        if (!current || (current.status === 'Withdrawn' && record.status !== 'Withdrawn')) {
          applicationsByListing.set(record.listingId, record);
        }
      }
      if (!scene.hidden) discovery.render(listings);

      const pending = applicationRecords.filter(record => record.status === 'Pending').length;
      const offered = applicationRecords.filter(record => record.status === 'Offered').length;
      const accepted = applicationRecords.filter(record => record.status === 'Accepted').length;
      document.getElementById('kpiApplicationsSent').textContent = String(pending + offered + accepted);
      document.getElementById('kpiApplicationsSummary').textContent = `${pending} pending · ${offered} ${offered === 1 ? "offer" : "offers"}`;
      records.hidden = false;
      records.replaceChildren();

      for (const record of applicationRecords) {
        const item = E('article', null, 'studio-application');
        const positive = ['Offered', 'Accepted', 'Placed'].includes(record.status);
        const mark = E('span', '', `studio-application-mark${positive ? ' is-good' : ''}`);
        const date = Date.parse(record.submittedAt);
        const applied = Number.isFinite(date) ? `Applied ${new Intl.DateTimeFormat('en-GB', {
          dateStyle: 'medium', timeZone: 'Asia/Amman'
        }).format(date)}` : 'Application date unavailable';
        const info = A(E('div'), E('h2', record.listingTitle), E('p', record.companyName), E('small', applied));
        if (record.status === 'Accepted') {
          info.append(E('p', 'You accepted this offer. Training starts when your college activates the placement.', 'cycle-muted'));
        }
        if (record.closedReason) info.append(E('p', record.closedReason, 'cycle-muted'));

        const actions = A(E('div', null, 'studio-application-actions'), status(record.status));
        if (record.status === 'Offered') {
          info.append(E('p', `${record.schedule.length} weeks · ${record.totalHours} hours`, 'cycle-muted'));
          for (const decision of ['Accepted', 'Declined']) {
            const accept = decision === 'Accepted';
            const button = B(accept ? 'Accept offer' : 'Decline offer', () => respond(record, button, decision), accept);
            button.dataset.confirmation = 'custom';
            actions.append(button);
          }
        }
        if (record.status === 'Pending') {
          const button = B('Withdraw application', () => respond(record, button, 'Withdrawn'));
          button.dataset.confirmation = 'custom';
          actions.append(button);
        }
        if (record.answers?.length) {
          actions.append(B('View application answers', () => {
            const body = E('div');
            record.answers.forEach(({ question, answer }) => body.append(E('h3', question), E('p', answer)));
            C.dialog('Your application answers', body);
          }));
        }
        const interview = C.interviews?.forApplication(record.applicationId);
        records.append(A(item, mark, info, actions, interview ? C.interviews.card(interview) : null));
      }

      if (!applicationRecords.length) {
        records.append(A(E('div', null, 'studio-empty'), E('h2', 'No applications yet'),
          E('p', 'Browse opportunities and apply to an internship that fits your interests.'),
          B('Browse opportunities', () => window.switchTab('tab-opportunities'), true)));
      }
    }

    async function loadApplications() {
      const request = ++applicationRequest;
      applicationRetry.hidden = true;
      applicationLoadState.textContent = applicationRecords === null ? 'Loading applications…' : '';
      records.setAttribute('aria-busy', 'true');
      try {
        const result = await api.get(`${applicationsUrl}/mine`);
        if (request !== applicationRequest) return;
        applicationRecords = result;
        renderApplications();
        applicationLoadState.textContent = '';
      } catch (failure) {
        if (request !== applicationRequest) return;
        applicationLoadState.textContent = failure.message;
        applicationRetry.hidden = false;
      } finally {
        if (request === applicationRequest) records.removeAttribute('aria-busy');
      }
    }

    function updateApplication(record) {
      applicationRecords = [record, ...(applicationRecords || []).filter(item => item.applicationId !== record.applicationId)];
      renderApplications();
    }

    async function respond(record, button, decision) {
      if (changingApplication) return;
      changingApplication = true;
      try {
        const withdraw = decision === 'Withdrawn';
        const accept = decision === 'Accepted';
        const role = `${record.listingTitle} at ${record.companyName}`;
        const action = withdraw ? 'Withdraw application' : accept ? 'Accept offer' : 'Decline offer';
        const confirmed = await window.BridgewayUX.confirmAction({
          title: `${action}?`,
          message: withdraw ? `Withdraw your pending application for ${role}?`
            : accept ? `Accept ${role}? This will close all your other pending applications and offers.`
            : `Decline ${role}? Your other applications and offers will stay open.`,
          action
        });
        if (!confirmed) return;
        button.disabled = true;
        applicationError.textContent = '';
        applicationNotice.textContent = '';
        const url = `${applicationsUrl}/${encodeURIComponent(record.applicationId)}`;
        if (withdraw) await api.put(`${url}/withdraw`);
        else await api.put(`${url}/offer`, { decision });
        if (accept) {
          applicationRecords = applicationRecords.map(item => ['Pending', 'Offered'].includes(item.status)
            ? { ...item, status: 'Closed', closedReason: 'You accepted another internship.' } : item);
        }
        updateApplication({ ...record, status: decision });
        applicationNotice.textContent = withdraw ? 'Application withdrawn.' : accept
          ? 'Offer accepted. Your other open applications and offers are closed.' : 'Offer declined.';
        applicationHeading.focus();
        await loadApplications();
      } catch (failure) {
        applicationError.textContent = failure.message;
        if (failure.code === 'conflict') applicationError.textContent += ' Refreshing applications.';
        if (['conflict', 'invalid', 'notFound'].includes(failure.code)) {
          await loadApplications();
        }
      } finally {
        changingApplication = false;
        button.disabled = false;
      }
    }

    loadListings();
    loadApplications();

    document.addEventListener('bridgeway:interviews-loaded', () => {
      if (applicationRecords) renderApplications();
    });
    C.interviews?.load();

    async function unappliedOpportunities() {
      const [available, submitted] = await Promise.all([
        api.get(`/api/colleges/${encodeURIComponent(collegeId)}/listings`),
        api.get(`${applicationsUrl}/mine`)
      ]);
      const applied = new Set(submitted.map(record => record.listingId));
      const remaining = available.filter(item => !applied.has(item.listingId));
      if (!remaining.length) return E('p', 'No new opportunities are available right now.', 'journal-muted');
      const list = E('ul', null, 'journal-opportunities');
      for (const item of remaining) {
        const details = B('View opportunity', () => discovery.openRole(item));
        details.setAttribute('aria-label', 'View opportunity: ' + item.title);
        const description = A(E('div'), E('h3', item.title),
          E('p', [item.companyName, item.city, item.workplaceMode].filter(Boolean).join(' · '), 'journal-muted'));
        list.append(A(E('li'), description, details));
      }
      return list;
    }

    window.BridgewayTrainingJournal.mount(document.getElementById('tab-progress'), C, unappliedOpportunities);
    function syncNavigation() {
      tabs.querySelectorAll('[data-studio-tab]').forEach(button => {
        const current = document.getElementById(button.dataset.studioTab)?.classList.contains('is-active');
        button.setAttribute('aria-current', current ? 'page' : 'false');
      });
    }
    const navigationObserver = new MutationObserver(syncNavigation);
    document.querySelectorAll('.bw-tab-panel').forEach(panel => navigationObserver.observe(panel, { attributes: true, attributeFilter: ['class'] }));
    let applicationsOpen = applications.classList.contains('is-active');
    new MutationObserver(() => {
      const active = applications.classList.contains('is-active');
      if (active && !applicationsOpen && !records.hasAttribute('aria-busy')) loadApplications();
      applicationsOpen = active;
    }).observe(applications, { attributes: true, attributeFilter: ['class'] });
    syncNavigation();
    // The former sidebar remains available to existing navigation and profile handlers.
    oldNav.setAttribute('aria-hidden', 'true');
  });
})();
