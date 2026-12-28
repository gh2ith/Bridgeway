(() => {
  'use strict';
  document.addEventListener('DOMContentLoaded', () => {
    const api = window.BridgewayApi;
    const user = api.user();
    if (user?.role !== 'Supervisor') return;

    const C = window.BridgewayCycle;
    const R = window.BridgewayTrainingReview;
    const {E, A, B, status, field, select, say} = C;
    const $ = id => document.getElementById(id);
    const account = $('portalAccountName');
    account.textContent = user.name;
    $('portalInitials').textContent = user.name.trim().split(/\s+/).slice(0, 2).map(word => word[0]).join('').toUpperCase();
    document.querySelectorAll('.bw-masar-nav [data-tab="tab-roster"] .bw-tab-badge, .bw-masar-nav [data-tab="tab-reports"] .bw-tab-badge')
      .forEach(badge => badge.remove());
    document.querySelectorAll('[data-onclick="switchTab-tab-roster-1"], [data-onclick="switchTab-tab-reports-2"]')
      .forEach(card => card.addEventListener('click', () => window.switchTab(card.dataset.onclick.includes('roster') ? 'tab-roster' : 'tab-reports')));

    const reportDrafts = new Map();
    const assessmentDrafts = new Map();
    const assessmentPads = new Map();
    const pendingWrites = new Set();
    const details = new Map();
    const rosterRetry = $('supervisorRosterRetry');
    rosterRetry.addEventListener('click', reload);
    let placements = [], listError = '', detailsError = '', loaded = false, listVersion = 0;
    const roster = $('supervisedStudentsTable').tBodies[0];
    const monitor = R.mountTab('tab-progress-monitor', 'Progress monitor', 'clipboard-check');
    const monitorRows = E('div');
    monitor.append(C.section('Progress monitor', 'View agreed weeks, verified hours, and submitted work.'), monitorRows);
    const reports = picker('Report', $('supervisorReportDetail'), $('supervisorWeeklyReview'), openReport, reportStanding);
    const evaluations = picker('Evaluation', document.querySelector('.evaluation-detail'), $('supervisorAssessment'), openAssessment);

    // What each student needs from the supervisor. Students with a waiting report come first.
    function reportStanding(row) {
      const placement = details.get(row.placementId);
      const waiting = R.awaitingReview(placement).length;
      const [order, state, label] = !placement ? [1]
        : waiting ? [0, 'review', waiting + ' to review']
        : placement.status !== 'Active' ? [2, 'open', R.standing(placement.status)]
        : placement.weeks.some(week => week.status === 'Revision') ? [1, 'changes', 'Waiting for revision']
        : [1, 'done', 'Nothing to review'];
      return {order, note: A(E('span', null, 'review-meta'), label ? R.chip(state, label) : null,
        E('span', row.verifiedWeeks + ' of ' + row.totalWeeks + ' weeks verified'))};
    }

    function renderReportPrompt() {
      const known = loaded && !listError && !detailsError && placements.length && placements.every(row => details.has(row.placementId));
      const waiting = placements.flatMap(row => R.awaitingReview(details.get(row.placementId)).map(week => ({row, week})));
      const [heading, copy] = $('supervisorReportPrompt').querySelectorAll('h2, p');
      $('supervisorReportPrompt').querySelector('button')?.remove();
      heading.textContent = !known ? 'Select a student' : waiting.length
        ? waiting.length + (waiting.length === 1 ? ' report is' : ' reports are') + ' waiting for your review' : 'No reports are waiting';
      copy.textContent = known && waiting.length ? 'Read the company’s report, then verify the hours or ask for a revision.'
        : 'Choose a student to see their weekly reports, training hours and submitted work.';
      if (known && waiting.length) {
        const {row, week} = waiting[0];
        copy.after(B('Review ' + row.studentName + ' · Week ' + week.weekNumber, () => openReport(row.placementId), true));
      }
    }

    function picker(kind, detail, mount, open, standing) {
      const search = $('supervisor' + kind + 'Search');
      const list = $('supervisor' + kind + 'Students');
      const label = $('supervisor' + kind + 'Count');
      const empty = $('supervisor' + kind + 'Empty');
      const prompt = $('supervisor' + kind + 'Prompt');
      const view = {id: '', version: 0, mount, render};
      function render() {
        const rows = placements.filter(row => R.matches(row, search.value)).map(row => ({row, ...standing?.(row)}));
        if (standing) rows.sort((a, b) => a.order - b.order);
        const focused = list.contains(document.activeElement) && document.activeElement.dataset.placementId;
        list.replaceChildren(...rows.map(({row, note}) => {
          const button = B('', () => open(row.placementId));
          button.className = 'evaluation-student-button';
          button.setAttribute('aria-pressed', String(row.placementId === view.id));
          button.dataset.placementId = row.placementId;
          button.append(E('strong', row.studentName), E('span', row.roleTitle + ' · ' + row.companyName));
          if (note) button.append(note);
          return button;
        }));
        if (focused) list.querySelector('[data-placement-id="' + focused + '"]')?.focus({preventScroll: true});
        label.textContent = listError || (loaded ? rows.length + ' of ' + placements.length + ' placements' : 'Loading placements…');
        empty.hidden = !loaded || !!listError || !!rows.length;
        empty.textContent = placements.length ? 'No matching students.' : 'No assigned students have placements yet.';
        prompt.hidden = !!view.id;
        detail.hidden = !view.id;
      }
      $('clearSupervisor' + kind).addEventListener('click', () => {
        view.id = '';
        view.version++;
        mount.replaceChildren();
        render();
        search.focus();
      });
      search.addEventListener('input', render);
      return view;
    }

    function rosterRow(row) {
      const placement = details.get(row.placementId);
      const pending = placement?.weeks.some(week => week.status === 'Submitted');
      const action = B('Weekly reports', () => {
        window.switchTab('tab-reports');
        openReport(row.placementId);
      });
      const record = B(row.studentName, () => R.showPlacement(row.placementId));
      record.className = 'bw-record-open';
      return A(E('tr'), ...[
        record, E('span', row.roleTitle), E('span', row.companyName),
        A(E('div'), E('strong', row.verifiedHours + ' / ' + row.requiredHours + ' h'),
          E('p', row.verifiedWeeks + ' / ' + row.totalWeeks + ' weeks verified', 'cycle-muted')),
        A(E('div', null, 'placement-standing'), status(pending && row.status === 'Active' ? 'Awaiting review' : R.standing(row.status)),
          window.BridgewayPlacementEnd?.flag(row)), action
      ].map(item => A(E('td'), item)));
    }

    function render() {
      const rows = placements.filter(row => R.matches(row, $('rosterSearchInput').value));
      roster.replaceChildren(...rows.map(rosterRow));
      if (!rows.length) {
        const cell = E('td', listError || (loaded ? 'No matching student placements.' : 'Loading placements…'));
        cell.colSpan = 6;
        roster.append(A(E('tr'), cell));
      }
      const students = new Set(placements.map(row => row.studentId)).size;
      document.querySelector('#tab-roster .bw-badge-purple').textContent = loaded ? students + (students === 1 ? ' student' : ' students') + ' with placements' : '';
      $('supervisorRosterState').textContent = listError || detailsError;
      rosterRetry.hidden = !listError && !detailsError;
      monitorRows.replaceChildren(...placements.map(row => A(E('section', null, 'cycle-section'),
        E('h3', row.studentName), E('p', row.companyName + ' · ' + row.roleTitle),
        E('p', row.verifiedHours + ' / ' + row.requiredHours + ' h · ' + row.verifiedWeeks + ' / ' + row.totalWeeks + ' weeks verified'),
        B('View training', () => R.showPlacement(row.placementId)))));
      if (!placements.length) monitorRows.append(E('p', listError || (loaded ? 'No assigned placements.' : 'Loading placements…')));
      document.dispatchEvent(new Event('bridgeway:dashboard-refresh'));
      reports.render();
      renderReportPrompt();
      evaluations.render();
    }

    async function reload() {
      const version = ++listVersion;
      try {
        const rows = await api.get('/api/placements');
        if (version !== listVersion) return;
        placements = rows;
        listError = '';
        loaded = true;
        render();
        const results = await Promise.allSettled(rows.map(row => api.get(R.placementPath(row.placementId))));
        if (version !== listVersion) return;
        details.clear();
        results.forEach(result => {
          if (result.status === 'fulfilled') details.set(result.value.placementId, result.value);
        });
        detailsError = results.find(result => result.status === 'rejected')?.reason.message || '';
        render();
      } catch (error) {
        if (version !== listVersion) return;
        listError = error.message;
        render();
      }
    }

    async function openReport(id) {
      const version = ++reports.version;
      reports.id = id;
      reports.render();
      reports.mount.replaceChildren(E('p', 'Loading weekly reports…'));
      try {
        const placement = await api.get(R.placementPath(id));
        if (version === reports.version) renderReport(placement);
      } catch (error) {
        if (version === reports.version) reports.mount.replaceChildren(R.errorText(error), B('Retry', () => openReport(id)));
      }
    }

    function renderReport(placement, weekId) {
      // A request to end the placement early sits above the weekly view, which redraws itself when the week changes.
      const weekly = E('div', null, 'weekly-review');
      const ending = window.BridgewayPlacementEnd?.banner(placement, {onChange: saved => renderReport(saved, weekId)});
      reports.mount.replaceChildren(...[ending, weekly].filter(Boolean));
      R.reviewView(weekly, placement, {weekId, onReview: reviewForm, drafts: reportDrafts});
      return weekly;

      function reviewForm(root, week, report, drafts) {
        const form = E('form', null, 'cycle-form supervisor-review-footer');
        const heading = E('h4', 'Review week ' + week.weekNumber);
        heading.id = 'weeklyReviewHeading';
        form.setAttribute('aria-labelledby', heading.id);
        const intro = E('p', 'Verifying adds the agreed ' + week.allocatedHours + ' hours to the student’s total. A revision sends the report back to the company.', 'review-note');
        const notes = field('Review notes', drafts.get(report.reportId) || '', 'textarea');
        const hint = E('span', 'Required when requesting a revision.', 'cycle-muted');
        hint.id = 'weeklyReviewHint';
        notes.input.setAttribute('aria-describedby', hint.id);
        notes.wrap.append(hint);
        notes.input.maxLength = 3000;
        notes.input.dataset.reportId = report.reportId;
        notes.input.addEventListener('input', () => drafts.set(report.reportId, notes.input.value));
        const error = E('p', '', 'cycle-form-error');
        error.setAttribute('role', 'alert');
        const verify = B('Verify ' + week.allocatedHours + ' h', () => save('Verified'), true);
        const revise = B('Request revision', () => save('Revision requested'));
        verify.dataset.confirmation = revise.dataset.confirmation = 'custom';
        form.addEventListener('submit', event => event.preventDefault());
        form.append(heading, intro, notes.wrap, error, A(E('div', null, 'cycle-actions'), verify, revise));
        root.append(form);

        async function save(decision) {
          const version = reports.version;
          if (verify.disabled || pendingWrites.has(report.reportId)) return;
          pendingWrites.add(report.reportId);
          verify.disabled = revise.disabled = notes.input.disabled = true;
          error.textContent = '';
          try {
            if (decision === 'Revision requested' && !notes.input.value.trim()) {
              notes.input.disabled = false;
              notes.input.required = true;
              notes.input.reportValidity();
              notes.input.required = false;
              return;
            }
            const verified = decision === 'Verified';
            if (!await R.confirmAction(verified ? 'Verify training hours?' : 'Request a revision?',
              verified ? 'Verify the agreed ' + week.allocatedHours + ' hours for this week?' : 'Return this weekly report to the company with your notes?',
              verified ? 'Verify training hours' : 'Request revision')) return;
            const saved = await api.put('/api/reports/' + encodeURIComponent(report.reportId) + '/review',
              {decision, notes: notes.input.value.trim() || null});
            drafts.delete(report.reportId);
            if (reports.version === version && root.contains(form)) renderReport(saved, week.weekId);
            say(verified ? 'Training hours verified.' : 'Revision requested.');
            await reload();
          } catch (failure) {
            error.textContent = failure.message;
            if (failure.code === 'conflict') {
              await reload();
              if (reports.version === version && root.contains(form)) {
                try {
                  const latest = await api.get(R.placementPath(placement.placementId));
                  if (reports.version !== version || !root.contains(form)) return;
                  // The old review form is detached after this redraw.
                  const current = renderReport(latest, week.weekId);
                  const alert = R.errorText(failure);
                  alert.setAttribute('role', 'alert');
                  current.append(alert);
                  const draft = drafts.get(report.reportId);
                  if (draft && current.querySelector('textarea')?.dataset.reportId !== report.reportId) {
                    const recovery = field('Your unsaved review notes', draft, 'textarea');
                    recovery.input.readOnly = true;
                    current.append(recovery.wrap);
                  }
                } catch (refreshError) {
                  root.append(R.errorText(refreshError));
                }
              }
            }
          } finally {
            pendingWrites.delete(report.reportId);
            verify.disabled = revise.disabled = notes.input.disabled = false;
          }
        }
      }
    }

    async function openAssessment(id) {
      const version = ++evaluations.version;
      evaluations.id = id;
      evaluations.render();
      evaluations.mount.replaceChildren(E('p', 'Loading evaluations…'));
      try {
        const result = await api.get(R.placementPath(id) + '/completion');
        if (version === evaluations.version) renderAssessment(result);
      } catch (error) {
        if (version === evaluations.version) evaluations.mount.replaceChildren(R.errorText(error), B('Retry', () => openAssessment(id)));
      }
    }

    function renderAssessment(result) {
      const root = evaluations.mount;
      const row = placements.find(row => row.placementId === result.placementId);
      if (!row) return;
      const assessment = result.academicAssessment;
      const heading = E('h2', row.studentName);
      heading.id = 'supervisorEvaluationName';
      root.replaceChildren(A(E('header', null, 'evaluation-detail-heading'), heading,
        E('p', row.roleTitle + ' · ' + row.companyName)), R.evaluationView(result), R.academicView(assessment), R.checklistView(result));
      // Where the review stands after a send-back: from the college to you, or from you to the company.
      const returns = result.returns || [];
      const open = returns.find(item => !item.resolvedAt);
      const header = root.firstElementChild;
      if (open?.to === 'Supervisor') header.after(window.BridgewayReturns.note(open, 'Revise your assessment and forward it again, or send the company evaluation back to the company.'));
      else if (open?.to === 'Company') header.after(window.BridgewayReturns.waiting(open));
      const past = window.BridgewayReturns.history(returns);
      if (past) root.append(past);
      if (result.status !== 'Active' || !result.companyEvaluation) return;
      // The supervisor signs the assessment; the pad is kept per student so a failed send keeps the signature.
      if (!assessmentPads.has(result.placementId)) assessmentPads.set(result.placementId, window.BridgewaySignature.create({
        name: api.user()?.name || '',
        statement: 'By signing, you confirm this academic assessment and forward it to the college. Your signature appears on the student’s completion certificate.'
      }));
      const pad = assessmentPads.get(result.placementId);
      if (result.signaturePending === 'Academic') {
        // Sent before signatures were required: sign the same assessment without changing it.
        const signError = E('p', '', 'cycle-form-error');
        signError.setAttribute('role', 'alert');
        const sign = B('Sign assessment', async () => {
          if (sign.disabled) return;
          if (pad.isEmpty()) { signError.textContent = 'Add your signature: draw it in the box or type your name.'; pad.focus(); return; }
          const version = evaluations.version;
          sign.disabled = true;
          pad.setDisabled(true);
          signError.textContent = '';
          try {
            const saved = await api.post(R.placementPath(result.placementId) + '/sign-evaluation', {kind: 'Academic', signature: pad.value()});
            assessmentPads.delete(result.placementId);
            if (evaluations.version === version) renderAssessment(saved);
            say('Academic assessment signed.');
          } catch (failure) {
            signError.textContent = failure.message;
          } finally {
            sign.disabled = false;
            pad.setDisabled(false);
          }
        }, true);
        root.append(A(C.section('Sign academic assessment'),
          E('p', 'This assessment was forwarded before signatures were required. Sign it so the college can issue the certificate.', 'cycle-muted'),
          pad.element, signError, A(E('div', null, 'bw-signature-actions'), sign)));
      }
      // A forwarded assessment is final. The form returns only while the review is with the supervisor: a new or revised
      // company evaluation, or an assessment the college sent back.
      if (result.stage !== 'Supervisor') return;
      const draft = assessmentDrafts.get(result.placementId) || {};
      const initial = assessment || {};
      const form = E('form', null, 'cycle-form');
      const outcomes = Object.entries(R.academicLabels).map(([key, label]) => {
        const control = select(label, [['', 'Choose an outcome'], 'Meets requirements', 'Needs follow-up'], draft[key] ?? initial[key] ?? '');
        control.input.required = true;
        return [key, control];
      });
      const notes = field('Assessment notes', draft.notes ?? initial.notes ?? '', 'textarea');
      notes.input.required = true;
      notes.input.maxLength = 3000;
      const error = E('p', '', 'cycle-form-error');
      error.setAttribute('role', 'alert');
      const save = E('button', 'Forward academic assessment', 'cycle-button is-primary');
      save.type = 'submit';
      save.dataset.confirmation = 'custom';
      const fields = [...outcomes, ['notes', notes]];
      const values = () => Object.fromEntries(fields.map(([key, control]) => [key, control.input.value]));
      form.addEventListener('input', () => assessmentDrafts.set(result.placementId, values()));
      form.append(...fields.map(([, control]) => control.wrap));
      if (result.signaturePending !== 'Academic') form.append(pad.element);
      // The other choice: send the company evaluation back to the company with a reason.
      const sendBack = window.BridgewayReturns.action({
        label: 'Return to company',
        title: 'Send the evaluation back to ' + row.companyName,
        hint: 'The company sees this reason, revises its evaluation and sends it to you again. Your assessment is not forwarded.',
        confirmTitle: 'Return the evaluation to the company?',
        confirmMessage: row.companyName + ' will revise its evaluation of ' + row.studentName + ' and send it back to you.',
        async send(reason) {
          const version = evaluations.version;
          const saved = await api.post(R.placementPath(result.placementId) + '/return-to-company', {reason});
          if (evaluations.version === version) renderAssessment(saved);
          say('Evaluation sent back to the company.');
          await reload();
        }
      });
      form.append(error, A(E('div', null, 'bw-review-actions'), sendBack.toggle, save), sendBack.panel);
      form.addEventListener('submit', async event => {
        event.preventDefault();
        if (save.disabled || pendingWrites.has(result.placementId)) return;
        if (pad.isEmpty()) {
          error.textContent = 'Add your signature before forwarding: draw it in the box or type your name.';
          pad.focus();
          return;
        }
        if (!form.reportValidity()) return;
        if (!await R.confirmAction('Forward the academic assessment?',
          'Your signed assessment of ' + row.studentName + ' goes to the college administrator for the completion review. Once forwarded you cannot change it unless the college sends it back. Your signature appears on the completion certificate.',
          'Forward assessment')) return;
        if (pendingWrites.has(result.placementId)) return;
        pendingWrites.add(result.placementId);
        const version = evaluations.version;
        const body = {...values(), signature: pad.value()};
        pad.setDisabled(true);
        save.disabled = true;
        fields.forEach(([, control]) => control.input.disabled = true);
        error.textContent = '';
        try {
          const saved = await api.post(R.placementPath(result.placementId) + '/academic-assessment', body);
          assessmentDrafts.delete(result.placementId);
          assessmentPads.delete(result.placementId);
          if (evaluations.version === version) renderAssessment(saved);
          say('Academic assessment forwarded to the college.');
          await reload();
        } catch (failure) {
          error.textContent = failure.message;
          if (failure.code === 'conflict') {
            await reload();
            if (evaluations.version !== version) return;
            const refreshing = openAssessment(result.placementId);
            const currentVersion = evaluations.version;
            await refreshing;
            if (evaluations.version === currentVersion) root.append(R.errorText(failure));
          }
        } finally {
          pendingWrites.delete(result.placementId);
          save.disabled = false;
          pad.setDisabled(false);
          fields.forEach(([, control]) => control.input.disabled = false);
        }
      });
      const title = open?.to === 'Supervisor' ? ['Revise academic assessment', 'Update it as the college asked, sign it and forward it again.']
        : assessment ? ['Assess the revised company evaluation', 'The company sent a revised evaluation. Review it, then forward your assessment or return it again.']
        : ['Prepare academic assessment', 'Forward it to the college, or return the company evaluation if something needs to change.'];
      const section = A(C.section(...title), form);
      if (past) past.before(section); else root.append(section);
    }

    window.BridgewayReportVisibility.mountSupervisor(C, api, document.querySelector('#tab-reports .evaluation-directory'));
    $('rosterSearchInput').addEventListener('input', render);
    if (location.hash === '#tab-progress-monitor') window.switchTab('tab-progress-monitor');
    render();
    reload();
  });
})();
