/* Company application interviews use the signed-in API on both sides. */
(() => {
  'use strict';
  const C = window.BridgewayCycle;
  const api = window.BridgewayApi;
  const role = api?.user()?.role;
  if (!C || !['CompanyAdmin', 'Student'].includes(role)) return;

  const company = role === 'CompanyAdmin';
  const { E, A, B, field, select } = C;
  const listUrl = company ? '/api/company/interviews' : '/api/interviews/mine';
  const offset = 3 * 60 * 60 * 1000;
  const timestamp = value => Date.parse(/(?:Z|[+-]\d\d:\d\d)$/i.test(value) ? value : value + 'Z');
  const format = new Intl.DateTimeFormat('en-GB', { dateStyle: 'medium', timeStyle: 'short', timeZone: 'Asia/Amman' });
  const forInput = value => new Date(timestamp(value) + offset).toISOString().slice(0, 16);
  const toUtc = value => new Date(value + '+03:00').toISOString();
  const isConflict = error => error.status === 409 || error.code === 'conflict';
  const byId = id => meetings.find(item => item.meetingId === id);
  const companyUrl = id => '/api/company/interviews/' + encodeURIComponent(id);
  const responseUrl = id => '/api/interviews/' + encodeURIComponent(id) + '/response';
  const forApplication = id => meetings.find(item => item.applicationId === id);
  let meetings = [];
  let loadError = '';
  let ready = false;
  let loading = null;

  function load() {
    if (loading) return loading;
    ready = false;
    loadError = '';
    loading = (async () => {
      try {
        meetings = await api.get(listUrl);
        ready = true;
      } catch (error) {
        loadError = error.message;
        meetings = [];
      } finally {
        loading = null;
        document.dispatchEvent(new Event('bridgeway:interviews-loaded'));
      }
    })();
    document.dispatchEvent(new Event('bridgeway:interviews-loaded'));
    return loading;
  }

  async function reload() {
    if (loading) await loading;
    await load();
  }

  function httpsLink(value) {
    try {
      const url = new URL(value);
      if (url.protocol === 'https:') return value;
    } catch { /* An empty or malformed link has no navigation target. */ }
    return null;
  }

  function submitForm(title, label, form, send, success, refreshVersion) {
    const error = E('p', '', 'cycle-form-error');
    error.setAttribute('role', 'alert');
    const save = E('button', label, 'cycle-button is-primary');
    save.type = 'submit';
    save.dataset.confirmation = 'custom';
    form.append(error, save);
    const dialog = C.dialog(title, form);
    let available = true;
    form.addEventListener('submit', async event => {
      event.preventDefault();
      if (save.disabled) return;
      save.disabled = true;
      error.textContent = '';
      try {
        const result = await send();
        form.dataset.committed = 'true';
        dialog.close();
        await reload();
        C.say(result?.message || success);
      } catch (problem) {
        error.textContent = problem.message;
        if (isConflict(problem)) {
          await reload();
          const current = refreshVersion?.();
          available = Boolean(current);
          if (current) error.textContent += ` The latest interview is ${current.status.toLowerCase()} for ${format.format(timestamp(current.startsAt))} (Amman). Your entries are still here.`;
        }
      } finally {
        save.disabled = !available;
      }
    });
  }

  function request(application, meeting = null) {
    if (!company) return;
    const form = E('form', null, 'cycle-form interview-form');
    const date = field('Date and time (Amman)', meeting ? forInput(meeting.startsAt) : '', 'datetime-local');
    const duration = select('Duration', [15, 30, 45, 60].map(n => [n, n + ' minutes']), String(meeting?.durationMinutes || 30));
    const mode = select('Format', ['Online', 'Phone', 'On site'], meeting?.mode || 'Online');
    const location = field('Address or phone instructions', meeting?.location || '');
    const url = field('Meeting link (HTTPS)', meeting?.meetingUrl || '', 'url');
    const notes = field('Preparation (optional)', meeting?.preparation || '', 'textarea');
    date.input.required = true;
    location.input.maxLength = 300;
    url.input.maxLength = 2048;
    notes.input.maxLength = 2000;
    const sync = () => {
      const online = mode.input.value === 'Online';
      location.wrap.firstElementChild.textContent = online ? 'Location notes (optional)' : 'Address or phone instructions';
      location.input.required = !online;
      url.wrap.hidden = !online;
      url.input.disabled = !online;
      url.input.required = online;
    };
    mode.input.addEventListener('change', sync);
    sync();
    form.append(E('p', `${application.studentName} · ${application.listingTitle}`, 'cycle-muted'));
    if (meeting?.alternativeStartsAt) form.append(E('p', 'Student suggested ' + format.format(timestamp(meeting.alternativeStartsAt)) + ' (Amman).'));
    form.append(E('p', meeting ? 'The student will need to confirm the revised details.' : 'The student can confirm the time or suggest another.', 'cycle-callout'),
      date.wrap, A(E('div', null, 'interview-form-pair'), duration.wrap, mode.wrap), location.wrap, url.wrap, notes.wrap);

    let rowVersion = meeting?.rowVersion;
    submitForm(meeting ? 'Revise interview' : 'Arrange an interview', meeting ? 'Save revised request' : 'Request interview', form, () => {
      const online = mode.input.value === 'Online';
      if (online && !httpsLink(url.input.value.trim())) throw new Error('Enter a valid HTTPS meeting link.');
      const details = {
        startsAt: toUtc(date.input.value),
        durationMinutes: Number(duration.input.value),
        mode: mode.input.value,
        location: location.input.value.trim() || null,
        meetingUrl: online ? url.input.value.trim() : null,
        preparation: notes.input.value.trim() || null
      };
      return meeting
        ? api.put(companyUrl(meeting.meetingId), { rowVersion, details })
        : api.post('/api/company/applications/' + encodeURIComponent(application.applicationId) + '/interview', details);
    }, meeting ? 'Interview revised.' : 'Interview requested.', () => {
      const current = meeting && byId(meeting.meetingId);
      if (!current?.canChange) return null;
      rowVersion = current.rowVersion;
      return current;
    });
  }

  function transition(meeting, action) {
    const cancelling = action === 'cancel';
    const form = E('form', null, 'cycle-form');
    form.append(E('p', cancelling ? 'The cancelled interview will stay in the application’s history.' : 'Confirm that this interview took place.'));
    let rowVersion = meeting.rowVersion;
    submitForm(cancelling ? 'Cancel this interview?' : 'Mark interview completed?', cancelling ? 'Cancel interview' : 'Mark completed',
      form, () => api.put(companyUrl(meeting.meetingId) + '/' + action, { rowVersion }),
      cancelling ? 'Interview cancelled.' : 'Interview completed.', () => {
        const current = byId(meeting.meetingId);
        if (!current?.canChange || (!cancelling && current.status !== 'Confirmed')) return null;
        rowVersion = current.rowVersion;
        return current;
      });
  }

  function reschedule(meeting) {
    const form = E('form', null, 'cycle-form');
    const date = field('Suggested date and time (Amman)', '', 'datetime-local');
    const note = field('Note (optional)', '', 'textarea');
    date.input.required = true;
    note.input.maxLength = 1000;
    form.append(E('p', meeting.listingTitle), date.wrap, note.wrap);
    let rowVersion = meeting.rowVersion;
    submitForm('Request another interview time', 'Request another time', form, () => api.put(responseUrl(meeting.meetingId), {
      rowVersion, response: 'RequestAnotherTime', alternativeStartsAt: toUtc(date.input.value), note: note.input.value.trim() || null
    }), 'Another interview time requested.', () => {
      const current = byId(meeting.meetingId);
      if (!current?.canChange || current.status !== 'Requested') return null;
      rowVersion = current.rowVersion;
      return current;
    });
  }

  async function confirm(meeting, actions, error) {
    const buttons = [...actions.querySelectorAll('button:not(:disabled)')];
    buttons.forEach(button => { button.disabled = true; });
    try {
      const result = await api.put(responseUrl(meeting.meetingId), {
        rowVersion: meeting.rowVersion, response: 'Confirm', alternativeStartsAt: null, note: null
      });
      await reload();
      C.say(result?.message || 'Interview time confirmed.');
    } catch (problem) {
      error.textContent = problem.message;
      if (isConflict(problem)) {
        C.say(problem.message);
        await reload();
      }
    } finally {
      buttons.forEach(button => { button.disabled = false; });
    }
  }

  function card(meeting, forCompany = false) {
    if (!meeting?.meetingId) {
      meeting = forApplication(meeting?.applicationId || meeting?.id);
      if (!meeting) return null;
    }
    const root = E('section', null, 'application-interview');
    const identity = forCompany
      ? A(E('div'), E('h3', meeting.studentName), E('p', meeting.listingTitle, 'company-interview-role'))
      : A(E('div'), E('small', meeting.companyName + ' · Company interview'), E('h3', meeting.listingTitle));
    const actions = E('div', null, 'cycle-actions');
    const error = E('p', '', 'cycle-form-error');
    error.setAttribute('role', 'alert');
    root.append(A(E('header'), identity, C.status(meeting.status)),
      E('p', `${format.format(timestamp(meeting.startsAt))} · Amman time · ${meeting.durationMinutes} minutes`, 'interview-date'),
      E('p', [meeting.mode, meeting.location].filter(Boolean).join(' · '), 'cycle-muted'));
    if (meeting.preparation) root.append(E('p', meeting.preparation, 'interview-preparation'));
    if (meeting.alternativeStartsAt) {
      root.append(E('p', 'Suggested time is ' + format.format(timestamp(meeting.alternativeStartsAt)) + ' (Amman)', 'cycle-callout'));
    }
    if (meeting.applicationStatus !== 'Pending') root.append(E('p', 'This interview is part of the application history.', 'cycle-muted'));
    const linkUrl = httpsLink(meeting.meetingUrl);
    if (linkUrl) {
      const link = E('a', meeting.canChange && meeting.status === 'Confirmed' ? 'Join interview' : 'Open meeting link', 'cycle-button');
      Object.assign(link, { href: linkUrl, target: '_blank', rel: 'noopener noreferrer' });
      actions.append(link);
    }
    if (meeting.canChange) {
      if (forCompany) {
        actions.append(B('Revise interview', () => request(meeting, meeting)), B('Cancel interview', () => transition(meeting, 'cancel')));
        if (meeting.status === 'Confirmed') actions.append(B('Mark completed', () => transition(meeting, 'complete')));
      } else if (meeting.status === 'Requested') {
        const confirmTime = B('Confirm time', () => confirm(meeting, actions, error), true);
        confirmTime.dataset.confirmation = 'custom';
        actions.append(confirmTime, B('Request another time', () => reschedule(meeting)));
      }
    }
    root.append(error, actions);
    return root;
  }

  function renderDesk() {
    const list = document.getElementById('companyScheduledMeetings');
    if (!list) return;
    list.setAttribute('aria-busy', String(!ready && !loadError));
    list.replaceChildren();
    if (loadError) list.append(E('p', loadError, 'cycle-form-error'), B('Retry', load));
    else if (!ready) list.append(E('p', 'Loading interviews…', 'cycle-muted'));
    else if (!meetings.length) {
      list.append(E('p', 'No interviews scheduled. Open a pending application to request one.', 'cycle-muted'),
        B('View applicants', () => window.switchTab('tab-candidates'), true));
    } else {
      const sorted = [...meetings].sort((a, b) => timestamp(a.startsAt) - timestamp(b.startsAt));
      list.append(...sorted.map(item => card(item, true)));
    }
  }

  C.interviews = { request, card, load, forApplication, ready: () => ready, error: () => loadError };
  document.addEventListener('DOMContentLoaded', () => {
    if (company) {
      document.addEventListener('bridgeway:interviews-loaded', renderDesk);
      document.querySelector('[data-tab="tab-meetings"]')?.addEventListener('click', load);
      load();
    }
  });
})();
