/* The company's evaluation opens when the server checklist confirms training is complete. */
document.addEventListener('DOMContentLoaded', () => {
  'use strict';
  const api = window.BridgewayApi;
  if (api.user()?.role !== 'CompanyAdmin') return;
  const { E, A, B, say } = window.BridgewayCycle;
  const get = id => document.getElementById(id);
  const panel = get('tab-final-evaluation');
  const root = get('companyEvaluationDetail');
  const lock = get('companyEvaluationState');
  const list = get('companyEvaluationStudents');
  const picker = get('evaluationStudentSelect');
  const search = get('evaluationStudentSearch');
  const submit = get('submitRubricBtn');
  const reset = get('resetRubricBtn');
  const comments = get('evaluationComments');
  const error = get('companyEvaluationError');
  const rows = [...get('rubricCriteriaContainer').querySelectorAll('.bw-rubric-rating-row')];
  const keys = ['performance', 'responsibility', 'accuracy', 'attendance', 'teamwork', 'adaptability', 'learning', 'curriculum'];
  const requirements = [
    ['allWeeksVerified', 'Every agreed weekly report is verified'],
    ['requiredHoursMet', 'The required training hours are verified'],
    ['allTasksCompleted', 'Every active task is completed']
  ];
  const drafts = new Map();
  let placements = [], listingError = '', selectedId, placement, completion, busy = false, version = 0, canSubmit = false;
  comments.maxLength = 3000;

  // The company signs its final evaluation. The pad sits just above the submit footer and is kept per student,
  // so a failed submit or a switch to another intern never loses a signature.
  const signatureSlot = E('div', null, 'company-evaluation-signature');
  root.querySelector('.assessment-footer').before(signatureSlot);
  const pads = new Map();
  // Shown when the academic supervisor sent the evaluation back: who, when and what to change.
  const returnNote = E('div', null, 'bw-return-note');
  returnNote.setAttribute('role', 'status');
  root.querySelector('.assessment-canvas').before(returnNote);
  const openReturn = () => (completion?.returns || []).find(item => !item.resolvedAt && item.to === 'Company');
  const statement = 'By signing, you confirm this final evaluation on behalf of your company. Your signature appears on the student’s completion certificate.';
  const padFor = id => {
    if (!pads.has(id)) pads.set(id, window.BridgewaySignature.create({ name: api.user()?.name || '', statement }));
    return pads.get(id);
  };

  function renderSignature() {
    signatureSlot.replaceChildren();
    const signed = completion?.companyEvaluation?.signature;
    if (canSubmit) {
      const pad = padFor(selectedId);
      pad.setDisabled(busy);
      signatureSlot.append(pad.element);
    } else if (signed) {
      signatureSlot.append(window.BridgewaySignature.status(signed));
    } else if (completion?.signaturePending === 'Company') {
      // Sent before signatures were required: sign it without changing the ratings.
      const pad = padFor(selectedId);
      const signError = E('p', '', 'cycle-form-error');
      signError.setAttribute('role', 'alert');
      const sign = B('Sign evaluation', async () => {
        if (busy) return;
        if (pad.isEmpty()) { signError.textContent = 'Add your signature: draw it in the box or type your name.'; pad.focus(); return; }
        const id = selectedId;
        busy = true;
        sign.disabled = true;
        pad.setDisabled(true);
        signError.textContent = '';
        try {
          completion = await api.post('/api/placements/' + id + '/sign-evaluation', { kind: 'Company', signature: pad.value() });
          pads.delete(id);
          render();
          say('Evaluation signed.');
        } catch (problem) {
          signError.textContent = problem.message;
        } finally {
          busy = false;
          sign.disabled = false;
          pad.setDisabled(false);
        }
      }, true);
      signatureSlot.append(E('p', 'This evaluation was sent before signatures were required. Sign it so the college can issue the certificate.', 'cycle-muted'),
        pad.element, signError, A(E('div', null, 'bw-signature-actions'), sign));
    }
    signatureSlot.hidden = !signatureSlot.childElementCount;
  }

  function directory() {
    const focused = list.contains(document.activeElement) && document.activeElement.dataset.placementId;
    const query = search.value.trim().toLowerCase();
    picker.replaceChildren(...placements.map(item => Object.assign(E('option', item.studentName), { value: item.placementId })));
    picker.value = selectedId || '';
    list.replaceChildren(...placements.filter(item => (item.studentName + ' ' + item.roleTitle).toLowerCase().includes(query)).map(item => {
      const button = A(B('', () => open(item.placementId)), E('strong', item.studentName), E('span', item.roleTitle),
        E('span', item.verifiedWeeks + ' / ' + item.totalWeeks + ' weeks verified'));
      button.className = 'company-student-button';
      button.dataset.placementId = item.placementId;
      button.setAttribute('aria-controls', root.id);
      button.setAttribute('aria-pressed', String(item.placementId === selectedId));
      return button;
    }));
    if (focused) [...list.children].find(button => button.dataset.placementId === focused)?.focus();
    const empty = get('evaluationStudentEmpty');
    empty.hidden = list.childElementCount > 0 && !listingError;
    empty.replaceChildren(listingError || (placements.length ? 'No matching interns.' : 'No placements yet.'));
    if (listingError) empty.append(' ', B('Retry', () => window.BridgewayCompanyTraining.load()));
  }

  function draft() {
    return {
      scores: Object.fromEntries(keys.map((key, i) => [key, Number(rows[i].querySelector('.is-active')?.dataset.val || 0)])),
      comments: comments.value
    };
  }

  function showScores(data) {
    rows.forEach((row, i) => row.querySelectorAll('.bw-scale-btn').forEach(button =>
      button.classList.toggle('is-active', Number(button.dataset.val) === data?.scores[keys[i]])));
    comments.value = data?.comments || '';
    window.updateRubricHUD();
    comments.dispatchEvent(new Event('input', { bubbles: true }));
  }

  function showLock(...content) {
    lock.hidden = false;
    lock.replaceChildren(...content);
    root.classList.add('is-evaluation-locked');
  }

  function setControls(editable) {
    root.querySelectorAll('.bw-scale-btn, .bw-prompt-chip').forEach(button => { button.disabled = !editable; });
    reset.hidden = !canSubmit;
    reset.disabled = !editable;
    comments.readOnly = !editable;
    submit.hidden = !canSubmit;
    if (editable) window.updateRubricHUD();
    else submit.disabled = true;
  }

  function render() {
    const { checklist, companyEvaluation } = completion;
    const requirementsMet = requirements.every(([key]) => checklist[key]);
    const sentBack = openReturn();
    canSubmit = completion.status === 'Active' && requirementsMet && completion.stage === 'Company';
    returnNote.replaceChildren();
    returnNote.hidden = !sentBack;
    if (sentBack) returnNote.append(window.BridgewayReturns.note(sentBack, 'Revise the evaluation below, sign it and submit it again.'));
    get('assessmentStudentName').textContent = placement.studentName;
    get('assessmentStudentRole').textContent = placement.roleTitle;
    get('assessmentStudentAvatar').textContent = placement.studentName.trim().split(/\s+/).slice(0, 2).map(word => word[0]).join('');
    get('evaluationCollege').textContent = placement.collegeName;
    get('assessmentStudentProgress').textContent = placement.verifiedWeeks + ' / ' + placement.totalWeeks + ' weeks verified';
    const saved = drafts.get(selectedId);
    if (canSubmit || companyEvaluation) {
      lock.hidden = true;
      root.classList.remove('is-evaluation-locked');
      get('companyEvaluationRadar').dataset.submitted = String(Boolean(companyEvaluation) && !canSubmit);
      showScores(canSubmit ? saved || companyEvaluation : companyEvaluation);
      setControls(canSubmit && !busy);
      const footer = root.querySelector('.assessment-footer small');
      footer.textContent = canSubmit ? (sentBack ? 'Your revised evaluation goes back to the academic supervisor.' : 'Complete every criterion before submitting.')
        : completion.stage === 'Completed' ? 'Company evaluation submitted. The internship is complete.'
        : 'Company evaluation submitted. It can change only if the academic supervisor sends it back.';
      if (companyEvaluation && saved && !canSubmit) error.append(draftCopy(saved));
      renderSignature();
    } else {
      signatureSlot.replaceChildren();
      signatureSlot.hidden = true;
      setControls(false);
      showLock(E('h3', completion.status === 'Active' ? 'Evaluation opens after training verification' : 'This placement is closed'),
        E('p', completion.verifiedHours + ' / ' + completion.requiredHours + ' required hours verified'),
        A(E('ul', null, 'company-evaluation-checklist'), ...requirements.map(([key, label]) =>
          E('li', (checklist[key] ? 'Met · ' : 'Pending · ') + label))),
        saved ? draftCopy(saved) : null);
    }
    window.BridgewayUX?.remember(root);
  }

  function draftCopy(saved) {
    const copy = E('details', null, 'company-training-history');
    copy.append(E('summary', 'Your unsent evaluation draft'),
      A(E('ul'), ...rows.map((row, i) => E('li', row.querySelector('.bw-rubric-criterion-name').textContent + ' · ' +
        (saved.scores[keys[i]] ? saved.scores[keys[i]] + ' / 5' : 'Unrated')))),
      E('p', saved.comments, 'cycle-evidence'));
    return copy;
  }

  const completionUrl = id => '/api/placements/' + id + '/completion';
  async function open(id) {
    if (busy || !placements.some(item => item.placementId === id)) return;
    const request = ++version;
    selectedId = id;
    canSubmit = false;
    root.hidden = false;
    get('companyEvaluationPrompt').hidden = true;
    error.replaceChildren();
    showLock(E('p', 'Loading evaluation…'));
    root.setAttribute('aria-busy', 'true');
    directory();
    try {
      const [current, evaluation] = await Promise.all([api.get('/api/placements/' + id), api.get(completionUrl(id))]);
      if (request !== version) return;
      placement = current;
      completion = evaluation;
      render();
    } catch (problem) {
      if (request === version) showLock(E('p', problem.message, 'cycle-form-error'), B('Retry', () => open(id)));
    } finally {
      if (request === version) root.removeAttribute('aria-busy');
    }
  }

  // Use the shared rating buttons and confirmation, but replace the placeholder submit handler.
  submit.addEventListener('click', async event => {
    event.stopImmediatePropagation();
    if (busy || !canSubmit) return;
    const id = selectedId;
    const data = draft();
    if (Object.values(data.scores).some(score => score < 1 || score > 5)) return;
    const pad = padFor(id);
    if (pad.isEmpty()) {
      error.textContent = 'Add your signature before submitting: draw it in the box or type your name.';
      pad.focus();
      return;
    }
    drafts.set(id, data);
    busy = true;
    root.setAttribute('aria-busy', 'true');
    setControls(false);
    pad.setDisabled(true);
    error.replaceChildren();
    try {
      const revised = Boolean(openReturn());
      completion = await api.post('/api/placements/' + id + '/company-evaluation',
        { scores: data.scores, comments: data.comments.trim() || null, signature: pad.value() });
      drafts.delete(id);
      pads.delete(id);
      render();
      window.BridgewayCompanyTraining.load();
      say(revised ? 'Revised evaluation sent to the academic supervisor.' : 'Final evaluation submitted.');
    } catch (problem) {
      error.textContent = problem.message;
      if (problem.code === 'conflict' || problem.status === 409) {
        try {
          completion = await api.get(completionUrl(id));
          render();
          if (root.classList.contains('is-evaluation-locked')) lock.prepend(E('p', problem.message, 'cycle-form-error'));
          window.BridgewayCompanyTraining.load();
        } catch (refreshError) {
          error.append(E('span', refreshError.message));
        }
      }
    } finally {
      busy = false;
      setControls(canSubmit);
      if (pads.has(id)) pads.get(id).setDisabled(false);
      root.removeAttribute('aria-busy');
    }
  }, true);

  function rememberDraft() {
    if (canSubmit && !busy) drafts.set(selectedId, draft());
  }
  root.addEventListener('click', event => {
    if (event.target.closest('.bw-scale-btn, .bw-prompt-chip, #resetRubricBtn')) rememberDraft();
  });
  comments.addEventListener('input', rememberDraft);
  get('clearCompanyEvaluation').addEventListener('click', () => {
    if (busy) return;
    ++version;
    canSubmit = false;
    selectedId = placement = completion = undefined;
    root.removeAttribute('aria-busy');
    root.hidden = true;
    get('companyEvaluationPrompt').hidden = false;
    directory();
    search.focus();
  });
  picker.addEventListener('change', () => open(picker.value));
  search.addEventListener('input', directory);
  window.selectInternForRubric = id => open(id);
  document.addEventListener('bridgeway:company-placements', event => {
    ({ placements, error: listingError } = event.detail);
    directory();
  });
  let active = panel.classList.contains('is-active');
  new MutationObserver(() => {
    const openTab = panel.classList.contains('is-active');
    if (openTab && !active && selectedId) open(selectedId);
    active = openTab;
  }).observe(panel, { attributes: true, attributeFilter: ['class'] });
});
