/* College placement administration, training requirements, and completion review. */
(() => {
  'use strict';
  document.addEventListener('DOMContentLoaded', () => {
    const api = window.BridgewayApi;
    const user = api.user();
    if (user?.role !== 'CollegeAdmin') return;

    const C = window.BridgewayCycle;
    const R = window.BridgewayTrainingReview;
    const {E, A, B, field, select, status, say} = C;
    const programPath = '/api/colleges/' + encodeURIComponent(user.organizationId) + '/program';
    const root = document.getElementById('tab-approved');
    root.classList.add('college-placements');

    const monitor = R.mountTab('tab-progress-monitor', 'Progress monitor', 'clipboard-check');
    const completion = R.mountTab('tab-completion', 'Completion review', 'patch-check');
    const program = R.mountTab('tab-training-program', 'Training requirements', 'calendar-check');
    const summary = E('div', null, 'placements-summary');
    const table = E('div', null, 'placements-table-wrap');
    const listState = E('p', 'Loading placements…', 'placements-results');
    listState.setAttribute('role', 'status');
    const search = field('Search student internships', '', 'search');
    search.input.placeholder = 'Student, company, or internship';
    const filter = select('Placement status', [['', 'All statuses'], ['Active', 'Active training'], ['Completed', 'Completed'], ['Left', 'Ended early']], '');
    const controls = A(E('div', null, 'placements-toolbar'), search.wrap, filter.wrap);
    const pending = E('div', null, 'placements-table-wrap');
    root.append(E('p', 'Activate training after students accept their offers and manage your college’s placements.', 'placements-intro'),
      A(C.section('Awaiting training activation'), pending),
      summary, A(E('section', null, 'placements-panel'), controls, listState, table));

    const monitorRows = E('div', null, 'placements-table-wrap');
    const completionRows = E('div', null, 'placements-table-wrap');
    const completionSearch = field('Find a student', '', 'search');
    monitor.append(A(C.section('Progress monitor', 'View agreed weeks, verified hours, and submitted work.'), monitorRows));
    completion.append(A(C.section('Completion review', 'Review the training checklist and both evaluations before confirming completion.'),
      completionSearch.wrap, completionRows));
    search.input.addEventListener('input', renderPlacements);
    filter.input.addEventListener('change', renderPlacements);
    completionSearch.input.addEventListener('input', renderPlacements);

    let placements = [], accepted = [];
    let placementError = '', applicationError = '', loading = true, version = 0;
    const activeRequests = new Set();

    function makeTable(labels, rows) {
      const header = A(E('tr'), ...labels.map(label => {
        const th = E('th', label);
        th.scope = 'col';
        return th;
      }));
      const body = A(E('tbody'), ...rows.map(items => A(E('tr'), ...items.map(item => A(E('td'), item)))));
      return A(E('table', null, 'placements-table'), A(E('thead'), header), body);
    }

    function identity(row) {
      return A(E('div', null, 'placement-role'), E('strong', row.roleTitle || row.listingTitle), E('small', row.companyName));
    }

    function training(row) {
      return A(E('div', null, 'placement-training'), E('strong', row.verifiedHours + ' / ' + row.requiredHours + ' h'),
        E('small', row.verifiedWeeks + ' / ' + row.totalWeeks + ' weeks verified'));
    }

    // An open request to end the placement early waits for this college's decision.
    function standingCell(row) {
      return A(E('div', null, 'placement-standing'), status(R.standing(row.status)), window.BridgewayPlacementEnd?.flag(row));
    }

    function updateOverview() {
      const metric = document.querySelector('[data-onclick="querySelector--6"] .bw-kpi-value');
      if (metric) {
        const active = placements.filter(row => row.status === 'Active').length;
        metric.textContent = loading || placementError ? '—' : active;
        metric.closest('[data-onclick]').removeAttribute('title');
      }
      document.querySelectorAll('.bw-masar-nav [data-tab="tab-approved"] .bw-tab-badge').forEach(badge => badge.remove());
    }

    function renderPlacements() {
      updateOverview();
      const visible = placements.filter(row => (!filter.input.value || row.status === filter.input.value) && R.matches(row, search.input.value));
      const counts = [['Active', 'Active training', 'briefcase'], ['Completed', 'Completed', 'patch-check'], ['Left', 'Ended early', 'sign-stop']];
      summary.replaceChildren(...(!loading && !placementError ? counts.map(([stage, label, icon]) => {
        const button = B('', () => {
          filter.input.value = filter.input.value === stage ? '' : stage;
          renderPlacements();
          summary.querySelector('[data-status="' + stage + '"]').focus();
        });
        button.className = 'placement-summary';
        button.dataset.status = stage;
        button.setAttribute('aria-pressed', String(filter.input.value === stage));
        button.append(E('i', null, 'bi bi-' + icon), A(E('div'), E('span', label),
          E('strong', String(placements.filter(row => row.status === stage).length))));
        return button;
      }) : []));
      listState.textContent = placementError || (loading ? 'Loading placements…' : visible.length + ' of ' + placements.length + ' placements');
      table.replaceChildren();
      if (placementError) table.append(B('Retry', reload));
      else if (visible.length) {
        table.append(makeTable(['Student', 'Internship / Company', 'Verified training', 'Status', 'Action'], visible.map(row =>
          [E('strong', row.studentName), identity(row), training(row), standingCell(row),
            B('View placement', () => viewPlacement(row))])));
      } else if (!loading) table.append(E('p', placements.length ? 'No placements match your filters.' : 'No placements yet.', 'placements-empty'));
      const activity = E('p', placementError || (loading ? 'Loading placements…' : 'No placements yet.'), 'cycle-muted');
      const columns = ['Student', 'Internship / Company', 'Verified training', 'Status', 'Action'];
      monitorRows.replaceChildren(placements.length ? makeTable(columns, placements.map(row =>
        [E('strong', row.studentName), identity(row), training(row), status(R.standing(row.status)),
          B('View training', () => R.showPlacement(row.placementId))])) : activity);
      const matches = placements.filter(row => R.matches(row, completionSearch.input.value));
      completionRows.replaceChildren(matches.length ? makeTable(columns, matches.map(row =>
        [E('strong', row.studentName), identity(row), training(row), status(R.standing(row.status)),
          B(row.status === 'Completed' ? 'View completion record' : 'Review completion', () => viewCompletion(row))])) :
        placements.length ? E('p', 'No matching placements.') : activity.cloneNode(true));
    }

    function renderAccepted() {
      pending.replaceChildren();
      if (applicationError) {
        pending.append(E('p', applicationError, 'cycle-form-error'), B('Retry', reload));
        return;
      }
      if (!accepted.length) {
        pending.append(E('p', loading ? 'Loading accepted applications…' : 'No accepted applications awaiting activation.', 'cycle-muted'));
        return;
      }
      pending.append(makeTable(['Student', 'Internship / Company', 'Agreed schedule', 'Action'], accepted.map(row => {
        const error = E('p', '', 'cycle-form-error');
        error.setAttribute('role', 'alert');
        const key = row.applicationId;
        const activate = B('Activate training', async () => {
          if (!activate.isConnected || activeRequests.has(key)) return;
          activeRequests.add(key);
          activate.disabled = true;
          error.textContent = '';
          try {
            if (!await R.confirmAction('Activate training?', 'Start ' + row.studentName + '’s agreed schedule at ' + row.companyName + '?',
              'Activate training')) return;
            await api.post('/api/applications/' + encodeURIComponent(key) + '/activate');
            say('Training activated.');
            await reload();
          } catch (failure) {
            if (failure.code === 'conflict') await reload();
            const current = [...pending.querySelectorAll('[data-activation-error]')].find(node => node.dataset.activationError === key);
            (current || listState).textContent = failure.message;
          } finally {
            activeRequests.delete(key);
            activate.disabled = false;
            pending.querySelectorAll('button[data-activate]').forEach(button => {
              if (button.dataset.activate === key) button.disabled = false;
            });
          }
        }, true);
        activate.dataset.confirmation = 'custom';
        activate.dataset.activate = key;
        activate.disabled = activeRequests.has(key);
        error.dataset.activationError = key;
        return [E('strong', row.studentName), identity(row), E('span', row.schedule.length + ' weeks · ' + row.totalHours + ' h'),
          A(E('div'), activate, error)];
      })));
    }

    async function reload() {
      const request = ++version;
      const [records, applications] = await Promise.allSettled([
        api.get('/api/placements'), api.get('/api/college/applications?status=Accepted')
      ]);
      if (request !== version) return;
      loading = false;
      placementError = records.status === 'rejected' ? records.reason.message : '';
      applicationError = applications.status === 'rejected' ? applications.reason.message : '';
      if (!placementError) placements = records.value;
      if (!applicationError) accepted = applications.value.filter(row => row.status === 'Accepted');
      renderPlacements();
      renderAccepted();
    }

    async function viewPlacement(row) {
      const content = A(E('div', null, 'placement-detail'), E('p', 'Loading placement…'));
      const dialog = C.dialog('Placement record', content);
      try {
        const placement = await api.get(R.placementPath(row.placementId));
        if (!dialog.open) return;
        const actions = E('div', null, 'placement-detail-actions');
        actions.append(B('View training progress', () => R.showPlacement(placement.placementId)),
          B(placement.status === 'Completed' ? 'View certificate' : 'Review completion', () => viewCompletion(placement)));
        if (placement.status === 'Active') {
          const end = B('End placement', () => endPlacement(placement, dialog));
          end.dataset.confirmation = 'custom';
          actions.append(end);
        }
        const ending = window.BridgewayPlacementEnd?.banner(placement, {onChange: () => { dialog.close(); reload(); viewPlacement(row); }});
        content.replaceChildren(...[ending, R.placementHeading(placement), R.placementFacts(placement), actions].filter(Boolean));
        if (!ending && placement.endReason) content.insertBefore(E('p', placement.endReason, 'cycle-callout'), actions);
      } catch (failure) {
        content.replaceChildren(R.errorText(failure));
      }
    }

    function endPlacement(placement, parent) {
      const type = select('Record the ending as', [['Withdrawal', 'Withdrawal — the student leaves the internship'],
        ['Termination', 'Termination — the company ends the internship'], ['Transfer', 'Transfer — the student moves to another company']], 'Withdrawal');
      const reason = field('Reason for ending the placement', '', 'textarea');
      reason.input.required = true;
      reason.input.maxLength = 1500;
      const error = E('p', '', 'cycle-form-error');
      error.setAttribute('role', 'alert');
      const save = E('button', 'Confirm end placement', 'cycle-button is-danger');
      save.type = 'submit';
      save.dataset.confirmation = 'custom';
      const open = (placement.endRequests || []).find(item => item.status === 'Open');
      if (open) type.input.value = open.endType;
      const form = A(E('form', null, 'cycle-form'), type.wrap, reason.wrap,
        open ? E('p', 'The open request from the ' + (open.requesterRole === 'Student' ? 'student' : 'host company') + ' will be closed as approved.', 'cycle-muted') : null,
        error, save);
      let endedElsewhere = false;
      const dialog = C.dialog('End placement', form);
      form.addEventListener('submit', async event => {
        event.preventDefault();
        if (save.disabled) return;
        save.disabled = true;
        reason.input.readOnly = true;
        error.textContent = '';
        try {
          if (!await R.confirmAction('End this placement?', 'End ' + placement.studentName + '’s placement at ' + placement.companyName +
            '? The training record and verified hours will be retained.', 'End placement')) return;
          await api.put(R.placementPath(placement.placementId) + '/end', {reason: reason.input.value, endType: type.input.value});
          form.dataset.committed = 'true';
          dialog.close();
          parent.close();
          say('Placement ended.');
          await reload();
        } catch (failure) {
          error.textContent = failure.message;
          if (failure.code === 'conflict') {
            await reload();
            try {
              const latest = await api.get(R.placementPath(placement.placementId));
              if (latest.status !== 'Active') {
                endedElsewhere = true;
                form.append(E('p', 'Current placement status: ' + R.standing(latest.status), 'cycle-muted'));
                return;
              }
            } catch (refreshError) {
              form.append(R.errorText(refreshError));
            }
          }
        } finally {
          reason.input.readOnly = false;
          save.disabled = endedElsewhere;
        }
      });
    }

    async function viewCompletion(row) {
      const content = A(E('div', null, 'placement-completion'), E('p', 'Loading completion review…'));
      const dialog = C.dialog('Completion review', content);
      // The college administrator signs when issuing; kept across re-renders so a failed attempt keeps the signature.
      let pad = null;

      // One line per evaluation: the result and who signed it. The full record opens on demand.
      function summaryCard(title, icon, result, record, view) {
        const card = E('section', null, 'bw-review-card');
        const head = E('header');
        const symbol = E('i', null, 'bi ' + icon);
        symbol.setAttribute('aria-hidden', 'true');
        head.append(symbol, E('h4', title));
        card.append(head, E('p', result, 'bw-review-card-result'),
          E('p', record?.signature ? 'Signed by ' + record.signature.name : 'Not signed yet', 'bw-review-card-meta'));
        const more = A(E('details', null, 'bw-review-card-details'), E('summary', 'Show the full ' + title.toLowerCase()), view);
        card.append(more);
        return card;
      }

      function render(record) {
        const ready = record.stage === 'College' && record.checklist.canConfirm && !record.certificate;
        const checklist = R.checklistView(record);
        content.replaceChildren(E('h3', row.studentName), E('p', row.roleTitle + ' · ' + row.companyName, 'cycle-muted'));
        if (ready) {
          // Everything before the college's decision is done: lead with that, and fold the checklist away.
          const banner = A(E('div', null, 'bw-review-ready'), Object.assign(E('i', null, 'bi bi-check-circle-fill'), {ariaHidden: 'true'}),
            E('p', 'Ready for your decision. Training, the company evaluation and the academic assessment are complete and signed.'));
          content.append(banner, A(E('details', null, 'bw-review-checklist'), E('summary', 'Show the completion checklist'), checklist));
        } else {
          content.append(checklist);
        }
        const company = record.companyEvaluation;
        const assessment = record.academicAssessment;
        if (company || assessment) {
          const scores = company ? Object.values(company.scores) : [];
          const average = scores.length ? (scores.reduce((sum, value) => sum + value, 0) / scores.length).toFixed(1) : null;
          const outcomes = assessment ? [assessment.learning, assessment.engagement, assessment.evidence] : [];
          const met = outcomes.filter(value => value === 'Meets requirements').length;
          content.append(A(E('div', null, 'bw-review-cards'),
            summaryCard('Company evaluation', 'bi-building', company ? 'Average ' + average + ' / 5 across 8 criteria' : 'Awaiting the company', company, R.evaluationView(record)),
            summaryCard('Academic assessment', 'bi-mortarboard', assessment ? (met === 3 ? 'All 3 outcomes meet requirements' : (3 - met) + ' of 3 outcomes need follow-up') : 'Awaiting the academic supervisor',
              assessment, R.academicView(assessment))));
        }
        // Where the review stands after a send-back, and the full send-back history.
        const returns = record.returns || [];
        const open = returns.find(item => !item.resolvedAt);
        if (open) content.children[1].after(open.to === 'Supervisor' ? window.BridgewayReturns.waiting(open)
          : window.BridgewayReturns.note(open, 'The academic supervisor sent the company evaluation back to the company. The review returns to you once both are sent again.'));
        const past = window.BridgewayReturns.history(returns);
        if (past) content.append(past);
        if (record.certificate) {
          content.append(B('View certificate', () => showCertificate(record.certificate), true));
          return;
        }
        if (record.status !== 'Active') {
          content.append(E('p', 'Placement status: ' + R.standing(record.status) + '.', 'cycle-muted'));
          return;
        }
        if (record.stage !== 'College') {
          if (!open) content.append(E('p', 'Complete the pending checklist requirements before confirming.', 'cycle-muted'));
          return;
        }
        // The other choice: send the academic assessment back to the supervisor with a reason.
        const sendBack = window.BridgewayReturns.action({
          label: 'Return to supervisor',
          title: 'Send the assessment back to the academic supervisor',
          hint: 'The supervisor sees this reason. They can revise and forward the assessment again, or return the company evaluation to the company.',
          confirmTitle: 'Return the assessment to the supervisor?',
          confirmMessage: 'The academic supervisor will review your reason and send the assessment back to you. No certificate is issued.',
          async send(reason) {
            const saved = await api.post(R.placementPath(row.placementId) + '/return-to-supervisor', {reason});
            if (dialog.open) render(saved);
            say('Assessment sent back to the academic supervisor.');
            await reload();
          }
        });
        if (!record.checklist.canConfirm) {
          content.append(E('p', 'Some checklist requirements are not met, so completion cannot be confirmed. Send the assessment back to the academic supervisor with what is missing.', 'cycle-muted'),
            A(E('div', null, 'bw-review-actions'), sendBack.toggle), sendBack.panel);
          return;
        }
        const error = E('p', '', 'cycle-form-error');
        error.setAttribute('role', 'alert');
        const issue = E('button', 'Sign and issue certificate', 'cycle-button is-primary');
        issue.type = 'submit';
        issue.dataset.confirmation = 'custom';
        pad ||= window.BridgewaySignature.create({
          name: api.user()?.name || '',
          statement: 'By signing, you approve this internship’s completion and issue the certificate. Your signature appears on it with the company’s and the supervisor’s.'
        });
        const form = A(E('form', null, 'cycle-form bw-review-decision'), E('h4', 'Your decision'), pad.element, error, A(E('div', null, 'bw-review-actions'), sendBack.toggle, issue), sendBack.panel);
        content.append(form);
        form.addEventListener('submit', async event => {
          event.preventDefault();
          if (issue.disabled) return;
          if (pad.isEmpty()) {
            error.textContent = 'Add your signature before issuing: draw it in the box or type your name.';
            pad.focus();
            return;
          }
          issue.disabled = true;
          pad.setDisabled(true);
          error.textContent = '';
          try {
            if (!await R.confirmAction('Confirm internship completion?', 'Sign and issue the Bridgeway certificate for ' + row.studentName + '?',
              'Sign and issue')) return;
            const saved = await api.post(R.placementPath(row.placementId) + '/confirm-completion', {confirmed: true, signature: pad.value()});
            if (dialog.open) render(saved);
            say('Completion confirmed. Certificate issued.');
            await reload();
          } catch (failure) {
            error.textContent = failure.message;
            if (failure.code === 'conflict' || failure.code === 'invalid') {
              await reload();
              try {
                const current = await api.get(R.placementPath(row.placementId) + '/completion');
                if (!dialog.open) return;
                render(current);
                const refreshedError = content.querySelector('.cycle-form-error') || E('p', '', 'cycle-form-error');
                refreshedError.textContent = failure.message;
                if (!refreshedError.isConnected) content.append(refreshedError);
              } catch (refreshError) {
                content.append(R.errorText(refreshError));
              }
            }
          } finally {
            issue.disabled = false;
            pad.setDisabled(false);
          }
        });
      }

      try {
        const record = await api.get(R.placementPath(row.placementId) + '/completion');
        if (dialog.open) render(record);
      } catch (failure) {
        content.replaceChildren(R.errorText(failure));
      }
    }

    function showCertificate(certificate) {
      C.dialog('Completion certificate', window.BridgewayCertificate.card(certificate)).classList.add('bw-certificate-dialog');
    }

    function mountProgram() {
      const maxWeeks = Number(program.dataset.maxWeeks) || 52;
      const maxWeeklyHours = Number(program.dataset.maxWeeklyHours) || 168;
      const hours = field('Required training hours', '', 'number');
      const weeks = field('Minimum training weeks', '', 'number');
      const maximum = field('Maximum hours per week (optional)', '', 'number');
      for (const [control, max, required] of [[hours, maxWeeks * maxWeeklyHours, true], [weeks, maxWeeks, true], [maximum, maxWeeklyHours, false]]) {
        control.input.min = 1;
        control.input.max = max;
        control.input.step = 1;
        control.input.required = required;
      }
      const fields = E('fieldset');
      const save = E('button', 'Save requirements', 'cycle-button is-primary');
      save.type = 'submit';
      fields.append(hours.wrap, weeks.wrap, maximum.wrap, save);
      const current = E('p', 'Loading training requirements…', 'cycle-muted');
      current.setAttribute('role', 'status');
      const error = E('p', '', 'cycle-form-error');
      error.setAttribute('role', 'alert');
      const retry = B('Reload requirements', () => load(!!rowVersion));
      retry.hidden = true;
      const form = A(E('form', null, 'cycle-form'), fields, current, error, retry);
      program.append(A(C.section('College training requirements',
        'One program applies to all students at your college. Existing applications and placements keep their agreed requirements.'), form));
      let rowVersion = '';
      function display(record, keepDraft) {
        rowVersion = record.rowVersion;
        current.textContent = 'Current requirements · ' + record.requiredHours + ' h · At least ' + record.minimumWeeks +
          ' weeks · ' + (record.maximumWeeklyHours == null ? 'No weekly limit' : record.maximumWeeklyHours + ' h weekly limit');
        if (keepDraft) return;
        hours.input.value = record.requiredHours;
        weeks.input.value = record.minimumWeeks;
        maximum.input.value = record.maximumWeeklyHours ?? '';
      }
      async function load(keepDraft = false) {
        fields.disabled = retry.disabled = true;
        retry.hidden = true;
        if (!keepDraft) error.textContent = '';
        try {
          display(await api.get(programPath), keepDraft);
        } catch (failure) {
          if (keepDraft) current.textContent = failure.message;
          else error.textContent = failure.message;
          retry.hidden = false;
        } finally {
          fields.disabled = !rowVersion || !retry.hidden;
          retry.disabled = false;
          if (!keepDraft && !fields.disabled) window.BridgewayUX?.remember(form);
        }
      }

      form.addEventListener('submit', async event => {
        event.preventDefault();
        if (fields.disabled || !rowVersion) return;
        const requiredHours = hours.input.valueAsNumber;
        const weeklyLimit = maximum.input.value === '' ? null : maximum.input.valueAsNumber;
        error.textContent = '';
        if (weeklyLimit !== null && requiredHours > maxWeeks * weeklyLimit) {
          error.textContent = `A ${weeklyLimit} h weekly limit allows at most ${maxWeeks * weeklyLimit} hours across ${maxWeeks} weeks. Lower the required hours or raise the weekly limit.`;
          return;
        }
        fields.disabled = true;
        try {
          const record = await api.put(programPath, {
            rowVersion, requiredHours, minimumWeeks: weeks.input.valueAsNumber, maximumWeeklyHours: weeklyLimit
          });
          display(record, false);
          say('Training requirements saved.');
        } catch (failure) {
          error.textContent = failure.message;
          if (failure.code === 'conflict') await load(true);
        } finally {
          fields.disabled = !retry.hidden;
          if (!error.textContent) window.BridgewayUX?.remember(form);
        }
      });
      load();
    }

    mountProgram();
    queueMicrotask(() => {
      document.addEventListener('bridgeway:cycle-change', updateOverview);
      updateOverview();
    });
    if (['#tab-progress-monitor', '#tab-completion', '#tab-training-program'].includes(location.hash)) {
      window.switchTab(location.hash.slice(1));
    }
    renderPlacements();
    renderAccepted();
    reload();
  });
})();
