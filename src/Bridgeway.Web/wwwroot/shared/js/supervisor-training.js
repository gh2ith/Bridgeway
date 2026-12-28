/* Shared read-only training and completion views for supervisors and colleges. */
(() => {
  'use strict';
  const C = window.BridgewayCycle;
  const api = window.BridgewayApi;
  const {E, A, B, status} = C;
  const placementPath = id => '/api/placements/' + encodeURIComponent(id);
  const date = value => value ? C.date(value.slice(0, 10)) : '—';
  const standing = value => ({Left: 'Ended early', Submitted: 'Awaiting review'})[value] || value;
  const errorText = error => E('p', error.message, 'cycle-form-error');
  const matches = (row, query) => [row.studentName, row.companyName, row.roleTitle, row.listingTitle]
    .some(value => value?.toLowerCase().includes(query.trim().toLowerCase()));

  function facts(entries, className = 'placement-facts') {
    return A(E('dl', null, className), ...entries.map(([label, value]) =>
      A(E('div'), E('dt', label), E('dd', String(value ?? '—')))));
  }

  function mountTab(id, label, icon) {
    const panel = document.getElementById(id);
    const nav = document.querySelector('.bw-masar-nav');
    if (!nav.querySelector('[data-tab="' + id + '"]')) {
      const button = B('', () => {
        document.querySelectorAll('.bw-tab-panel').forEach(view => view.classList.toggle('is-active', view === panel));
        nav.querySelectorAll('[data-tab]').forEach(item => {
          item.classList.toggle('is-active', item === button);
          if (item === button) item.setAttribute('aria-current', 'page');
          else item.removeAttribute('aria-current');
        });
        history.replaceState(null, '', '#' + id);
      });
      button.className = 'bw-masar-item bw-tab-btn';
      button.dataset.tab = id;
      const glyph = E('i', null, 'bi bi-' + icon);
      glyph.setAttribute('aria-hidden', 'true');
      button.append(glyph, E('span', label));
      nav.append(button);
    }
    return panel;
  }

  function placementHeading(placement) {
    return A(E('header', null, 'cycle-heading'), A(E('div'),
      E('h2', placement.studentName), E('p', placement.roleTitle + ' · ' + placement.companyName, 'cycle-muted')),
      status(standing(placement.status)));
  }

  function placementFacts(placement) {
    return facts([
      ['College', placement.collegeName], ['Academic supervisor', placement.supervisorName || 'Unassigned'],
      ['Started', date(placement.startDate)], ['Ended', placement.endDate ? date(placement.endDate) : 'Ongoing'],
      ['Agreed schedule', placement.totalWeeks + ' weeks · ' + placement.agreedHours + ' h'],
      ['Verified training', placement.verifiedWeeks + ' / ' + placement.totalWeeks + ' weeks · ' +
        placement.verifiedHours + ' / ' + placement.requiredHours + ' required h']
    ]);
  }

  function objectives(items, outcomes) {
    return A(E('ul'), ...items.map(item => {
      const label = outcomes ? (item.isComplete ? 'Completed' : 'Incomplete') + ' · ' : '';
      return A(E('li', label + item.text), item.evidence && outcomes ? E('p', item.evidence) : null);
    }));
  }

  function reportView(report) {
    const body = A(E('section', null, 'supervisor-submission'), E('h4', 'Company report ' + report.submissionNumber),
      E('p', report.reportedHours + ' reported h · Submitted ' + date(report.submittedAt), 'cycle-muted'),
      E('h5', 'Company feedback'), E('p', report.companyFeedback || 'No company feedback entered.'),
      E('h5', 'Reported objective results'), objectives(report.objectives, true));
    if (report.decision) body.append(status(report.decision));
    if (report.notes) body.append(E('h5', 'Supervisor notes'), E('p', report.notes));
    return body;
  }

  function safeLink(value) {
    try {
      const url = new URL(value);
      if (!['https:', 'http:'].includes(url.protocol)) return null;
      const link = E('a', 'Open submitted work');
      link.href = url.href;
      link.target = '_blank';
      link.rel = 'noopener noreferrer';
      return link;
    } catch {
      return null;
    }
  }

  function attachment(file) {
    const label = 'Attached · ' + file.fileName;
    if (!file.fileId || file.storageState !== 'Available') return E('p', label + ' (download unavailable)');
    const link = E('a', label);
    link.href = '/api/training/files/' + encodeURIComponent(file.fileId);
    link.download = file.fileName;
    return A(E('p'), link);
  }

  function taskView(task) {
    const body = A(E('details', null, 'cycle-section'), E('summary', task.title + ' · ' + (task.latestOutcome || 'Awaiting review')),
      task.instructions ? E('p', task.instructions) : null);
    if (task.dueDate) body.append(E('p', 'Due ' + date(task.dueDate)));
    task.files.forEach(file => body.append(attachment(file)));
    for (const submission of [...task.submissions].reverse()) {
      const entry = A(E('section'), E('h5', 'Submission ' + submission.versionNumber + ' · ' + date(submission.submittedAt)),
        submission.description ? E('p', submission.description) : null, safeLink(submission.workUrl),
        submission.outcome ? status(submission.outcome) : null, submission.feedback ? E('p', submission.feedback) : null);
      submission.files.forEach(file => entry.append(attachment(file)));
      body.append(entry);
    }
    return body;
  }

  const icons = {
    done: 'M5 12.5l4.5 4.5L19 7.5',
    review: 'M2.5 12S6 5.5 12 5.5 21.5 12 21.5 12 18 18.5 12 18.5 2.5 12 2.5 12ZM12 9.5a2.5 2.5 0 1 0 0 5 2.5 2.5 0 0 0 0-5Z',
    changes: 'M9 14L4 9l5-5M4 9h10a5.5 5.5 0 0 1 0 11h-3',
    open: 'M12 5a7 7 0 1 0 0 14 7 7 0 0 0 0-14Z',
    locked: 'M7 11V8a5 5 0 0 1 10 0v3M5.5 11h13v9h-13z',
    more: 'M6 9l6 6 6-6'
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
  const mark = state => A(E('span', null, 'review-mark'), icon(state));
  const chip = (state, text) => {
    const node = E('span', text, 'review-chip');
    node.dataset.state = state;
    return node;
  };
  const count = (total, word) => total + ' ' + word + (total === 1 ? '' : 's');

  const weekLabels = {done: 'Verified', review: 'To review', changes: 'Revision', open: 'In progress', locked: 'Locked'};
  function weekState(week) {
    return {Verified: 'done', Submitted: 'review', Revision: 'changes'}[week.status] || (week.unlocked ? 'open' : 'locked');
  }
  const awaitingReview = placement => placement?.status === 'Active' ? placement.weeks.filter(week => week.status === 'Submitted') : [];

  function weekProgress(placement) {
    const bar = E('div', null, 'review-progress');
    bar.setAttribute('aria-hidden', 'true');
    for (const week of placement.weeks) {
      const part = E('span');
      part.dataset.state = weekState(week);
      bar.append(part);
    }
    return bar;
  }

  function reportCard(report) {
    const met = report.objectives.filter(item => item.isComplete).length;
    const card = A(E('section', null, 'review-card'), A(E('header'),
      A(E('div'), E('h4', 'Company report' + (report.submissionNumber > 1 ? ' · Version ' + report.submissionNumber : '')),
        E('p', 'Submitted ' + date(report.submittedAt) + ' · ' + report.reportedHours + ' h reported', 'review-note')),
      report.decision ? chip(report.decision === 'Verified' ? 'done' : 'changes', report.decision) : null),
      E('h5', 'Company feedback'), E('p', report.companyFeedback || 'No company feedback entered.', 'review-text'));
    if (report.objectives.length) {
      card.append(E('h5', 'Objectives · ' + met + ' of ' + report.objectives.length + ' completed'),
        A(E('ul', null, 'review-objectives'), ...report.objectives.map(item => {
          const row = A(E('li'), mark(item.isComplete ? 'done' : 'open'), A(E('div'), E('strong', item.text),
            E('span', item.isComplete ? 'Completed' : 'Not completed', 'review-note'),
            item.evidence ? E('p', item.evidence, 'review-text review-evidence') : null));
          row.dataset.state = item.isComplete ? 'done' : 'open';
          return row;
        })));
    }
    if (report.notes) card.append(E('h5', 'Your review notes'), E('p', report.notes, 'review-text'));
    return card;
  }

  const taskLabels = {done: 'Completed', changes: 'Changes requested', review: 'Awaiting company review', open: 'No work submitted'};
  function taskCard(task) {
    const state = task.latestOutcome === 'Completed' ? 'done' : task.latestOutcome ? 'changes' : task.submissions.length ? 'review' : 'open';
    const meta = A(E('span', null, 'review-meta'), chip(state, taskLabels[state]), task.dueDate ? E('span', 'Due ' + date(task.dueDate)) : null,
      task.submissions.length ? E('span', count(task.submissions.length, 'submission')) : null,
      task.files.length ? E('span', count(task.files.length, 'file')) : null);
    const body = E('div', null, 'review-task-body');
    if (task.instructions) body.append(E('h5', 'Instructions'), E('p', task.instructions, 'review-text'));
    if (task.files.length) body.append(E('h5', 'Task files'), ...task.files.map(attachment));
    for (const submission of [...task.submissions].reverse()) {
      body.append(A(E('section', null, 'review-work'), E('h5', 'Student work · Version ' + submission.versionNumber + ' · ' + date(submission.submittedAt)),
        submission.description ? E('p', submission.description, 'review-text') : null, safeLink(submission.workUrl),
        ...submission.files.map(attachment),
        submission.outcome ? E('p', 'Company review: ' + submission.outcome, 'review-outcome') : null,
        submission.feedback ? E('p', submission.feedback, 'review-text') : null));
    }
    if (!body.childElementCount) body.append(E('p', 'No instructions, files or student work yet.', 'review-note'));
    const card = A(E('details', null, 'review-task'),
      A(E('summary'), mark(state), A(E('span', null, 'review-copy'), E('strong', task.title), meta), icon('more')), body);
    card.dataset.state = state;
    return card;
  }

  // The supervisor's review workspace: progress, weeks, the company's report, the work behind it, then the decision.
  function reviewView(root, placement, options) {
    const {weekId, onReview, drafts} = options;
    const selected = placement.weeks.find(week => week.weekId === weekId) || awaitingReview(placement)[0] ||
      placement.weeks.findLast(week => week.unlocked) || placement.weeks[0];
    const details = A(E('details', null, 'review-facts'), A(E('summary'), E('span', 'Placement details'), icon('more')), placementFacts(placement));
    root.replaceChildren(A(E('header', null, 'review-heading'),
      A(E('div'), E('h2', placement.studentName), E('p', placement.roleTitle + ' · ' + placement.companyName, 'review-note')),
      status(standing(placement.status)),
      A(E('p', null, 'review-total'), E('strong', placement.verifiedHours + ' / ' + placement.requiredHours + ' h'),
        E('span', 'verified · ' + placement.verifiedWeeks + ' of ' + placement.totalWeeks + ' weeks')),
      weekProgress(placement)), details);
    if (placement.endReason) root.append(E('p', placement.endReason, 'cycle-callout'));
    if (!selected) {
      root.append(E('p', 'No agreed weeks are recorded.'));
      return;
    }

    const rail = E('div', null, 'cycle-weeks review-weeks');
    rail.setAttribute('role', 'group');
    rail.setAttribute('aria-label', 'Training weeks');
    for (const week of placement.weeks) {
      const state = weekState(week);
      const button = A(B('', () => {
        reviewView(root, placement, {...options, weekId: week.weekId});
        root.querySelector('.review-weeks [aria-pressed="true"]')?.focus({preventScroll: true});
      }), icon(state), E('span', 'Week ' + week.weekNumber), E('small', weekLabels[state]));
      button.dataset.state = state;
      button.setAttribute('aria-pressed', String(week === selected));
      rail.append(button);
    }

    const state = weekState(selected);
    root.append(rail, A(E('header', null, 'review-week'),
      A(E('div'), E('h3', 'Week ' + selected.weekNumber + ' · ' + selected.workTitle), E('p', selected.allocatedHours + ' agreed hours', 'review-note')),
      chip(state, weekLabels[state])));

    const latest = selected.reports.at(-1);
    if (latest) root.append(reportCard(latest));
    else root.append(A(E('div', null, 'review-empty'), mark(state), E('p', selected.unlocked
      ? 'The company has not submitted a report for this week yet.' : 'This week opens after the company submits the previous report.')));
    if (selected.reports.length > 1) {
      root.append(A(E('details', null, 'review-facts'), A(E('summary'), E('span', 'Earlier versions (' + (selected.reports.length - 1) + ')'), icon('more')),
        ...selected.reports.slice(0, -1).reverse().map(reportCard)));
    }
    // A report already lists its objectives, so the plan is shown only while the company can still change it.
    if (selected.objectives.length && (!latest || state === 'changes')) {
      root.append(E('h4', 'Planned objectives'), A(E('ul', null, 'review-plan'), ...selected.objectives.map(item => E('li', item.text))));
    }
    root.append(E('h4', 'Tasks and submitted work' + (selected.tasks.length ? ' · ' + selected.tasks.length : '')));
    if (selected.tasks.length) root.append(...selected.tasks.map(taskCard));
    else root.append(E('p', 'No tasks recorded for this week.', 'review-note'));
    if (placement.status === 'Active' && state === 'review' && latest && !latest.decision) onReview(root, selected, latest, drafts);
  }

  function weeklyView(root, placement, {weekId} = {}) {
    const selected = placement.weeks.find(week => week.weekId === weekId) ||
      placement.weeks.find(week => week.status === 'Submitted') || placement.weeks[0];
    root.replaceChildren(placementHeading(placement));
    root.append(placementFacts(placement));
    if (placement.endReason) root.append(E('p', placement.endReason, 'cycle-callout'));
    if (!selected) {
      root.append(E('p', 'No agreed weeks are recorded.'));
      return;
    }
    const rail = E('div', null, 'cycle-weeks');
    rail.setAttribute('role', 'group');
    rail.setAttribute('aria-label', 'Training weeks');
    for (const week of placement.weeks) {
      const button = B('', () => {
        weeklyView(root, placement, {weekId: week.weekId});
        root.querySelector('[aria-pressed="true"]')?.focus();
      });
      button.setAttribute('aria-pressed', String(week === selected));
      button.append(E('span', 'Week ' + week.weekNumber), E('small', week.unlocked ? standing(week.status) : 'Locked'));
      rail.append(button);
    }
    root.append(rail, E('h3', 'Week ' + selected.weekNumber + ' · ' + selected.workTitle),
      E('p', selected.allocatedHours + ' agreed h', 'cycle-muted'));
    const latest = selected.reports.at(-1);
    if (latest) root.append(reportView(latest));
    else root.append(E('p', selected.unlocked ? 'The company has not submitted this report.' : 'Work opens after the previous report is submitted.'));
    if (selected.reports.length > 1) {
      root.append(A(E('details'), E('summary', 'Earlier report submissions'),
        ...selected.reports.slice(0, -1).reverse().map(reportView)));
    }
    root.append(E('h4', 'Weekly plan objectives'), objectives(selected.objectives, false), E('h4', 'Tasks and submitted work'));
    if (!selected.tasks.length) root.append(E('p', 'No tasks recorded for this week.', 'cycle-muted'));
    root.append(...selected.tasks.map(taskView));
  }

  const scoreLabels = {
    performance: 'Performance', responsibility: 'Responsibility', accuracy: 'Accuracy', attendance: 'Attendance and punctuality',
    teamwork: 'Teamwork', adaptability: 'Adaptability', learning: 'Learning', curriculum: 'Curriculum completion'
  };
  const academicLabels = {learning: 'Learning outcomes', engagement: 'Academic engagement', evidence: 'Training evidence'};

  function evaluationView(completion) {
    const panel = C.section('Company evaluation');
    const evaluation = completion.companyEvaluation;
    if (!evaluation) return A(panel, E('p', 'Awaiting the company evaluation.', 'cycle-muted'));
    const scores = Object.entries(scoreLabels).map(([key, label]) => [label, evaluation.scores[key]]);
    // Each criterion with a small bar, so strengths and weak spots read at a glance.
    const scoresView = A(E('ul', null, 'bw-score-list'), ...scores.map(([label, score]) => {
      const meter = E('span', null, 'bw-score-meter');
      meter.setAttribute('aria-hidden', 'true');
      const fill = E('span');
      fill.style.width = (score / 5 * 100) + '%';
      meter.append(fill);
      return A(E('li', null, score <= 2 ? 'is-low' : ''), E('span', label, 'bw-score-label'), meter, E('strong', score + ' / 5'));
    }));
    const radar = window.BridgewayRadar ? E('div') : null;
    if (radar) window.BridgewayRadar.mount(radar).update(scores.map(([, score]) => score), {submitted: true});
    return A(panel, E('p', 'Submitted ' + date(evaluation.submittedAt) + (evaluation.versionNumber > 1 ? ' · Version ' + evaluation.versionNumber : ''), 'cycle-muted'),
      radar ? A(E('div', null, 'evaluation-radar-workspace'), radar, scoresView) : scoresView,
      E('h3', 'Company comments'), E('p', evaluation.comments || 'No comments entered.', 'evaluation-comments'), signatureLine(evaluation, 'company'));
  }

  function academicView(assessment) {
    const panel = C.section('Academic assessment');
    if (!assessment) return A(panel, E('p', 'Awaiting the academic assessment.', 'cycle-muted'));
    return A(panel, E('p', 'Forwarded ' + date(assessment.submittedAt) + (assessment.versionNumber > 1 ? ' · Version ' + assessment.versionNumber : ''), 'cycle-muted'),
      A(E('ul', null, 'bw-outcome-list'), ...Object.entries(academicLabels).map(([key, label]) => {
        const met = assessment[key] === 'Meets requirements';
        return A(E('li'), E('span', label), E('span', assessment[key], 'bw-outcome ' + (met ? 'is-met' : 'is-follow-up')));
      })),
      E('h3', 'Assessment notes'), E('p', assessment.notes, 'evaluation-comments'), signatureLine(assessment, 'supervisor'));
  }

  // Who signed this version, or that the signature is still missing.
  function signatureLine(record, author) {
    if (record.signature && window.BridgewaySignature) return window.BridgewaySignature.status(record.signature);
    return E('p', 'Not signed yet. The ' + author + ' signs it before the certificate can be issued.', 'cycle-muted');
  }

  // The completion checklist, grouped by who acts at each stage, with overall progress and the next step.
  function checklistView(completion) {
    const c = completion.checklist;
    const issued = !!completion.certificate || completion.status === 'Completed';
    const stages = [
      ['Training', 'bi-calendar-check', [
        ['All weekly reports verified', c.allWeeksVerified, 'The supervisor verifies every weekly report.'],
        ['Required hours met · ' + completion.verifiedHours + ' / ' + completion.requiredHours + ' h', c.requiredHoursMet, 'Verified hours reach the required ' + completion.requiredHours + ' h.'],
        ['All active tasks completed', c.allTasksCompleted, 'The company marks every active task completed.']]],
      ['Company evaluation', 'bi-building', [
        ['Submitted', c.companyEvaluationSubmitted, 'The company submits its final evaluation.'],
        ['Signed', c.companyEvaluationSigned, 'The company signs its final evaluation.']]],
      ['Academic assessment', 'bi-mortarboard', [
        ['Forwarded', c.academicAssessmentSubmitted, 'The academic supervisor forwards the academic assessment.'],
        ['Covers the latest company evaluation', c.assessmentMatchesEvaluation, 'The academic supervisor assesses the latest company evaluation.'],
        ['All outcomes meet requirements', c.allOutcomesMet, 'The academic supervisor records the follow-up result.'],
        ['Signed', c.academicAssessmentSigned, 'The academic supervisor signs the academic assessment.']]],
      ['College', 'bi-patch-check', [
        ['Completion confirmed and certificate issued', issued, 'The college administrator confirms completion and issues the certificate.']]]
    ];
    const items = stages.flatMap(([, , list]) => list);
    const done = items.filter(([, complete]) => complete).length;
    // A send-back keeps the review with the side it was returned to, even when its items are already ticked.
    const open = (completion.returns || []).find(item => !item.resolvedAt);
    const returned = open && {
      Company: [stages[1], 'The company revises its evaluation and sends it to the academic supervisor again.'],
      Supervisor: [stages[2], 'The academic supervisor revises the assessment, or returns the evaluation to the company.']
    }[open.to];
    const next = returned ? [, , returned[1]] : items.find(([, complete]) => !complete);
    const current = returned ? returned[0] : stages.find(([, , list]) => list.some(([, ok]) => !ok));

    const panel = C.section('Completion checklist');
    panel.classList.add('bw-checklist-panel');
    const summary = E('div', null, 'bw-checklist-summary');
    const count = E('p', null, 'bw-checklist-count');
    count.append(E('strong', String(done)), E('span', ' of ' + items.length + ' complete'));
    const bar = E('div', null, 'bw-checklist-bar');
    bar.setAttribute('role', 'progressbar');
    bar.setAttribute('aria-label', 'Completion progress');
    bar.setAttribute('aria-valuemin', '0');
    bar.setAttribute('aria-valuemax', String(items.length));
    bar.setAttribute('aria-valuenow', String(done));
    const fill = E('span');
    fill.style.width = Math.round(done / items.length * 100) + '%';
    bar.append(fill);
    const nextLine = E('p', next ? 'Next: ' + next[2] : 'Every requirement is complete.', 'bw-checklist-next');
    summary.append(count, bar, nextLine);

    const grid = E('div', null, 'bw-checklist-stages');
    for (const [stage, icon, list] of stages) {
      const complete = list.every(([, ok]) => ok);
      const card = E('section', null, 'bw-checklist-stage' + (complete ? ' is-complete' : '') + (list === current?.[2] ? ' is-current' : ''));
      const head = E('header', null, 'bw-checklist-stage-head');
      const symbol = E('i', null, 'bi ' + icon);
      symbol.setAttribute('aria-hidden', 'true');
      head.append(symbol, E('h3', stage), E('span', list.filter(([, ok]) => ok).length + '/' + list.length, 'bw-checklist-stage-count'));
      const ul = E('ul', null, 'bw-checklist-items');
      for (const [label, ok] of list) {
        const li = E('li', null, ok ? 'is-done' : 'is-pending');
        const mark = E('i', null, ok ? 'bi bi-check-circle-fill' : 'bi bi-circle');
        mark.setAttribute('aria-hidden', 'true');
        li.append(mark, E('span', label), E('span', ok ? 'Completed' : 'Pending', 'bw-visually-hidden'));
        ul.append(li);
      }
      card.append(head, ul);
      grid.append(card);
    }
    return A(panel, summary, grid);
  }

  function confirmAction(title, message, action) {
    return window.BridgewayUX.confirmAction({title, message, action});
  }

  async function showPlacement(id) {
    const root = E('div', null, 'cycle-training');
    const dialog = C.dialog('Training progress', A(root, E('p', 'Loading training…')));
    try {
      const placement = await api.get(placementPath(id));
      if (dialog.open) weeklyView(root, placement);
    } catch (error) {
      root.replaceChildren(errorText(error));
    }
  }

  window.BridgewayTrainingReview = {
    placementPath, date, standing, errorText, facts, matches, mountTab, placementHeading, placementFacts, weeklyView, reviewView, awaitingReview, chip,
    evaluationView, academicView, academicLabels, checklistView, confirmAction, showPlacement
  };
})();
