/* Server-backed training for the signed-in company. */
document.addEventListener('DOMContentLoaded', () => {
  'use strict';
  const api = window.BridgewayApi;
  if (api.user()?.role !== 'CompanyAdmin') return;
  const { E, A, B, field, select, status, dialog, say } = window.BridgewayCycle;
  const byId = id => document.getElementById(id);
  const base = '/api/placements';
  const detail = byId('companyWeeklyTraining');
  const directory = byId('weeklyStudentList');
  const roster = byId('companyAcceptedTableBody');
  const monitor = byId('companyProgressRows');
  const labels = { Draft: 'Planned', Submitted: 'In review', Revision: 'Revision requested', Verified: 'Verified' };
  const drafts = new Map();
  const shortDate = new Intl.DateTimeFormat('en-GB', { dateStyle: 'medium', timeZone: 'UTC' });
  const day = value => shortDate.format(new Date(value));
  const muted = value => E('p', value, 'cycle-muted');
  const hours = record => record.verifiedHours + ' / ' + record.requiredHours + ' h verified';
  const weeks = record => record.verifiedWeeks + ' / ' + record.totalWeeks + ' weeks verified';
  let placements = [], selectedId, record, weekId, taskId, saving = false, listError = '', loading = true;
  let listVersion = 0, detailVersion = 0, activeOnly = false;

  function matches(item, searchId) {
    return (item.studentName + ' ' + item.roleTitle).toLowerCase().includes(byId(searchId).value.trim().toLowerCase());
  }

  function listState(id, count, empty) {
    const node = byId(id);
    node.hidden = count > 0 && !listError;
    node.replaceChildren(loading ? 'Loading placements…' : listError || (placements.length ? empty : 'No placements yet.'));
    if (listError) node.append(' ', B('Retry', load));
  }

  function trainingLink(item) {
    const button = B('View weekly training', () => {
      window.switchTab('tab-weekly-reports');
      openPlacement(item.placementId);
    });
    button.className = 'bw-btn-mini';
    button.setAttribute('aria-label', 'View weekly training for ' + item.studentName);
    return button;
  }

  function progressLink(item) {
    const button = B('View progress', () => openProgress(item.placementId));
    button.className = 'bw-btn-mini';
    button.setAttribute('aria-label', 'View progress for ' + item.studentName);
    return button;
  }

  function openProgress(id) {
    const body = E('div', null, 'company-progress-detail');
    const modal = dialog('Placement progress', body);
    async function refresh() {
      body.replaceChildren(muted('Loading training progress…'));
      try {
        const placement = await api.get(placementUrl(id));
        const list = E('ul');
        placement.weeks.forEach(week => {
          const completed = week.tasks.filter(task => task.latestOutcome === 'Completed').length;
          const awaiting = week.tasks.filter(task => task.submissions.length && !task.latestOutcome).length;
          list.append(A(E('li'), E('strong', 'Week ' + week.weekNumber + ' · ' + week.workTitle),
            muted((week.unlocked ? labels[week.status] : 'Locked') + ' · ' + completed + ' / ' + week.tasks.length +
              ' tasks completed' + (awaiting ? ' · ' + awaiting + ' awaiting company review' : '') +
              ' · ' + (week.verifiedHours ?? 0) + ' h verified')));
        });
        const weekly = B('Open weekly training', () => {
          modal.close();
          window.switchTab('tab-weekly-reports');
          openPlacement(id);
        }, true);
        body.replaceChildren(E('h3', placement.studentName), muted(placement.roleTitle + ' · ' + placement.collegeName),
          muted(weeks(placement) + ' · ' + hours(placement)), list, weekly);
        const redraw = { onChange: () => { refresh(); load(); } };
        const endStatus = window.BridgewayPlacementEnd?.banner(placement, redraw);
        if (endStatus) body.prepend(endStatus);
        const endMenu = window.BridgewayPlacementEnd?.trigger(placement, redraw);
        const name = body.querySelector('h3');
        if (endMenu && name) name.replaceWith(A(E('div', null, 'placement-end-card-head'), name, endMenu));
      } catch (error) {
        body.replaceChildren(E('p', error.message, 'cycle-form-error'), B('Retry', refresh));
      }
    }
    refresh();
  }

  function markSelected() {
    for (const button of directory.children) {
      const selected = button.dataset.weeklyId === selectedId;
      button.classList.toggle('is-active', selected);
      button.setAttribute('aria-pressed', String(selected));
    }
  }

  function renderLists() {
    const focus = directory.contains(document.activeElement) && document.activeElement.dataset.weeklyId;
    const name = item => A(E('td'), E('strong', item.studentName));
    roster.replaceChildren(...placements.filter(item => matches(item, 'acceptedStudentSearch') && (!activeOnly || item.status === 'Active')).map(item => {
      const row = A(E('tr'), name(item), E('td', item.roleTitle), E('td', day(item.startDate)),
        A(E('td'), E('strong', hours(item)), E('small', weeks(item))),
        A(E('td'), A(E('div', null, 'placement-standing'), status(item.status), window.BridgewayPlacementEnd?.flag(item))), A(E('td'), trainingLink(item)));
      row.dataset.status = item.status.toLowerCase();
      row.dataset.studentId = item.studentId;
      return row;
    }));
    monitor.replaceChildren(...placements.filter(item => matches(item, 'companyProgressSearch')).map(item =>
      A(E('tr'), name(item), A(E('td'), E('strong', item.roleTitle), E('small', item.status)),
        E('td', weeks(item)), E('td', hours(item)), A(E('td'), progressLink(item)))));
    [roster, monitor].forEach(body => {
      const headings = body.closest('table').tHead.rows[0].cells;
      [...body.rows].forEach(row => [...row.cells].forEach((cell, index) => {
        cell.dataset.label = headings[index].textContent;
      }));
    });
    directory.replaceChildren(...placements.filter(item => matches(item, 'weeklyStudentSearch')).map(item => {
      const button = A(B('', () => openPlacement(item.placementId)), E('strong', item.studentName, 'bw-intern-status-name'),
        E('span', item.roleTitle, 'bw-intern-status-role'), E('small', weeks(item)));
      button.className = 'company-student-button bw-intern-status-card';
      button.dataset.weeklyId = item.placementId;
      button.setAttribute('aria-controls', 'companyWeeklyDetail');
      return button;
    }));
    markSelected();
    if (focus) [...directory.children].find(button => button.dataset.weeklyId === focus)?.focus();
    listState('acceptedStudentsEmpty', roster.rows.length, 'No interns match this search or filter.');
    listState('companyProgressState', monitor.rows.length, 'No matching placements.');
    listState('weeklyStudentsEmpty', directory.childElementCount, 'No matching students.');
  }

  async function load() {
    const version = ++listVersion;
    loading = true;
    listError = '';
    if (!placements.length) renderLists();
    try {
      const items = await api.get(base);
      if (version !== listVersion) return;
      placements = items;
      document.dispatchEvent(new Event('bridgeway:dashboard-refresh'));
    } catch (error) {
      if (version === listVersion) listError = error.message;
    } finally {
      if (version === listVersion) {
        loading = false;
        renderLists();
        document.dispatchEvent(new CustomEvent('bridgeway:company-placements', { detail: { placements, error: listError } }));
      }
    }
  }

  const placementUrl = id => base + '/' + id;
  async function openPlacement(id, refresh = false) {
    if (saving || !placements.some(item => item.placementId === id)) return;
    const version = ++detailVersion;
    if (selectedId !== id) {
      selectedId = id;
      record = weekId = taskId = undefined;
    }
    byId('companyWeeklyPrompt').hidden = true;
    byId('companyWeeklyDetail').hidden = false;
    markSelected();
    if (!refresh || !record) detail.replaceChildren(muted('Loading training record…'));
    detail.setAttribute('aria-busy', 'true');
    try {
      const current = await api.get(placementUrl(id));
      if (version !== detailVersion) return;
      record = current;
      renderWeek();
    } catch (error) {
      if (version !== detailVersion) return;
      detail.replaceChildren(E('p', error.message, 'cycle-form-error'), B('Retry', () => openPlacement(id)));
    } finally {
      if (version === detailVersion) detail.removeAttribute('aria-busy');
    }
  }

  const errorLine = () => {
    const error = E('p', '', 'cycle-form-error');
    error.setAttribute('role', 'alert');
    return error;
  };

  async function write(controls, error, request, onSave, onConflict = renderWeek) {
    if (saving || detail.hasAttribute('aria-busy')) return;
    saving = controls.disabled = true;
    error.replaceChildren();
    try {
      record = await request();
      onSave?.();
      renderWeek();
      load();
    } catch (problem) {
      error.textContent = problem.message;
      if (problem.code === 'conflict' || problem.status === 409) {
        try {
          record = await api.get(placementUrl(selectedId));
          onConflict();
          load();
        } catch (refreshError) {
          error.append(E('span', refreshError.message));
        }
      }
    } finally {
      saving = controls.disabled = false;
    }
  }

  function formFor(label, inputs, request, { blocked = false, saved, refreshed } = {}) {
    const form = E('form', null, 'cycle-form');
    const submit = E('button', label, 'cycle-button is-primary');
    submit.type = 'submit';
    submit.disabled = blocked;
    const fields = A(E('fieldset', null, 'company-training-fields'), ...inputs, submit);
    const error = errorLine();
    form.append(fields, error);
    form.addEventListener('submit', event => {
      event.preventDefault();
      if (submit.disabled) return;
      write(fields, error, request, () => {
        form.dataset.committed = 'true';
        window.BridgewayUX?.remember(form);
        saved?.();
      }, () => {
        const target = refreshed?.(error) || error;
        target.append(E('span', ' The training record was refreshed. Your draft is still available.'));
      });
    });
    return form;
  }

  function edit(title, label, inputs, request, current = () => true) {
    const form = formFor(label, inputs, request, {
      saved: () => modal.close(),
      refreshed: () => {
        renderWeek();
        if (!current()) form.querySelector('button[type="submit"]').disabled = true;
      }
    });
    const modal = dialog(title, form);
    modal.addEventListener('cancel', event => { if (saving) event.preventDefault(); }, true);
    modal.querySelector('header button').addEventListener('click', event => {
      if (saving) event.stopImmediatePropagation();
    }, true);
  }

  const currentWeek = () => record.weeks.find(item => item.weekId === weekId);
  const planOpen = () => currentWeek()?.planEditable;
  const workOpen = () => planOpen() && currentWeek().unlocked;

  function editPlan(week, url) {
    const title = field('Week title', week.workTitle);
    Object.assign(title.input, { required: true, maxLength: 160 });
    const list = E('div', null, 'company-plan-objectives');
    const add = B('Add objective', () => addObjective().focus());
    function addObjective(objective = {}) {
      const input = field('Objective', objective.text || '');
      Object.assign(input.input, { required: true, maxLength: 500 });
      const row = A(E('div', null, 'cycle-plan-basics'), input.wrap, B('Remove objective', () => {
        row.remove();
        add.disabled = false;
        add.focus();
      }));
      row.dataset.objectiveId = objective.objectiveId || '';
      list.append(row);
      add.disabled = list.children.length >= 20;
      return input.input;
    }
    week.objectives.forEach(addObjective);
    if (!week.objectives.length) addObjective();
    edit('Edit weekly plan', 'Save weekly plan', [title.wrap, list, add], () => api.put(url + '/plan', {
      title: title.input.value,
      objectives: [...list.children].map(row => ({ objectiveId: row.dataset.objectiveId || null, text: row.querySelector('input').value }))
    }), planOpen);
  }

  function objectives(week, url) {
    const panel = A(E('section', null, 'company-week-objectives'), E('h3', 'Weekly objectives'));
    if (!week.objectives.length) panel.append(muted('No objectives planned for this week.'));
    week.objectives.forEach(objective => {
      const item = A(E('div', null, 'cycle-objective'), E('strong', objective.text));
      if (week.unlocked) item.append(status(objective.isComplete ? 'Completed' : 'Not completed'));
      if (objective.evidence) item.append(E('p', objective.evidence, 'cycle-evidence'));
      if (workOpen()) item.append(B('Record result', () => {
        const complete = field('Completed', '', 'checkbox');
        complete.input.checked = objective.isComplete;
        const evidence = field('Evidence (optional)', objective.evidence || '', 'textarea');
        evidence.input.maxLength = 500;
        edit('Record objective result', 'Save result', [E('p', objective.text), complete.wrap, evidence.wrap],
          () => api.put(url + '/objectives/' + objective.objectiveId, { isComplete: complete.input.checked, evidence: evidence.input.value || null }), workOpen);
      }));
      panel.append(item);
    });
    return panel;
  }

  function editTask(url, task) {
    const title = field('Task title', task?.title || '');
    const instructions = field('Instructions (optional)', task?.instructions || '', 'textarea');
    const due = field('Due date (optional)', task?.dueDate || '', 'date');
    Object.assign(title.input, { required: true, maxLength: 120 });
    instructions.input.maxLength = 2000;
    edit(task ? 'Edit task' : 'Add task', 'Save task', [title.wrap, instructions.wrap, due.wrap], () => {
      const body = { title: title.input.value, instructions: instructions.input.value || null, dueDate: due.input.value || null };
      return task ? api.put(url + '/' + task.taskId, body) : api.post(url, body);
    }, planOpen);
  }

  function remove(label, message, url, error) {
    const button = B(label, async () => {
      if (saving || !await window.BridgewayUX.confirmAction({ title: label + '?', message, action: label })) return;
      write(button, error, () => api.request('DELETE', url), undefined, () => {
        renderWeek();
        say(error.textContent);
      });
    });
    button.dataset.confirmation = 'custom';
    return button;
  }

  const fileText = file => file.fileName + ' (' + file.byteSize.toLocaleString() + ' bytes)';
  function fileEntry(file) {
    const text = fileText(file);
    return file.storageState === 'Available'
      ? Object.assign(E('a', text), { href: '/api/training/files/' + encodeURIComponent(file.fileId), download: file.fileName })
      : E('span', text + ' · Download unavailable');
  }

  function attachments(task, taskUrl, weekUrl, error) {
    const panel = A(E('section', null, 'weekly-task-attachments'), E('h4', 'Task PDFs'));
    task.files.forEach(file => {
      const row = A(E('div', null, 'cycle-actions'), fileEntry(file));
      if (planOpen()) row.append(remove('Remove PDF', 'Remove ' + file.fileName + ' from this task?', weekUrl + '/files/' + file.fileId, error));
      panel.append(row);
    });
    if (!task.files.length) panel.append(muted('No PDFs attached.'));
    if (planOpen()) panel.append(B('Attach PDF', () => {
      const pdf = field('PDF file', '', 'file');
      Object.assign(pdf.input, { accept: '.pdf,application/pdf', required: true });
      edit('Attach task PDF', 'Attach PDF', [pdf.wrap, muted('Choose a PDF up to 1 MB.')],
        async () => api.post(taskUrl + '/files', await api.pdfUpload(pdf.input.files[0])), planOpen);
    }));
    return panel;
  }

  function review(task, submission) {
    const outcome = select('Outcome', [['Completed', 'Completed'], ['Changes requested', 'Revision requested']], 'Completed');
    const feedback = field('Feedback', '', 'textarea');
    feedback.input.maxLength = 3000;
    outcome.input.addEventListener('change', () => { feedback.input.required = outcome.input.value === 'Changes requested'; });
    edit('Review student submission', 'Save review', [outcome.wrap, feedback.wrap],
      () => api.put('/api/submissions/' + submission.submissionId + '/review', { outcome: outcome.input.value, feedback: feedback.input.value || null }),
      () => {
        const latest = currentWeek()?.tasks.find(item => item.taskId === task.taskId)?.submissions.at(-1);
        return workOpen() && latest?.submissionId === submission.submissionId && !latest.outcome;
      });
  }

  function submissions(task) {
    const panel = A(E('section', null, 'weekly-task-submission'), E('h4', 'Student submissions'));
    if (!task.submissions.length) panel.append(muted('No work submitted yet.'));
    [...task.submissions].reverse().forEach((submission, index) => {
      const entry = E('details', null, 'company-training-history');
      entry.open = index === 0;
      entry.append(E('summary', 'Version ' + submission.versionNumber + ' · ' + (submission.outcome || 'Awaiting review')),
        muted('Submitted ' + day(submission.submittedAt) + ' · Task revision ' + submission.taskRevision));
      if (submission.description) entry.append(E('p', submission.description, 'weekly-task-instructions'));
      if (submission.workUrl) {
        if (/^https?:\/\//i.test(submission.workUrl)) entry.append(Object.assign(E('a', 'Open work link'),
          { href: submission.workUrl, target: '_blank', rel: 'noopener noreferrer' }));
        else entry.append(E('p', submission.workUrl));
      }
      submission.files.forEach(file => entry.append(A(E('p'), fileEntry(file))));
      if (submission.feedback) entry.append(E('p', submission.feedback, 'cycle-evidence'));
      if (workOpen() && index === 0 && !submission.outcome) entry.append(B('Review submission', () => review(task, submission), true));
      panel.append(entry);
    });
    return panel;
  }

  function tasks(week, url) {
    const heading = A(E('header', null, 'cycle-heading weekly-tasks-heading'), E('h3', 'Assigned tasks'));
    const panel = A(E('section', null, 'weekly-tasks'), heading);
    if (planOpen()) heading.append(B('Add task', () => editTask(url + '/tasks'), true));
    if (!week.tasks.length) panel.append(muted('No tasks assigned for this week.'));
    week.tasks.forEach(task => {
      const taskUrl = url + '/tasks/' + task.taskId;
      const entry = E('details', null, 'weekly-task-row company-training-history');
      entry.open = taskId === task.taskId;
      entry.addEventListener('toggle', () => {
        if (!entry.isConnected) return;
        if (entry.open) taskId = task.taskId;
        else if (taskId === task.taskId) taskId = undefined;
      });
      const state = task.latestOutcome || (task.submissions.length ? 'Awaiting review' : 'Assigned');
      entry.append(A(E('summary'), E('strong', task.title), status(state)));
      if (task.instructions) entry.append(E('p', task.instructions, 'weekly-task-instructions'));
      if (task.dueDate) entry.append(muted('Due ' + day(task.dueDate)));
      const error = errorLine();
      if (planOpen()) entry.append(A(E('div', null, 'cycle-actions weekly-task-actions'), B('Edit task', () => editTask(url + '/tasks', task)),
        remove('Remove task', 'Remove “' + task.title + '” from this week?', taskUrl, error)));
      entry.append(attachments(task, taskUrl, url, error), submissions(task), error);
      panel.append(entry);
    });
    return panel;
  }

  function report(week, url) {
    const panel = A(E('section', null, 'company-week-report'), A(E('header', null, 'company-report-heading'),
      E('h3', 'Weekly report'), status(labels[week.status])),
      muted(week.allocatedHours + ' agreed hours · ' + (week.verifiedHours ?? 0) + ' verified hours'));
    if (workOpen() || drafts.has(week.weekId)) {
      const feedback = field('Weekly feedback', drafts.get(week.weekId) ?? week.reports.at(-1)?.companyFeedback ?? '', 'textarea');
      Object.assign(feedback.input, { maxLength: 3000, required: true, readOnly: !workOpen() });
      feedback.input.addEventListener('input', () => drafts.set(week.weekId, feedback.input.value));
      const pending = week.tasks.filter(task => task.latestOutcome !== 'Completed').length;
      if (pending && workOpen()) panel.append(E('p', pending + ' active ' + (pending === 1 ? 'task needs' : 'tasks need') +
        ' a latest company review of Completed before you can submit this report.', 'company-report-task-gate'));
      if (!workOpen()) panel.append(muted('This week is read-only. You can still copy your draft feedback.'));
      panel.append(formFor(week.status === 'Revision' ? 'Resubmit report' : 'Submit report', [feedback.wrap], () => {
        drafts.set(week.weekId, feedback.input.value);
        return api.post(url + '/report', { feedback: feedback.input.value });
      }, {
        blocked: !workOpen() || pending > 0,
        saved: () => { drafts.delete(week.weekId); say('Weekly report submitted for supervisor review.'); },
        refreshed: error => {
          const message = error.textContent;
          renderWeek();
          const updated = detail.querySelector('.company-week-report .cycle-form-error') || errorLine();
          if (!updated.isConnected) detail.querySelector('.company-week-report').append(updated);
          updated.textContent = message;
          return updated;
        }
      }));
    } else if (!week.reports.length) panel.append(muted('No report has been submitted for this week.'));
    [...week.reports].reverse().forEach((item, index) => {
      const entry = E('details', null, 'company-training-history');
      entry.open = index === 0;
      entry.append(E('summary', 'Report ' + item.submissionNumber + ' · ' + (item.decision || 'In review')),
        muted(day(item.submittedAt) + ' · ' + item.reportedHours + ' reported hours'));
      if (item.companyFeedback) entry.append(E('p', item.companyFeedback, 'company-report-feedback'));
      if (item.objectives.length) {
        entry.append(E('h4', 'Reported objectives'), A(E('ul'), ...item.objectives.map(objective =>
          A(E('li'), E('strong', objective.text), muted(objective.isComplete ? 'Completed' : 'Not completed'),
            objective.evidence ? E('p', objective.evidence, 'cycle-evidence') : null))));
      }
      if (item.notes) entry.append(E('h4', 'Supervisor review'), E('p', item.notes, 'cycle-evidence'));
      panel.append(entry);
    });
    return panel;
  }

  function renderWeek() {
    detail.replaceChildren(A(E('header', null, 'cycle-heading'),
      A(E('div'), E('h2', record.studentName), muted(record.roleTitle + ' · ' + record.collegeName)),
      A(E('div'), status(record.status), muted(hours(record)))));
    if (record.endDate) detail.append(E('p', 'Ended ' + day(record.endDate) + (record.endReason ? ' · ' + record.endReason : ''), 'cycle-callout'));
    const week = currentWeek() || record.weeks.find(item => item.status === 'Revision')
      || record.weeks.find(item => item.unlocked && item.status === 'Draft') || record.weeks.at(-1);
    if (!week) {
      detail.append(muted('There are no scheduled weeks for this placement.'));
      return;
    }
    weekId = week.weekId;
    const rail = E('div', null, 'cycle-weeks');
    rail.setAttribute('aria-label', 'Training weeks');
    record.weeks.forEach(item => {
      const button = A(B('', () => {
        if (saving || weekId === item.weekId) return;
        weekId = item.weekId;
        taskId = undefined;
        renderWeek();
        detail.querySelector('.cycle-weeks [aria-pressed="true"]')?.focus();
      }), E('span', 'Week ' + item.weekNumber), E('small', item.unlocked ? labels[item.status] : 'Locked'));
      button.setAttribute('aria-pressed', String(item.weekId === weekId));
      rail.append(button);
    });
    const url = '/api/weeks/' + weekId;
    const header = A(E('header', null, 'cycle-heading'), A(E('div'), E('h3', 'Week ' + week.weekNumber + ' · ' + week.workTitle),
      muted(week.allocatedHours + ' allocated hours · Plan revision ' + week.planRevision)));
    if (planOpen()) header.append(B('Edit weekly plan', () => editPlan(week, url)));
    detail.append(rail, header);
    if (!week.unlocked) detail.append(E('p', 'Work opens after Week ' + (week.weekNumber - 1) + ' is submitted.' +
      (planOpen() ? ' You can still edit the plan and tasks.' : ''), 'cycle-callout'));
    detail.append(A(E('div', null, 'company-week-layout'),
      A(E('div', null, 'company-week-main'), objectives(week, url), tasks(week, url)), report(week, url)));
  }

  byId('clearCompanyWeekly').addEventListener('click', () => {
    if (saving) return;
    ++detailVersion;
    selectedId = record = weekId = taskId = undefined;
    detail.replaceChildren();
    detail.removeAttribute('aria-busy');
    byId('companyWeeklyDetail').hidden = true;
    byId('companyWeeklyPrompt').hidden = false;
    markSelected();
    byId('weeklyStudentSearch').focus();
  });
  ['acceptedStudentSearch', 'weeklyStudentSearch', 'companyProgressSearch'].forEach(id => byId(id).addEventListener('input', renderLists));
  document.querySelectorAll('[data-accepted-filter]').forEach(button => button.addEventListener('click', () => {
    activeOnly = button.dataset.acceptedFilter === 'active';
    document.querySelectorAll('[data-accepted-filter]').forEach(filter => {
      filter.classList.toggle('is-active', filter === button);
      filter.setAttribute('aria-pressed', String(filter === button));
    });
    renderLists();
  }));
  ['tab-accepted-students', 'tab-progress-monitor', 'tab-weekly-reports', 'tab-final-evaluation'].forEach(id => {
    const tab = byId(id);
    let active = tab.classList.contains('is-active');
    new MutationObserver(() => {
      const open = tab.classList.contains('is-active');
      if (open && !active) {
        load();
        if (id === 'tab-weekly-reports' && selectedId && !detail.hasAttribute('aria-busy')) openPlacement(selectedId, true);
      }
      active = open;
    }).observe(tab, { attributes: true, attributeFilter: ['class'] });
  });
  window.BridgewayCompanyTraining = { load };
  load();
});
