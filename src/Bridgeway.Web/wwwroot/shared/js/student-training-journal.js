/* Student training reads placement, submission and completion records from the server. */
(() => {
  'use strict';

  const placementsUrl = '/api/placements';
  const weekLabels = { Draft: 'In progress', Submitted: 'In review', Revision: 'Revision requested', Verified: 'Verified' };
  const weekIcons = { Draft: 'circle', Submitted: 'clock', Revision: 'arrow-counterclockwise', Verified: 'check-lg' };
  const checklistLabels = {
    allWeeksVerified: 'All weekly reports verified',
    requiredHoursMet: 'Required training hours verified',
    allTasksCompleted: 'All assigned tasks completed',
    companyEvaluationSubmitted: 'Company evaluation submitted',
    academicAssessmentSubmitted: 'Academic assessment submitted',
    assessmentMatchesEvaluation: 'Academic assessment covers the latest company evaluation',
    allOutcomesMet: 'Academic assessment meets requirements'
  };
  const date = value => new Intl.DateTimeFormat('en-GB', {
    dateStyle: 'medium', timeZone: 'UTC'
  }).format(new Date(value));

  function mount(root, { E, A, B, field, dialog }, unappliedOpportunities) {
    const api = window.BridgewayApi;
    const icon = name => {
      const glyph = E('i', null, 'bi bi-' + name);
      glyph.setAttribute('aria-hidden', 'true');
      return glyph;
    };
    const muted = text => E('p', text, 'journal-muted');
    const facts = entries => A(E('dl', null, 'training-placement-details'),
      ...entries.map(([label, text]) => A(E('div'), E('dt', label), E('dd', text))));
    const drafts = new Map();
    const taskErrors = new Map();
    const shell = E('div', null, 'learning-journal');
    const notice = muted('');
    notice.setAttribute('role', 'status');
    const picker = E('select');
    const placementField = A(E('label', null, 'cycle-field journal-placement-picker'), E('span', 'Placement'), picker);
    placementField.hidden = true;
    const info = E('div');
    const retry = B('Retry loading training', loadPlacements);
    retry.hidden = true;
    shell.append(placementField, notice, retry, info);
    root.replaceChildren(shell);

    let placement, loading = false, submitting = false, loadedList = false, openTaskId;
    let selectedWeek = Number(new URLSearchParams(location.search).get('trainingWeek'));
    const unapplied = 'unapplied';
    let hasActive = false;
    picker.addEventListener('change', () => {
      selectedWeek = 0;
      loadPlacement(picker.value);
    });

    function updateMetrics(summary) {
      document.getElementById('kpiTrainingWeeks').textContent = summary ? `${summary.verifiedWeeks} / ${summary.totalWeeks}` : '—';
      document.getElementById('kpiTrainingHours').textContent = summary ? `${summary.verifiedHours} / ${summary.requiredHours} h` : '—';
    }

    async function loadPlacements() {
      if (loading || submitting) return;
      loading = picker.disabled = true;
      retry.hidden = true;
      notice.textContent = 'Loading training…';
      try {
        const records = await api.get(placementsUrl);
        const active = records.find(record => record.status === 'Active');
        hasActive = Boolean(active);
        const browsing = picker.value === unapplied && records.length > 0;
        const choice = records.find(record => record.placementId === picker.value) ?? active ?? records[0];
        picker.replaceChildren(...records.map(record => {
          const option = E('option', `${record.roleTitle} · ${record.companyName} · ${record.status} · ${date(record.startDate)}`);
          option.value = record.placementId;
          return option;
        }));
        if (records.length) picker.append(Object.assign(E('option', 'Not applied yet · New opportunities'), { value: unapplied }));
        placementField.hidden = !records.length;
        updateMetrics(choice);
        if (!loadedList && active && !location.hash) window.switchTab(root.id);
        loadedList = true;
        if (browsing) {
          picker.value = unapplied;
          showUnapplied();
        } else if (choice) {
          await loadDetail(choice.placementId);
        } else {
          placement = null;
          notice.textContent = '';
          info.replaceChildren(A(E('section', null, 'journal-empty'), icon('journal-bookmark'),
            E('h2', 'My training'),
            muted('No active placement yet. Your training starts after you accept an offer and your college activates it.')));
        }
      } catch (error) {
        displayLoadError(error);
      } finally {
        loading = picker.disabled = false;
      }
    }

    // This is a browsing view, never a placement ID or a change to the student's record.
    async function showUnapplied() {
      placement = null;
      updateMetrics(null);
      notice.textContent = '';
      retry.hidden = true;
      const section = A(E('section', null, 'journal-week'), E('h2', 'Opportunities you haven’t applied to'),
        muted(hasActive ? 'You can apply while training. A company cannot offer you another placement while your current one is active.'
          : 'Choose an internship to review its requirements and apply.'));
      const pending = muted('Loading opportunities…');
      pending.setAttribute('role', 'status');
      section.append(pending);
      info.replaceChildren(section);
      try {
        pending.replaceWith(await unappliedOpportunities());
      } catch (error) {
        if (info.contains(section)) {
          pending.remove();
          displayLoadError(error);
        }
      }
    }

    async function loadDetail(id) {
      picker.value = id;
      const record = await api.get(`${placementsUrl}/${encodeURIComponent(id)}`);
      placement = record;
      notice.textContent = '';
      retry.hidden = true;
      updateMetrics(record);
      render();
    }

    function displayLoadError(error) {
      notice.textContent = error.message;
      retry.hidden = false;
    }

    async function loadPlacement(id) {
      if (loading || submitting) return;
      if (id === unapplied) return showUnapplied();
      loading = picker.disabled = true;
      notice.textContent = 'Loading placement…';
      retry.hidden = true;
      if (placement?.placementId !== id) {
        placement = null;
        updateMetrics(null);
        info.replaceChildren();
      }
      try {
        await loadDetail(id);
      } catch (error) {
        displayLoadError(error);
      } finally {
        loading = picker.disabled = false;
      }
    }

    // The shared certificate drawing: the same picture for the preview, the larger view and the PDF,
    // with the serial watermark and the three signatures.
    function certificateCard(certificate) {
      return window.BridgewayCertificate.card(certificate);
    }

    function openRecord(record) {
      const content = E('div', null, 'journal-record');
      const state = muted('');
      state.setAttribute('role', 'status');
      const again = B('Retry loading completion', loadCompletion);
      content.append(facts([
        ['Placement', `${record.roleTitle} at ${record.companyName}`], ['Status', record.status],
        ['Start date', date(record.startDate)], ...(record.endDate ? [['End date', date(record.endDate)]] : []),
        ['Verified hours', `${record.verifiedHours} of ${record.requiredHours}`],
        ['Verified weeks', `${record.verifiedWeeks} of ${record.totalWeeks}`]
      ]), state, again);
      dialog('Your training record', content);
      loadCompletion();

      async function loadCompletion() {
        again.hidden = true;
        state.textContent = 'Loading completion…';
        try {
          const completion = await api.get(`${placementsUrl}/${encodeURIComponent(record.placementId)}/completion`);
          if (!content.isConnected) return;
          const checklist = E('ul', null, 'journal-checklist');
          Object.entries(checklistLabels).forEach(([key, label]) => {
            const met = completion.checklist[key];
            checklist.append(A(E('li'), icon(met ? 'check-circle' : 'circle'), E('span', `${label} — ${met ? 'Met' : 'Pending'}`)));
          });
          state.textContent = '';
          content.append(E('h3', 'Completion checklist'), checklist,
            completion.certificate ? certificateCard(completion.certificate) : muted('Your certificate will appear here after your college confirms completion.'));
        } catch (error) {
          state.textContent = error.message;
          again.hidden = false;
        }
      }
    }

    // A completed placement leads with a slim certificate card (thumbnail, serial, actions), so the student finds it
    // without opening the training record. The full-size certificate opens on request.
    function certificateSection(record) {
      const title = A(E('h2'), icon('patch-check-fill'), 'Training completed');
      title.id = 'journal-certificate-title';
      const detail = E('p', 'Loading your certificate…');
      detail.setAttribute('role', 'status');
      const section = A(E('section', null, 'certificate-compact journal-certificate'), A(E('div', null, 'cycle-heading'), title, detail));
      section.setAttribute('aria-labelledby', title.id);
      api.get(`${placementsUrl}/${encodeURIComponent(record.placementId)}/completion`).then(completion => {
        if (!section.isConnected) return;
        const certificate = completion.certificate;
        if (!certificate) {
          detail.textContent = 'Your certificate will appear here after your college confirms completion.';
          return;
        }
        const signed = certificate.signatures?.length === 3 ? ' · Signed by your company, supervisor and college' : '';
        detail.textContent = `Certificate ${certificate.serialNumber} · Issued ${date(certificate.issuedAt)}${signed}`;
        const showLarge = () => {
          const content = A(E('div', null, 'bw-certificate-large'), window.BridgewayCertificate.render(certificate).canvas);
          dialog('Completion certificate', content)?.classList?.add('bw-certificate-dialog');
        };
        const thumbnail = B('', showLarge);
        thumbnail.className = 'certificate-preview';
        thumbnail.setAttribute('aria-label', 'View certificate');
        thumbnail.append(window.BridgewayCertificate.render(certificate).canvas);
        const view = B('View', showLarge);
        view.className = 'cycle-button';
        const save = B('Download PDF', async () => {
          save.disabled = true;
          try { await window.BridgewayCertificate.download(certificate); } finally { save.disabled = false; }
        });
        save.className = 'cycle-button is-primary';
        section.prepend(thumbnail);
        section.append(A(E('div', null, 'certificate-actions'), view, save));
      }, error => {
        detail.textContent = error.message;
        section.append(A(E('div', null, 'certificate-actions'),
          B('Retry loading certificate', () => section.replaceWith(certificateSection(record)))));
      });
      return section;
    }

    function filesList(files) {
      return A(E('ul', null, 'journal-files'), ...files.map(file => {
        const text = `${file.fileName} (${file.byteSize.toLocaleString()} bytes)`;
        if (!file.fileId) return E('li', text);
        if (file.storageState !== 'Available') return E('li', text + ' · Download unavailable');
        const link = Object.assign(E('a', text), {
          href: '/api/training/files/' + encodeURIComponent(file.fileId),
          download: file.fileName
        });
        link.prepend(icon('download'));
        return A(E('li'), link);
      }));
    }

    function versionHistory(task) {
      const history = E('div', null, 'journal-versions');
      [...task.submissions].reverse().forEach(submission => {
        const entry = E('details');
        entry.open = submission.versionNumber === task.submissions.at(-1).versionNumber;
        entry.append(A(E('summary'), icon('chevron-down'), E('strong', `Version ${submission.versionNumber}`),
          E('span', date(submission.submittedAt)), E('span', submission.outcome || 'Awaiting company review')));
        if (submission.description) entry.append(E('p', submission.description, 'journal-feedback-content'));
        if (submission.workUrl) {
          const link = E('a', submission.workUrl);
          if (/^https?:\/\//i.test(submission.workUrl)) {
            link.href = submission.workUrl;
            link.target = '_blank';
            link.rel = 'noopener noreferrer';
            entry.append(link);
          }
        }
        if (submission.files.length) entry.append(filesList(submission.files));
        if (submission.feedback) entry.append(E('h4', 'Company task feedback'), E('p', submission.feedback, 'journal-feedback-content'));
        history.append(entry);
      });
      return history;
    }

    function submissionForm(task) {
      const saved = drafts.get(task.taskId);
      const draft = saved || { description: '', workUrl: '', files: [] };
      const form = E('form', null, 'weekly-task-form journal-submission');
      const description = field('Describe your work', draft.description, 'textarea');
      description.input.maxLength = 3000;
      const workUrl = field('Work link (optional)', draft.workUrl, 'url');
      workUrl.input.maxLength = 2048;
      const pdf = field('PDF attachments (optional)', '', 'file');
      pdf.input.accept = '.pdf,application/pdf';
      pdf.input.multiple = true;
      const selectedFiles = E('div');
      const clear = B('Remove selected PDFs', () => {
        pdf.input.value = '';
        draft.files = [];
        saveDraft();
        showFiles();
      });
      const submit = E('button', task.submissions.length ? 'Submit revision' : 'Submit work', 'cycle-button is-primary');
      submit.type = 'submit';
      const error = E('p', taskErrors.get(task.taskId) || '', 'cycle-form-error');
      error.setAttribute('role', 'alert');
      function saveDraft() {
        draft.description = description.input.value;
        draft.workUrl = workUrl.input.value;
        if (draft.description || draft.workUrl || draft.files.length) drafts.set(task.taskId, draft);
        else drafts.delete(task.taskId);
      }
      function showFiles() {
        selectedFiles.replaceChildren();
        if (draft.files.length) selectedFiles.append(filesList(draft.files.map(file => ({ fileName: file.name, byteSize: file.size }))), clear);
      }
      form.addEventListener('input', saveDraft);
      pdf.input.addEventListener('change', () => {
        if (!pdf.input.files.length) return;
        draft.files = [...pdf.input.files];
        saveDraft();
        showFiles();
      });
      showFiles();
      const fields = A(E('fieldset'), description.wrap, workUrl.wrap, pdf.wrap,
        muted('Choose up to five PDFs, up to 1 MB each.'), selectedFiles, submit);
      form.append(E('h4', task.submissions.length ? 'Submit a revision' : 'Submit your work'), fields, error);

      form.addEventListener('submit', async event => {
        event.preventDefault();
        if (submitting || loading) return;
        saveDraft();
        const body = { description: draft.description.trim() || null, workUrl: draft.workUrl.trim() || null, files: draft.files };
        if (!body.description && !body.workUrl && !body.files.length) {
          error.textContent = 'Describe your work, add a link or attach a PDF.';
          return;
        }

        const id = placement.placementId;
        openTaskId = task.taskId;
        submitting = picker.disabled = fields.disabled = true;
        error.textContent = '';
        taskErrors.delete(task.taskId);
        notice.textContent = 'Submitting work…';
        try {
          if (body.files.length > 5) throw new Error('Attach up to five PDFs.');
          body.files = await Promise.all(body.files.map(api.pdfUpload));
          const savedPlacement = await api.post(`/api/tasks/${encodeURIComponent(task.taskId)}/submissions`, body);
          drafts.delete(task.taskId);
          try {
            await loadDetail(id);
            notice.textContent = 'Work submitted.';
          } catch (failure) {
            placement = savedPlacement;
            updateMetrics(savedPlacement);
            render();
            displayLoadError(new Error(`Work submitted. ${failure.message}`));
          }
        } catch (failure) {
          taskErrors.set(task.taskId, failure.message);
          error.textContent = failure.message;
          notice.textContent = '';
          if (failure.code === 'conflict' || failure.status === 409) {
            try {
              await loadDetail(id);
              notice.textContent = `${failure.message} The placement was refreshed and your draft was kept.`;
            } catch (refreshError) {
              displayLoadError(refreshError);
            }
          }
        } finally {
          submitting = picker.disabled = fields.disabled = false;
        }
      });
      return form;
    }

    function taskList(week, canSubmit) {
      const title = A(E('div', null, 'weekly-tasks-title'), icon('list-check'), E('h3', 'Assigned tasks'));
      const tasks = A(E('section', null, 'weekly-tasks'), title);
      if (week.tasks.length) {
        const done = week.tasks.filter(task => task.submissions.at(-1)?.outcome === 'Completed').length;
        title.append(E('span', `${done} of ${week.tasks.length} completed`, 'journal-task-count'));
      }
      if (!week.tasks.length) tasks.append(muted('No tasks assigned for this week.'));
      week.tasks.forEach(task => {
        const entry = E('details', null, 'journal-task');
        entry.dataset.taskId = task.taskId;
        const latest = task.submissions.at(-1);
        const revision = latest?.outcome === 'Changes requested';
        const editable = canSubmit && (!latest || revision);
        entry.open = drafts.has(task.taskId) || openTaskId === task.taskId || revision;
        entry.dataset.stage = !latest ? 'pending' : revision ? 'revision' : latest.outcome ? 'completed' : 'review';
        const label = A(E('span', null, 'journal-task-label'), E('strong', task.title));
        if (task.dueDate) label.append(A(E('span', null, 'journal-due'), icon('calendar3'), E('span', `Due ${date(task.dueDate)}`)));
        const status = latest ? latest.outcome || 'Awaiting company review' : 'Not submitted';
        const body = E('div', null, 'journal-task-content');
        entry.append(A(E('summary'), label, E('span', status, 'journal-task-status'), icon('chevron-down')), body);
        if (task.instructions) body.append(A(E('section'), E('h4', 'Instructions'), E('p', task.instructions, 'weekly-task-instructions')));
        if (task.files.length) body.append(A(E('section'), E('h4', 'Task attachments'), filesList(task.files)));
        if (task.submissions.length) body.append(A(E('section'), E('h4', 'Submission history'), versionHistory(task)));
        if (canSubmit && latest && !latest.outcome) body.append(muted('You can submit a revision if the company requests changes.'));
        if (editable) {
          body.append(submissionForm(task));
        } else if (drafts.has(task.taskId)) {
          const draft = drafts.get(task.taskId);
          body.append(E('h4', 'Unsent draft'), muted('Submissions are closed. You can still copy your draft.'),
            E('p', [draft.description, draft.workUrl].filter(Boolean).join('\n'), 'journal-feedback-content'));
        }
        tasks.append(entry);
      });
      return tasks;
    }

    function reportPanel(week, record) {
      const aside = A(E('aside', null, 'journal-review'),
        A(E('header', null, 'journal-review-header'), icon('chat-left-text'), E('h2', 'Company feedback')));
      aside.dataset.state = week.status.toLowerCase();
      if (!week.reports.length) aside.append(muted('No weekly report submitted yet.'));
      [...week.reports].reverse().forEach(report => {
        const entry = E('details', null, 'journal-report-version');
        entry.open = report.submissionNumber === week.reports.at(-1).submissionNumber;
        entry.append(E('summary', `Report ${report.submissionNumber} · ${report.decision || 'In review'}`),
          muted(`${record.companyName} · ${report.reportedHours} hours reported · ${date(report.submittedAt)}`));
        if (report.companyFeedback) entry.append(E('p', report.companyFeedback, 'journal-feedback-content'));
        if (report.notes) entry.append(A(E('section', null, 'journal-supervisor-note'), E('h3', 'Supervisor note'), muted(report.notes)));
        aside.append(entry);
      });
      return aside;
    }

    function render() {
      const record = placement;
      const { weeks, reportsHidden, verifiedHours, requiredHours } = record;
      const company = A(E('section', null, 'journal-employer'), E('p', 'Your placement', 'training-placement-label'),
        E('h2', record.roleTitle), facts([
          ['Company', record.companyName], ['Academic supervisor', record.supervisorName || 'Assignment pending'],
          ['Status', record.status], ['Start date', date(record.startDate)]
        ]));
      const statusValue = [...company.querySelectorAll('dt')].find(term => term.textContent === 'Status')?.nextElementSibling;
      statusValue?.classList.add('journal-status', 'is-' + String(record.status).toLowerCase());
      const progress = A(E('section', null, 'journal-progress training-hours-card'),
        A(E('div', null, 'training-hours-heading'), E('span', 'Verified training hours'), icon('patch-check')),
        A(E('div', null, 'training-hours-content'), A(E('div', null, 'training-hours-total'),
          A(E('div', null, 'training-hours-number'), E('strong', verifiedHours), E('span', 'hours')),
          E('p', `of ${requiredHours} required hours`))),
        A(E('div', null, 'training-hours-footer'), E('span', `${record.verifiedWeeks} of ${record.totalWeeks} weeks verified`, 'training-hours-target')));
      const bar = E('progress');
      bar.max = requiredHours;
      bar.value = Math.min(verifiedHours, requiredHours);
      bar.setAttribute('aria-label', `${verifiedHours} of ${requiredHours} required hours verified`);
      progress.querySelector('.training-hours-content').append(bar);
      const summary = A(E('section', null, 'journal-summary'), progress, company);
      if (record.status === 'Completed') summary.prepend(certificateSection(record));
      summary.setAttribute('aria-label', 'Training overview');
      // Ending early: a "More" menu in the placement card's corner, and a status banner above everything while a request waits.
      const redraw = { onChange: saved => { placement = saved; updateMetrics(saved); render(); } };
      const viewRecord = { label: 'View training record', hint: 'Weeks, reports and verified hours', icon: 'journal-text', action: () => openRecord(record) };
      const endMenu = window.BridgewayPlacementEnd?.trigger(record, { ...redraw, items: [viewRecord] });
      if (endMenu) company.prepend(A(E('div', null, 'placement-end-card-head'), company.querySelector('.training-placement-label'), endMenu));
      else company.append(B('View training record', () => openRecord(record)));
      info.replaceChildren(...[window.BridgewayPlacementEnd?.banner(record, redraw), summary].filter(Boolean));
      if (!weeks.length) {
        info.append(muted('No weeks are scheduled for this placement.'));
        return;
      }

      const weekPicker = E('select');
      weekPicker.setAttribute('aria-label', 'Choose training week');
      const nav = E('nav', null, 'journal-stations');
      nav.setAttribute('aria-label', 'Training weeks');
      const workspace = E('div', null, reportsHidden ? 'journal-workspace journal-workspace--plan' : 'journal-workspace');
      info.append(A(E('section', null, 'journal-journey'), A(E('header'), E('h2', 'Your training plan'), weekPicker), nav), workspace);
      // Locked plans remain readable. Unlocking depends on submission, not verification.
      function weekLabel(week) {
        if (!week.unlocked) return 'Locked';
        if (reportsHidden) return '';
        return week.status === 'Draft' && record.status !== 'Active' ? 'Planned' : weekLabels[week.status] || week.status;
      }
      const buttons = weeks.map(week => {
        const status = weekLabel(week);
        const name = `Week ${week.weekNumber}`;
        const option = E('option', [name, status, week.workTitle].filter(Boolean).join(' — '));
        option.value = week.weekNumber;
        weekPicker.append(option);
        const button = B('', () => choose(week, true));
        button.className = 'journal-station';
        button.setAttribute('aria-controls', 'journal-week-content');
        button.title = week.workTitle;
        button.setAttribute('aria-label', option.textContent);
        const glyph = !week.unlocked ? 'lock' : reportsHidden ? 'calendar3' : weekIcons[week.status] || 'circle';
        button.append(icon(glyph), E('strong', name));
        if (status) {
          button.dataset.state = week.unlocked ? week.status.toLowerCase() : 'locked';
          button.append(E('small', status));
        }
        nav.append(button);
        return button;
      });
      weekPicker.addEventListener('change', () => choose(weeks.find(week => week.weekNumber === Number(weekPicker.value)), true));
      nav.addEventListener('keydown', event => {
        const index = buttons.indexOf(document.activeElement);
        if (index < 0 || !['ArrowLeft', 'ArrowRight', 'Home', 'End'].includes(event.key)) return;
        event.preventDefault();
        const target = event.key === 'Home' ? 0 : event.key === 'End' ? buttons.length - 1
          : (index + (event.key === 'ArrowRight' ? 1 : -1) + buttons.length) % buttons.length;
        buttons[target].focus();
        choose(weeks[target], true);
      });
      const initial = weeks.find(week => week.weekNumber === selectedWeek)
        ?? weeks.find(week => week.unlocked && week.planEditable)
        ?? weeks.findLast(week => week.unlocked) ?? weeks[0];
      choose(initial);

      function choose(week, updateUrl = false) {
        if (submitting && updateUrl) {
          weekPicker.value = selectedWeek;
          return;
        }
        selectedWeek = week.weekNumber;
        weekPicker.value = selectedWeek;
        buttons.forEach((button, index) => button.setAttribute('aria-pressed', String(weeks[index] === week)));
        const selected = buttons[weeks.indexOf(week)];
        const rail = nav.getBoundingClientRect();
        const tile = selected.getBoundingClientRect();
        if (tile.left < rail.left) nav.scrollLeft += tile.left - rail.left;
        else if (tile.right > rail.right) nav.scrollLeft += tile.right - rail.right;
        if (updateUrl) {
          const url = new URL(location.href);
          url.searchParams.set('trainingWeek', selectedWeek);
          history.replaceState(null, '', url);
        }
        const article = E('article', null, 'journal-week');
        article.id = 'journal-week-content';
        const heading = A(E('header', null, 'journal-week-heading'), A(E('div'),
          A(E('div', null, 'journal-week-meta'), E('span', `Week ${week.weekNumber}`, 'journal-week-number'),
            A(E('span'), icon('clock'), E('span', `${week.allocatedHours} planned hours`))), E('h2', week.workTitle)));
        if (!reportsHidden) article.dataset.state = week.status.toLowerCase();
        if (weekLabel(week)) heading.append(E('span', weekLabel(week), 'journal-state'));
        article.append(heading);
        if (!week.unlocked) article.append(muted('Task submissions open after the company submits the previous week’s report.'));
        const objectives = A(E('details', null, 'journal-objective-panel'), A(E('summary', null, 'journal-task-heading'), E('h3', 'Week objectives'), icon('chevron-down')));
        const list = E('ol', null, 'journal-objectives');
        week.objectives.forEach(objective => {
          const text = A(E('div', null, 'journal-objective-text'), E('h4', objective.text));
          const row = A(E('li', null, 'journal-objective'), text);
          if (!reportsHidden) {
            if (objective.evidence) text.append(muted(objective.evidence));
            if (objective.isComplete != null) row.append(E('span', objective.isComplete ? 'Completed' : 'Not yet completed',
              'journal-objective-status' + (objective.isComplete ? ' is-complete' : '')));
          }
          list.append(row);
        });
        objectives.append(week.objectives.length ? list : muted('No objectives have been added.'));
        article.append(taskList(week, record.status === 'Active' && week.unlocked && week.planEditable), objectives);
        workspace.replaceChildren(article);
        if (reportsHidden) article.append(A(E('div', null, 'journal-lock'), icon('lock'), muted('Weekly reports are hidden by your academic supervisor.')));
        else workspace.append(reportPanel(week, record));
      }
    }

    loadPlacements();
    let wasOpen = root.classList.contains('is-active');
    new MutationObserver(() => {
      const open = root.classList.contains('is-active');
      if (open && !wasOpen) loadPlacements();
      wasOpen = open;
    }).observe(root, { attributes: true, attributeFilter: ['class'] });
  }

  window.BridgewayTrainingJournal = { mount };
})();
