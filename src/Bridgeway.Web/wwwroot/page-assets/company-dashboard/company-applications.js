/* Company application inbox and review. */
document.addEventListener('DOMContentLoaded', () => {
  'use strict';
  const api = window.BridgewayApi;
  const C = window.BridgewayCycle;
  const template = document.getElementById('companyCandidatesBodyTemplate');
  if (!C || !template || api?.user()?.role !== 'CompanyAdmin') return;

  const { E, A, B } = C;
  const workspace = document.getElementById('applicationsWorkspace');
  const panel = document.getElementById('studentSpotlight');
  const status = document.getElementById('candidateStatusFilter');
  const search = document.getElementById('candidateSearchInput');
  const message = document.getElementById('companyApplicantsEmpty');
  const metric = document.getElementById('companyApplicationsMetric');
  const field = name => document.getElementById('spotlight' + name);
  const table = template.content.firstElementChild;
  // The shared workspace initializes first. Keep its other tabs and replace its local inbox.
  workspace.parentElement.querySelector('.cycle-applicant-inbox')?.remove();
  workspace.hidden = false;
  template.replaceWith(table);

  const base = '/api/company/applications';
  const date = new Intl.DateTimeFormat('en-GB', { dateStyle: 'medium', timeZone: 'Asia/Amman' });
  const submitted = value => date.format(new Date(/(?:Z|[+-]\d\d:\d\d)$/i.test(value) ? value : value + 'Z'));
  const labels = ['Student', 'College', 'Internship', 'Submitted', 'Status', 'Actions'];
  let applications = [];
  let selectedId = null;
  let loadVersion = 0;

  function syncMetric() {
    document.dispatchEvent(new Event('bridgeway:dashboard-refresh'));
  }

  function reviewButton(id) {
    return [...table.rows].find(row => row.dataset.applicationId === id)?.querySelector('button');
  }

  function close(focus = true) {
    const opener = reviewButton(selectedId);
    selectedId = null;
    panel.hidden = true;
    workspace.classList.remove('has-spotlight');
    opener?.setAttribute('aria-expanded', 'false');
    if (focus) (opener || search).focus();
  }

  function renderInterview() {
    const application = applications.find(item => item.applicationId === selectedId);
    if (!application) return;
    const interviews = C.interviews;
    const meeting = interviews.forApplication(application.applicationId);
    const mount = field('Interview');
    mount.replaceChildren();
    if (interviews.ready() && meeting) mount.append(interviews.card(meeting, true));
    if (interviews.error()) mount.append(E('p', interviews.error(), 'cycle-form-error'), B('Retry interviews', interviews.load));
    field('Meeting').textContent = meeting?.status === 'Cancelled' ? 'Request new interview' : 'Request interview';
    field('Meeting').hidden = !interviews.ready() || application.status !== 'Pending' || Boolean(meeting && meeting.status !== 'Cancelled');
  }

  function open(application, focus = true) {
    selectedId = application.applicationId;
    const { studentName, collegeName, listingTitle, submittedAt, requiredHours, minimumWeeks, maximumWeeklyHours } = application;
    field('Name').textContent = studentName;
    field('Avatar').textContent = studentName.trim().split(/\s+/).slice(0, 2).map(part => part[0]).join('');
    field('College').textContent = collegeName;
    field('Role').textContent = listingTitle;
    field('Status').replaceWith(Object.assign(C.status(application.status), { id: 'spotlightStatus' }));
    const facts = [['Submitted', submitted(submittedAt)], ['Required hours', requiredHours], ['Minimum weeks', minimumWeeks]];
    if (maximumWeeklyHours != null) facts.push(['Weekly hour limit', maximumWeeklyHours]);
    field('Facts').replaceChildren(...facts.map(([label, value]) => A(E('div'), E('dt', label), E('dd', value))));
    const details = field('ApplicantDetails');
    details.replaceChildren(E('h3', 'Applicant details'));
    if (application.profileBio) details.append(E('p', application.profileBio));
    if (application.skills?.length) {
      details.append(E('h4', 'Skills'), A(E('div', null, 'listing-skills'), ...application.skills.map(skill => E('span', skill))));
    }
    if (application.answers?.length) {
      const answers = E('dl');
      application.answers.forEach(({ question, answer }) => answers.append(E('dt', question), E('dd', answer)));
      details.append(E('h4', 'Application answers'), answers);
    }
    if (application.closedReason) details.append(E('h4', 'Decision reason'), E('p', application.closedReason));
    const weeks = E('ol');
    application.schedule.forEach(week => weeks.append(E('li', `Week ${week.weekNumber} · ${week.title} · ${week.allocatedHours} hours`)));
    field('Schedule').replaceChildren(E('h4', 'Agreed schedule'), E('p', `${application.totalHours} planned hours`), weeks);
    field('Accept').hidden = field('Reject').hidden = application.status !== 'Pending';
    renderInterview();
    reviewButton(selectedId)?.setAttribute('aria-expanded', 'true');
    panel.hidden = false;
    workspace.classList.add('has-spotlight');
    if (focus) field('Name').focus();
  }

  function render() {
    const query = search.value.trim().toLowerCase();
    const matches = applications.filter(item => `${item.studentName} ${item.collegeName} ${item.listingTitle}`.toLowerCase().includes(query));
    table.replaceChildren(...matches.map(application => {
      const row = E('tr');
      row.dataset.applicationId = application.applicationId;
      const review = B('Review application', () => open(application));
      review.className = 'bw-tag-btn spotlight-review';
      review.dataset.spotlightReview = '';
      review.setAttribute('aria-label', `Review application from ${application.studentName} for ${application.listingTitle}`);
      review.setAttribute('aria-controls', panel.id);
      review.setAttribute('aria-expanded', 'false');
      const cells = [E('strong', application.studentName), application.collegeName, application.listingTitle,
        submitted(application.submittedAt), C.status(application.status), review];
      cells.forEach((value, index) => {
        const cell = E('td');
        cell.dataset.column = labels[index];
        if (value instanceof Node) cell.append(value);
        else cell.textContent = value;
        row.append(cell);
      });
      return row;
    }));
    const selected = matches.find(item => item.applicationId === selectedId);
    if (selected) open(selected, false);
    else if (selectedId) close(false);
    message.replaceChildren(matches.length ? '' : query ? 'No applications match your search.' : 'No applications with this status.');
  }

  async function load() {
    const version = ++loadVersion;
    const filter = status.value;
    workspace.setAttribute('aria-busy', 'true');
    message.replaceChildren('Loading applications…');
    try {
      const items = await api.get(base + (filter ? '?status=' + encodeURIComponent(filter) : ''));
      if (version !== loadVersion) return;
      applications = items;
      syncMetric();
      render();
    } catch (error) {
      if (version !== loadVersion) return;
      applications = [];
      syncMetric();
      render();
      message.replaceChildren(error.message, ' ', B('Retry', load));
    } finally {
      if (version === loadVersion) workspace.removeAttribute('aria-busy');
    }
  }

  function decide(decision) {
    const application = applications.find(item => item.applicationId === selectedId);
    if (application?.status !== 'Pending') return;
    const accepting = decision === 'Offered';
    const label = accepting ? 'Send offer' : 'Reject applicant';
    const form = E('form', null, 'cycle-form');
    const reason = C.field('Reason (optional)', '', 'textarea');
    reason.input.maxLength = 1000;
    const error = E('p', '', 'cycle-form-error');
    error.setAttribute('role', 'alert');
    const save = E('button', label, 'cycle-button is-primary');
    save.type = 'submit';
    save.dataset.confirmation = 'custom';
    form.append(E('p', `${application.studentName} · ${application.listingTitle}`), E('p', accepting
      ? 'The student can accept or decline. Their other applications stay open until they accept an offer.'
      : 'Confirm that you want to reject this application.'), ...(accepting ? [] : [reason.wrap]), error, save);
    const dialog = C.dialog(label + '?', form);
    let available = true;
    let rowVersion = application.rowVersion;
    form.addEventListener('submit', async event => {
      event.preventDefault();
      if (save.disabled) return;
      save.disabled = true;
      error.textContent = '';
      try {
        const result = await api.put(`${base}/${encodeURIComponent(application.applicationId)}/decision`,
          { decision, reason: accepting ? null : reason.input.value.trim() || null, rowVersion });
        form.dataset.committed = 'true';
        dialog.close();
        await Promise.all([load(), C.interviews.load()]);
        C.say(result?.message || (accepting ? 'Offer sent. Awaiting the student’s decision.' : 'Application rejected.'));
      } catch (problem) {
        error.textContent = problem.message;
        if (problem.status === 409 || problem.code === 'conflict') {
          await Promise.all([load(), C.interviews.load()]);
          const current = applications.find(item => item.applicationId === application.applicationId);
          available = current?.status === 'Pending';
          if (available) rowVersion = current.rowVersion;
        }
      } finally {
        save.disabled = !available;
      }
    });
  }

  status.addEventListener('change', () => { close(false); load(); });
  search.addEventListener('input', () => { if (workspace.getAttribute('aria-busy') !== 'true') render(); });
  document.getElementById('closeSpotlight').addEventListener('click', () => close());
  panel.addEventListener('keydown', event => { if (event.key === 'Escape') close(); });
  field('Accept').dataset.confirmation = field('Reject').dataset.confirmation = 'custom';
  field('Accept').addEventListener('click', () => decide('Offered'));
  field('Reject').addEventListener('click', () => decide('Rejected'));
  field('Meeting').addEventListener('click', () => {
    const application = applications.find(item => item.applicationId === selectedId);
    if (application) C.interviews.request(application);
  });
  document.addEventListener('bridgeway:interviews-loaded', renderInterview);
  document.addEventListener('bridgeway:cycle-change', syncMetric);
  metric.closest('button').addEventListener('click', () => {
    window.switchTab('tab-candidates');
    status.value = 'Pending';
    search.value = '';
    close(false);
    load();
  });
  document.querySelector('[data-tab="tab-candidates"]')?.addEventListener('click', load);
  syncMetric();
  load();
});
