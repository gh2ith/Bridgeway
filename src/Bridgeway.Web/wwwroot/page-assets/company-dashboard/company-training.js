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
  let listVersion = 0, detailVersion = 0, activeOnly = false, justCompleted;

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

  const icons = {
    done: 'M5 12.5l4.5 4.5L19 7.5',
    review: 'M2.5 12S6 5.5 12 5.5 21.5 12 21.5 12 18 18.5 12 18.5 2.5 12 2.5 12ZM12 9.5a2.5 2.5 0 1 0 0 5 2.5 2.5 0 0 0 0-5Z',
    changes: 'M9 14L4 9l5-5M4 9h10a5.5 5.5 0 0 1 0 11h-3',
    open: 'M12 5a7 7 0 1 0 0 14 7 7 0 0 0 0-14Z',
    more: 'M6 9l6 6 6-6',
    add: 'M12 5v14M5 12h14'
  };
  function icon(name) {
    const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
    const path = document.createElementNS('http://www.w3.org/2000/svg', 'path');
    svg.setAttribute('viewBox', '0 0 24 24');
    svg.setAttribute('aria-hidden', 'true');
    path.setAttribute('d', icons[name]);
    svg.append(path);
    return svg;
  }
  const mark = state => A(E('span', null, 'week-mark'), icon(state));

  // The heading, count and one segment per item are shared by objectives and tasks.
  function weekHeading(title, done, total) {
    const bar = E('div', null, 'week-progress');
    bar.setAttribute('aria-hidden', 'true');
    for (let index = 0; index < total; index++) bar.append(E('span', null, index < done ? 'is-done' : ''));
    const finished = total > 0 && done === total;
    return A(E('header', null, 'week-list-heading' + (finished ? ' is-finished' : '')),
      A(E('div'), E('h3', title), total ? E('p', finished ? (total === 1 ? 'Completed' : 'All ' + total + ' completed') : done + ' of ' + total + ' completed') : null),
      total ? bar : null);
  }

  function editObjective(objective, url) {
    const complete = field('Completed', '', 'checkbox');
    complete.input.checked = objective.isComplete;
    const evidence = field('Evidence (optional)', objective.evidence || '', 'textarea');
    evidence.input.maxLength = 500;
    edit('Record objective result', 'Save result', [E('p', objective.text), complete.wrap, evidence.wrap],
      () => api.put(url, { isComplete: complete.input.checked, evidence: evidence.input.value || null }), workOpen);
  }

  function objectives(week, url) {
    const done = week.objectives.filter(objective => objective.isComplete).length;
    const panel = A(E('section', null, 'company-week-objectives'), weekHeading('Weekly objectives', done, week.objectives.length));
    if (!week.objectives.length) panel.append(E('p', planOpen()
      ? 'No objectives yet. Use “Edit weekly plan” to add what the student should achieve.'
      : 'No objectives were planned for this week.', 'week-empty'));
    const error = errorLine();
    const list = E('ul', null, 'week-list');
    week.objectives.forEach(objective => {
      const objectiveUrl = url + '/objectives/' + objective.objectiveId;
      const state = objective.isComplete ? 'done' : 'open';
      const item = E('li', null, 'week-item objective-item');
      item.dataset.state = state;
      if (justCompleted === objective.objectiveId) item.classList.add('is-fresh');
      let control = mark(state);
      if (workOpen()) {
        control = A(B('', async () => {
          const isComplete = !objective.isComplete;
          justCompleted = isComplete ? objective.objectiveId : undefined;
          await write(control, error, () => api.put(objectiveUrl, { isComplete, evidence: objective.evidence || null }), undefined, () => {
            renderWeek();
            say(error.textContent);
          });
          justCompleted = undefined;
          detail.querySelector('[data-objective-toggle="' + objective.objectiveId + '"]')?.focus();
        }), mark(state));
        control.className = 'objective-toggle';
        control.dataset.objectiveToggle = objective.objectiveId;
        control.setAttribute('aria-pressed', String(objective.isComplete));
        control.setAttribute('aria-label', 'Completed: ' + objective.text);
        control.title = objective.isComplete ? 'Mark as not completed' : 'Mark as completed';
      }
      const copy = A(E('div', null, 'week-copy'), E('strong', objective.text));
      if (week.unlocked && !workOpen()) copy.append(E('span', objective.isComplete ? 'Completed' : 'Not completed', 'week-meta'));
      if (objective.evidence) copy.append(E('p', objective.evidence, 'objective-evidence'));
      item.append(control, copy);
      if (workOpen()) {
        const evidence = B(objective.evidence ? 'Edit evidence' : 'Add evidence', () => editObjective(objective, objectiveUrl));
        evidence.setAttribute('aria-label', evidence.textContent + ' for ' + objective.text);
        item.append(evidence);
      }
      list.append(item);
    });
    if (week.objectives.length) panel.append(list, error);
    return panel;
  }

  const fileSize = bytes => bytes < 1024 ? bytes + ' bytes' : bytes < 1024 * 1024 ? Math.round(bytes / 1024) + ' KB' : (bytes / 1024 / 1024).toFixed(1) + ' MB';

  // The real file input covers the drop area, so clicking, dropping, the keyboard and required-field checks all stay native.
  function filePicker(max) {
    const id = 'taskFiles-' + crypto.randomUUID();
    const label = A(E('label'), E('span', max > 1 ? 'Files' : 'File'));
    label.htmlFor = id;
    const input = E('input');
    Object.assign(input, { type: 'file', id, multiple: max > 1, accept: api.taskFileTypes, required: true });
    const hint = E('span', 'PDF, Word, Excel, PowerPoint, PNG, JPG, TXT, CSV or ZIP · ' + (max > 1 ? 'Up to ' + max + ' files, 1 MB each' : 'Up to 1 MB'));
    hint.id = id + '-hint';
    input.setAttribute('aria-describedby', hint.id);
    const zone = A(E('div', null, 'file-drop'), icon('add'), A(E('div'), E('strong', max > 1 ? 'Choose files or drop them here' : 'Choose a file or drop it here'), hint), input);
    const list = E('ul', null, 'file-chosen');
    const error = errorLine();
    let files = [];
    function show() {
      const chosen = new DataTransfer();
      files.forEach(file => chosen.items.add(file));
      input.files = chosen.files;
      list.replaceChildren(...files.map(file => {
        const drop = B('Remove', () => {
          files = files.filter(item => item !== file);
          error.replaceChildren();
          show();
          input.focus();
        });
        drop.setAttribute('aria-label', 'Remove ' + file.name);
        return A(E('li'), A(E('span'), E('strong', file.name), E('small', fileSize(file.size))), drop);
      }));
      input.dispatchEvent(new Event('input', { bubbles: true })); // refreshes the form's error summary
    }
    input.addEventListener('change', () => {
      const problems = [];
      for (const file of input.files) {
        const problem = api.taskFileProblem(file);
        if (problem) problems.push(problem);
        else if (max === 1) files = [file];
        else if (files.some(item => item.name === file.name && item.size === file.size)) continue;
        else if (files.length >= max) problems.push(file.name + ' was not added. The limit is ' + max + ' files.');
        else files.push(file);
      }
      error.textContent = problems.join(' ');
      show();
    });
    ['dragenter', 'dragover'].forEach(name => input.addEventListener(name, () => zone.classList.add('is-over')));
    ['dragleave', 'drop'].forEach(name => input.addEventListener(name, () => zone.classList.remove('is-over')));
    return { wrap: A(E('div', null, 'file-picker'), label, zone, list, error), upload: () => Promise.all(files.map(api.taskFileUpload)) };
  }

  function editTask(url, task) {
    const title = field('Task title', task?.title || '');
    const instructions = field('Instructions (optional)', task?.instructions || '', 'textarea');
    const due = field('Due date', task?.dueDate || '', 'date');
    Object.assign(title.input, { required: true, maxLength: 120 });
    instructions.input.maxLength = 2000;
    due.input.required = true;
    const files = task ? null : filePicker(5);
    edit(task ? 'Edit task' : 'Add task', 'Save task', [title.wrap, instructions.wrap, due.wrap, ...(files ? [files.wrap] : [])], async () => {
      const body = { title: title.input.value, instructions: instructions.input.value || null, dueDate: due.input.value };
      return task ? api.put(url + '/' + task.taskId, body) : api.post(url, { ...body, files: await files.upload() });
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

  const fileText = file => file.fileName + ' (' + fileSize(file.byteSize) + ')';
  function fileEntry(file) {
    const text = fileText(file);
    return file.storageState === 'Available'
      ? Object.assign(E('a', text), { href: '/api/training/files/' + encodeURIComponent(file.fileId), download: file.fileName })
      : E('span', text + ' · Download unavailable');
  }

  function attachments(task, taskUrl, weekUrl, error) {
    const heading = A(E('header'), E('h4', 'Task files'));
    const panel = A(E('section', null, 'task-section'), heading);
    if (planOpen()) heading.append(B('Attach file', () => {
      const file = filePicker(1);
      edit('Attach task file', 'Attach file', [file.wrap],
        async () => api.post(taskUrl + '/files', (await file.upload())[0]), planOpen);
    }));
    task.files.forEach(file => {
      const row = A(E('div', null, 'task-file'), fileEntry(file));
      // A task keeps at least one file, so the last one can only be replaced.
      if (planOpen() && task.files.length > 1) row.append(remove('Remove file', 'Remove ' + file.fileName + ' from this task?', weekUrl + '/files/' + file.fileId, error));
      panel.append(row);
    });
    if (!task.files.length) panel.append(muted('No files attached.'));
    return panel;
  }

  function submittedWork(submission) {
    const work = A(E('div', null, 'task-work'),
      muted('Version ' + submission.versionNumber + ' · Submitted ' + day(submission.submittedAt) + ' · Task revision ' + submission.taskRevision));
    if (submission.description) work.append(E('p', submission.description, 'weekly-task-instructions'));
    if (submission.workUrl) {
      if (/^https?:\/\//i.test(submission.workUrl)) work.append(Object.assign(E('a', 'Open work link'),
        { href: submission.workUrl, target: '_blank', rel: 'noopener noreferrer' }));
      else work.append(E('p', submission.workUrl));
    }
    submission.files.forEach(file => work.append(A(E('p'), fileEntry(file))));
    if (submission.feedback) work.append(A(E('div', null, 'task-feedback'), E('strong', 'Company feedback'), E('p', submission.feedback)));
    return work;
  }

  function review(task, submission) {
    const outcome = select('Outcome', [['Completed', 'Completed'], ['Changes requested', 'Revision requested']], 'Completed');
    const feedback = field('Feedback', '', 'textarea');
    feedback.input.maxLength = 3000;
    outcome.input.addEventListener('change', () => { feedback.input.required = outcome.input.value === 'Changes requested'; });
    edit('Review student submission', 'Save review', [E('h3', task.title), submittedWork(submission), outcome.wrap, feedback.wrap],
      () => api.put('/api/submissions/' + submission.submissionId + '/review', { outcome: outcome.input.value, feedback: feedback.input.value || null }),
      () => {
        const latest = currentWeek()?.tasks.find(item => item.taskId === task.taskId)?.submissions.at(-1);
        return workOpen() && latest?.submissionId === submission.submissionId && !latest.outcome;
      });
  }

  function submissions(task) {
    const panel = A(E('section', null, 'task-section'), E('h4', 'Student work'));
    const [latest, ...earlier] = [...task.submissions].reverse();
    panel.append(latest ? submittedWork(latest) : muted('No work submitted yet.'));
    earlier.forEach(submission => panel.append(A(E('details', null, 'company-training-history'),
      E('summary', 'Version ' + submission.versionNumber + ' · ' + (submission.outcome || 'Not reviewed')), submittedWork(submission))));
    return panel;
  }

  const taskStates = {
    review: { label: 'Awaiting review', order: 0 },
    changes: { label: 'Changes requested', order: 1 },
    open: { label: 'Assigned', order: 2 },
    done: { label: 'Completed', order: 3 }
  };
  function taskState(task) {
    if (task.latestOutcome === 'Completed') return 'done';
    if (task.latestOutcome) return 'changes';
    return task.submissions.length ? 'review' : 'open';
  }

  function taskCard(task, week, url) {
    const taskUrl = url + '/tasks/' + task.taskId;
    const state = taskState(task);
    const latest = task.submissions.at(-1);
    const today = new Date().toLocaleDateString('en-CA', { timeZone: 'Asia/Amman' });
    const late = week.unlocked && task.dueDate && task.dueDate < today && (state === 'open' || state === 'changes');
    const card = E('li', null, 'week-item task-card');
    card.dataset.state = state;

    const meta = A(E('span', null, 'week-meta'), E('span', taskStates[state].label, 'week-chip'));
    if (task.dueDate) meta.append(E('span', (late ? 'Overdue · ' : '') + 'Due ' + day(task.dueDate), late ? 'is-late' : ''));
    if (latest) meta.append(E('span', 'Version ' + latest.versionNumber + ' submitted ' + day(latest.submittedAt)));
    if (task.files.length) meta.append(E('span', task.files.length + (task.files.length === 1 ? ' file' : ' files')));

    const body = E('div', null, 'task-body');
    body.id = 'companyTask-' + task.taskId;
    const toggle = A(B('', () => {
      const open = body.hidden;
      body.hidden = !open;
      toggle.setAttribute('aria-expanded', String(open));
      if (open) taskId = task.taskId;
      else if (taskId === task.taskId) taskId = undefined;
    }), mark(state), A(E('span', null, 'week-copy'), E('strong', task.title), meta), icon('more'));
    toggle.className = 'task-toggle';
    toggle.setAttribute('aria-controls', body.id);
    body.hidden = taskId !== task.taskId;
    toggle.setAttribute('aria-expanded', String(!body.hidden));
    card.append(toggle);

    if (workOpen() && latest && !latest.outcome) {
      const button = B('Review work', () => review(task, latest), true);
      button.classList.add('task-review');
      button.setAttribute('aria-label', 'Review work for ' + task.title);
      card.append(button);
    }

    const error = errorLine();
    body.append(E('p', task.instructions || 'No instructions added.', task.instructions ? 'weekly-task-instructions' : 'cycle-muted'),
      submissions(task), attachments(task, taskUrl, url, error));
    if (planOpen()) body.append(A(E('div', null, 'cycle-actions weekly-task-actions'), B('Edit task', () => editTask(url + '/tasks', task)),
      remove('Remove task', 'Remove “' + task.title + '” from this week?', taskUrl, error)));
    body.append(error);
    card.append(body);
    return card;
  }

  function tasks(week, url) {
    const done = week.tasks.filter(task => taskState(task) === 'done').length;
    const panel = A(E('section', null, 'weekly-tasks'), weekHeading('Assigned tasks', done, week.tasks.length));
    // Work waiting for the company comes first; completed work moves to the end.
    if (week.tasks.length) panel.append(A(E('ul', null, 'week-list'), ...[...week.tasks]
      .sort((a, b) => taskStates[taskState(a)].order - taskStates[taskState(b)].order)
      .map(task => taskCard(task, week, url))));
    else if (!planOpen()) panel.append(E('p', 'No tasks were assigned for this week.', 'week-empty'));
    if (planOpen()) {
      const add = A(B('', () => editTask(url + '/tasks')), mark('add'), A(E('span', null, 'week-copy'),
        E('strong', week.tasks.length ? 'Add task' : 'Add the first task'),
        week.tasks.length ? null : E('span', 'Give the student something to work on this week.', 'week-meta')));
      add.className = 'task-add';
      panel.append(add);
    }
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
      if (pending && workOpen()) {
        const gate = E('p', pending + ' active ' + (pending === 1 ? 'task needs' : 'tasks need') +
          ' a latest company review of Completed before you can submit this report.', 'company-report-task-gate');
        gate.id = 'weeklyTaskGate';
        feedback.input.setAttribute('aria-describedby', gate.id);
        panel.append(gate);
      }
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
    rail.setAttribute('role', 'group');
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
    if (rail.scrollWidth > rail.clientWidth) {
      const active = rail.querySelector('[aria-pressed=true]');
      rail.scrollLeft = active.getBoundingClientRect().left - rail.getBoundingClientRect().left - (rail.clientWidth - active.offsetWidth) / 2;
    }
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
