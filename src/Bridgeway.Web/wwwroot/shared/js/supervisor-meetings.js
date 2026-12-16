/* Academic meetings and the student's combined meetings workspace. */
document.addEventListener('DOMContentLoaded', () => {
  'use strict';
  const C = window.BridgewayCycle, M = window.BridgewaySupervisorMeetings;
  const role = document.body.dataset.portalRole, supervisor = role === 'supervisor';
  if (!C || !M || !['student', 'supervisor'].includes(role)) return;
  const { E, A, field, select, B } = C;
  const icon = name => { const node = E('i', null, 'bi bi-' + name); node.setAttribute('aria-hidden', 'true'); return node; };
  const format = value => new Intl.DateTimeFormat('en-GB', {
    day: 'numeric', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit', timeZone: 'Asia/Amman'
  }).format(new Date(M.timestamp(value)));
  let meetings = [], roster = [], loadVersion = 0;
  const panel=E('section',null,'bw-tab-panel supervisor-meetings-panel');panel.id='tab-supervisor-meetings';document.querySelector('.bw-main-content').append(panel);
  const nav=B('',open);nav.className='bw-masar-item bw-tab-btn';nav.dataset.tab=panel.id;nav.dataset.studioTab=panel.id;nav.title='Zoom meetings';nav.setAttribute('aria-label','Zoom meetings');nav.append(icon('camera-video'),E('span','Zoom meetings'));const sidebar=document.querySelector('.bw-masar-nav'),anchor=sidebar.querySelector('[data-tab="tab-attendance"]')||sidebar.querySelector('[data-tab="tab-progress"],[data-tab="tab-reports"]');if(anchor)anchor.after(nav);else sidebar.append(nav);
  
  function open(){document.querySelectorAll('.bw-tab-panel').forEach(p=>p.classList.toggle('is-active',p===panel));sidebar.querySelectorAll('[data-tab]').forEach(b=>{b.classList.toggle('is-active',b===nav);if(b===nav)b.setAttribute('aria-current','page');else b.removeAttribute('aria-current');});history.replaceState(null,'','#'+panel.id);const h=document.querySelector('.bw-main-content h1');if(h)h.textContent='Zoom meetings';load();window.scrollTo({top:0,behavior:'instant'});}

  const intro = E('header', null, 'supervisor-meetings-heading');
  intro.append(E('h2', supervisor ? 'Meetings with assigned students' : 'Your meetings and interviews'));
  const create = B('Request Zoom meeting', () => edit(), true);
  if (supervisor) intro.append(create);
  const query = field('Find a meeting', '', 'search');
  const scope = select('Meeting view', ['All meetings', 'Upcoming', 'History'], 'All meetings');
  const type = select('Meeting type', ['All types', 'Academic meetings', 'Company interviews'], 'All types');
  const toolbar = A(E('div', null, 'supervisor-meeting-toolbar'), query.wrap, scope.wrap);
  if (!supervisor) { toolbar.classList.add('has-meeting-types'); toolbar.append(type.wrap); }
  const live = E('p', '', 'supervisor-meeting-results'), list = E('div', null, 'supervisor-meeting-list');
  live.setAttribute('role', 'status');
  panel.append(intro, toolbar, live, list);
  panel.append(E('p', 'Meetings use the link and format supplied by the organizer. Invitations and notifications are not connected yet.', 'supervisor-meeting-local-note'));

  async function load() {
    const version = ++loadVersion;
    live.textContent = 'Loading meetings…';
    try {
      const records = await M.list(supervisor);
      if (version !== loadVersion) return;
      meetings = records;
      draw();
      if (window.crypto.subtle) {
        const versions = records.map(meeting => meeting.meetingId + ':' + meeting.rowVersion).sort().join('|');
        const hash = await window.crypto.subtle.digest('SHA-256', new TextEncoder().encode(versions));
        if (version === loadVersion) panel.dataset.activityVersion = records.length
          ? Array.from(new Uint8Array(hash), byte => byte.toString(16).padStart(2, '0')).join('') : '';
      }
    } catch (error) {
      if (version !== loadVersion) return;
      live.textContent = error.message;
      list.replaceChildren(B('Retry', load));
    }
  }

  async function submit(button, error, action, done, meeting) {
    if (button.disabled) return;
    button.disabled = true;
    error.textContent = '';
    try {
      await action();
      done?.();
      if (meeting?.kind === 'Interview') C.interviews?.load();
      await load();
    } catch (failure) {
      error.textContent = failure.message;
      if (failure.code === 'conflict') {
        await load();
        const latest = meetings.find(item => item.meetingId === meeting?.meetingId);
        if (latest && latest.rowVersion !== meeting.rowVersion) {
          const message = failure.message + ' Review the current meeting before trying again.';
          if (error.isConnected) error.textContent = message + ' Your entries are still here.';
          else live.textContent = message;
        }
      }
    } finally {
      button.disabled = false;
    }
  }

  function formDialog(title, fields, label, action, meeting) {
    const form = A(E('form', null, 'cycle-form'), ...fields);
    const error = E('p', '', 'supervisor-meeting-error');
    error.setAttribute('role', 'alert');
    const save = E('button', label, 'cycle-button is-primary');
    save.type = 'submit';
    form.append(error, save);
    const popup = C.dialog(title, form);
    popup.classList.add('supervisor-meeting-dialog');
    form.addEventListener('submit', event => {
      event.preventDefault();
      submit(save, error, action, () => { form.dataset.committed = 'true'; popup.close(); }, meeting);
    });
  }

  async function edit(meeting) {
    if (!meeting) {
      create.disabled = true;
      try { roster = await M.roster(); }
      catch (error) { C.say(error.message); return; }
      finally { create.disabled = false; }
      if (!roster.length) { C.say('The meeting picker has no assigned students with placements.'); return; }
    }
    const student = select('Student', [['', 'Choose a student'], ...roster.map(row => [row.studentId, row.studentName])], '');
    const title = field('Meeting title', meeting?.title);
    const date = field('Date and time (Amman)', meeting ? M.toAmman(meeting.startsAt) : '', 'datetime-local');
    const duration = select('Duration', [15, 30, 45, 60, 90].map(minutes => [minutes, minutes + ' minutes']), String(meeting?.durationMinutes ?? 30));
    const url = field('Zoom meeting link', meeting?.meetingUrl, 'url');
    const preparation = field('Agenda and preparation (optional)', meeting?.preparation ?? '', 'textarea');
    for (const item of [student, title, date, url]) item.input.required = true;
    title.input.maxLength = 120;
    url.input.maxLength = 2048;
    preparation.input.maxLength = 2000;
    if (meeting) student.input.disabled = true;
    formDialog(meeting ? 'Revise Zoom meeting' : 'Request Zoom meeting',
      [meeting ? E('p', meeting.studentName) : student.wrap, title.wrap,
        A(E('div', null, 'supervisor-meeting-pair'), date.wrap, duration.wrap), url.wrap, preparation.wrap,
        E('p', 'Paste a meeting link created in Zoom.', 'supervisor-meeting-hint')],
      meeting ? 'Save revised request' : 'Request meeting',
      () => M.save(meeting, student.input.value, {
        title: title.input.value.trim(), startsAt: M.toUtc(date.input.value), durationMinutes: Number(duration.input.value),
        meetingUrl: url.input.value.trim(), preparation: preparation.input.value.trim()
      }), meeting);
  }

  function reschedule(meeting) {
    const date = field('Suggest a date and time (Amman)', '', 'datetime-local');
    const note = field('Your availability (optional)', '', 'textarea');
    date.input.required = true;
    note.input.maxLength = 1000;
    formDialog('Request another time', [E('p', titleFor(meeting)), date.wrap, note.wrap], 'Send request',
      () => M.respond(meeting, 'RequestAnotherTime', M.toUtc(date.input.value), note.input.value.trim()), meeting);
  }

  function titleFor(meeting) {
    return meeting.kind === 'Interview' ? 'Interview for ' + (meeting.title || 'internship') : meeting.title;
  }

  function isUpcoming(meeting) {
    return !(supervisor ? !meeting.canChange : meeting.readOnly) &&
      M.timestamp(meeting.startsAt) + meeting.durationMinutes * 60000 >= Date.now();
  }

  function card(meeting) {
    const name = supervisor ? meeting.studentName : meeting.organizer + ' · ' + (meeting.kind === 'Interview' ? 'Company interview' : meeting.organizerType);
    const state = E('span', meeting.status, 'supervisor-meeting-state');
    state.dataset.status = meeting.status;
    const node = A(E('article', null, 'supervisor-meeting-card'),
      A(E('header'), A(E('div'), E('h3', titleFor(meeting)), E('p', name, 'supervisor-meeting-person')), state));
    const facts = E('dl', null, 'supervisor-meeting-facts');
    for (const [label, value] of [['When (Amman)', format(meeting.startsAt)], ['Duration', meeting.durationMinutes + ' minutes'],
      ['Format', meeting.mode || 'Zoom'], ['Location', meeting.location]]) {
      if (value) facts.append(A(E('div'), E('dt', label), E('dd', value)));
    }
    node.append(facts);
    if (meeting.preparation) node.append(E('p', meeting.preparation, 'supervisor-meeting-agenda'));
    if (meeting.alternativeStartsAt) node.append(E('p', 'Suggested time (Amman) · ' + format(meeting.alternativeStartsAt)));
    const error = E('p', '', 'supervisor-meeting-error'), actions = E('div', null, 'supervisor-meeting-actions');
    error.setAttribute('role', 'alert');
    node.append(error, actions);
    const showLink = meeting.kind === 'Interview' || meeting.status === 'Confirmed' && isUpcoming(meeting);
    if (showLink && /^https:\/\//i.test(meeting.meetingUrl || '')) {
      const link = E('a', meeting.kind === 'Interview' ? 'Open meeting link' : 'Open Zoom meeting', 'cycle-button is-primary');
      link.href = meeting.meetingUrl; link.target = '_blank'; link.rel = 'noopener noreferrer';
      actions.append(link);
    }
    if (meeting.canRespond) {
      const confirm = B('Confirm time', () => submit(confirm, error, () => M.respond(meeting, 'Confirm'), null, meeting), true);
      if (M.timestamp(meeting.startsAt) > Date.now()) actions.append(confirm);
      actions.append(B('Request another time', () => reschedule(meeting)));
    }
    if (supervisor && meeting.canChange) {
      actions.append(B('Change details', () => edit(meeting)));
      for (const [action, label] of [['cancel', 'Cancel meeting'], ['complete', 'Mark completed']]) {
        if (action === 'complete' && (meeting.status !== 'Confirmed' || isUpcoming(meeting))) continue;
        const control = B(label, async () => {
          if (await window.BridgewayUX.confirmAction({ title: label + '?', message: titleFor(meeting), action: label })) {
            await submit(control, error, () => M.transition(meeting, action), null, meeting);
          }
        });
        control.dataset.confirmation = 'custom';
        actions.append(control);
      }
    }
    return node;
  }

  function draw() {
    const search = query.input.value.trim().toLowerCase();
    const rows = meetings.filter(meeting => {
      const kind = meeting.kind === 'Interview' ? 'Company interviews' : 'Academic meetings';
      return (type.input.value === 'All types' || type.input.value === kind)
        && (scope.input.value === 'All meetings' || (scope.input.value === 'Upcoming') === isUpcoming(meeting))
        && `${titleFor(meeting)} ${meeting.organizer || meeting.studentName || ''}`.toLowerCase().includes(search);
    });
    live.textContent = rows.length + (rows.length === 1 ? ' meeting' : ' meetings');
    list.replaceChildren(...(rows.length ? rows.map(card) : [E('p', 'No meetings match this view.', 'supervisor-meeting-empty')]));
  }

  query.input.addEventListener('input', draw);
  scope.input.addEventListener('change', draw);
  type.input.addEventListener('change', draw);
  if (location.hash === '#' + panel.id) open();
  else load();
  window.addEventListener('focus', () => { if (!document.querySelector('dialog[open]')) load(); });
  document.dispatchEvent(new Event('bridgeway:sidebar-views-ready'));
});
