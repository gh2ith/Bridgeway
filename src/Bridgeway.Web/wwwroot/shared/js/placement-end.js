/* Ending a placement early. The student asks for a withdrawal or transfer, the host company for a termination or transfer;
   the assigned academic supervisor may add a note; the student's college administrator decides. What each viewer may do
   comes from the flags on the placement record the server returns.

   The pieces are placed separately so a rare, risky action never competes with daily work:
   - trigger(): a "More" menu on the placement card holding the danger item, for the student or company;
   - banner():  an amber status banner while a request waits (with its details and actions behind a toggle), or a short
                record of how the placement ended;
   - flag():    an amber "End requested" badge for list rows. */
(() => {
  'use strict';
  const types = {
    Withdrawal: ['Withdrawal', 'You leave this internship.', 'box-arrow-left'],
    Termination: ['Termination', 'The company ends the internship.', 'x-octagon'],
    Transfer: ['Transfer', 'The student continues at another company.', 'arrow-left-right']
  };
  const statusCopy = { Open: 'Waiting for the college', Approved: 'Approved', Declined: 'Declined', Cancelled: 'Cancelled' };
  const requesterCopy = { Student: 'the student', CompanyAdmin: 'the host company' };
  const day = value => new Intl.DateTimeFormat('en-GB', { dateStyle: 'medium', timeZone: 'Asia/Amman' }).format(new Date(value));
  const role = () => window.BridgewayApi.user()?.role;

  function tools() {
    const C = window.BridgewayCycle;
    const icon = (name, cls) => { const glyph = C.E('i', null, 'bi bi-' + name + (cls ? ' ' + cls : '')); glyph.setAttribute('aria-hidden', 'true'); return glyph; };
    return { ...C, api: window.BridgewayApi, icon };
  }

  // Runs a write, then hands the saved placement back so the caller redraws. Keeps the dialog open on failure.
  async function run(T, placement, button, error, action, message, onChange) {
    if (button.disabled) return false;
    button.disabled = true;
    error.textContent = '';
    try {
      const saved = await action();
      T.say(message);
      onChange?.(saved);
      return true;
    } catch (failure) {
      error.textContent = failure.message;
      if (failure.code === 'conflict') {
        try { onChange?.(await T.api.get('/api/placements/' + encodeURIComponent(placement.placementId))); } catch { /* Keep the message. */ }
      }
      return false;
    } finally {
      button.disabled = false;
    }
  }

  function formDialog(T, title, nodes, submitText, submit, danger) {
    const { E, A, dialog } = T;
    const error = E('p', '', 'cycle-form-error');
    error.setAttribute('role', 'alert');
    const save = E('button', submitText, danger ? 'cycle-button is-danger placement-end-submit' : 'cycle-button is-primary');
    save.type = 'submit';
    save.dataset.confirmation = 'custom';
    const form = A(E('form', null, 'cycle-form placement-end-form'), ...nodes, error, A(E('div', null, 'cycle-actions'), save));
    const modal = dialog(title, form);
    form.addEventListener('submit', async event => {
      event.preventDefault();
      if (!form.reportValidity()) return;
      if (await submit(save, error)) {
        form.dataset.committed = 'true';
        modal.close();
      }
    });
    return { modal, form, save };
  }

  // What approval would mean, stated before anyone commits to it.
  function risk(T, placement, heading) {
    const { E, A, icon } = T;
    const hours = placement.verifiedHours;
    return A(E('div', null, 'placement-end-risk'), icon('exclamation-triangle-fill'),
      A(E('div'), E('strong', heading), A(E('ul'),
        E('li', 'Training stops on the day the college approves. No later week can be verified.'),
        E('li', `The ${hours} verified hour${hours === 1 ? '' : 's'} stay with this placement and do not move to a new one.`),
        E('li', 'An ended placement cannot be reactivated.'))));
  }

  function typeChoice(T, allowed, chosen, name) {
    const { E, A, icon } = T;
    const group = A(E('fieldset', null, 'placement-end-types'), E('legend', 'What should happen?'));
    allowed.forEach((value, index) => {
      const [label, copy, glyph] = types[value];
      const input = E('input');
      input.type = 'radio';
      input.name = name;
      input.value = value;
      input.required = true;
      input.checked = value === chosen || (!chosen && index === 0);
      group.append(A(E('label', null, 'placement-end-type'), input, icon(glyph), A(E('span'), E('strong', label), E('small', copy))));
    });
    return { wrap: group, value: () => group.querySelector('input:checked')?.value };
  }

  // A short second step before anything risky is sent. Resolves true only when the person confirms.
  function confirmStep(T, { tone = 'danger', glyph, title, message, facts = [], back, go }) {
    const { E, A } = T;
    return new Promise(resolve => {
      const d = E('dialog', null, `cycle-dialog bw-dialog-surface placement-end-confirm is-${tone}`);
      const heading = E('h2', title);
      heading.id = 'placement-end-confirm-' + crypto.randomUUID();
      d.setAttribute('aria-labelledby', heading.id);
      const copy = E('p', message, 'placement-end-confirm-copy');
      copy.id = heading.id + '-copy';
      d.setAttribute('aria-describedby', copy.id);
      const summary = facts.length ? A(E('dl', null, 'placement-end-facts placement-end-confirm-facts'),
        ...facts.flatMap(([label, value]) => [E('dt', label), E('dd', value)])) : null;
      const cancel = E('button', back, 'cycle-button');
      const proceed = E('button', go, tone === 'danger' ? 'cycle-button placement-end-submit' : 'cycle-button is-primary');
      cancel.type = proceed.type = 'button';
      cancel.dataset.confirmation = proceed.dataset.confirmation = 'custom';
      cancel.autofocus = true;
      cancel.addEventListener('click', () => d.close('back'));
      proceed.addEventListener('click', () => d.close('go'));
      d.append(A(E('div', null, 'placement-end-confirm-mark'), T.icon(glyph)), heading, copy, summary || '',
        A(E('div', null, 'placement-end-confirm-actions'), cancel, proceed));
      d.addEventListener('close', () => { const ok = d.returnValue === 'go'; d.remove(); resolve(ok); }, { once: true });
      document.body.append(d);
      d.showModal();
    });
  }

  function requestDialog(T, placement, onChange) {
    const { E, field } = T;
    const student = role() === 'Student';
    const kind = typeChoice(T, student ? ['Withdrawal', 'Transfer'] : ['Termination', 'Transfer'], null, 'end-type-' + placement.placementId);
    const reason = field('Reason for the college', '', 'textarea');
    reason.input.required = true;
    reason.input.maxLength = 1500;
    reason.input.rows = 4;
    reason.input.placeholder = student ? 'What has happened, and what you need from the college' : 'What has happened, and any steps already taken with the student';
    const intro = E('p', student
      ? 'Your college decides. Your supervisor and host company can see the request. Until then, keep working as usual.'
      : 'The student’s college decides. The student and their supervisor can see the request. Until then, training continues.', 'cycle-muted');
    const hours = placement.verifiedHours;
    formDialog(T, 'End this placement early?', [risk(T, placement, 'If the college approves'), intro, kind.wrap, reason.wrap],
      'Review request', async (button, error) => {
        const label = types[kind.value()]?.[0] || kind.value();
        const ok = await confirmStep(T, {
          glyph: 'exclamation-octagon',
          title: `Send a ${label.toLowerCase()} request?`,
          message: 'If the college approves, this placement ends and cannot be restarted. You can cancel the request while the college is deciding.',
          facts: [['Request', label], ['Verified hours', `${hours} — stay with this placement`]],
          back: 'Go back', go: 'Send request'
        });
        if (!ok) return false;
        return run(T, placement, button, error,
          () => T.api.post('/api/placements/' + encodeURIComponent(placement.placementId) + '/end-requests', { endType: kind.value(), reason: reason.input.value }),
          'Sent to your college for a decision.', onChange);
      });
  }

  /** The placement card's "More" menu: the caller's everyday items first, then "End placement early…" (separated, in red) for the
      student or host company of an active placement with no request waiting. Returns null when there is nothing to show. */
  function trigger(placement, { onChange, items = [] } = {}) {
    if (!window.BridgewayCycle || !placement) return null;
    const canEnd = placement.status === 'Active' && ['Student', 'CompanyAdmin'].includes(role())
      && !(placement.endRequests || []).some(item => item.status === 'Open');
    if (!items.length && !canEnd) return null;
    const T = tools();
    const { E, A } = T;
    const menu = E('details', null, 'placement-end-menu');
    const toggle = E('summary', null, 'placement-end-menu-toggle');
    toggle.setAttribute('aria-label', 'Placement options');
    toggle.title = 'Placement options';
    toggle.append(T.icon('three-dots'));
    const list = E('div', null, 'placement-end-menu-list');
    const entry = (label, hint, glyph, action, danger) => {
      const item = E('button', null, 'placement-end-menu-item' + (danger ? ' is-danger' : ''));
      item.type = 'button';
      item.dataset.confirmation = 'custom';
      item.append(T.icon(glyph), A(E('span'), E('strong', label), hint ? E('small', hint) : ''));
      item.addEventListener('click', () => { menu.open = false; action(); });
      return item;
    };
    items.forEach(({ label, hint, icon, action }) => list.append(entry(label, hint, icon, action)));
    if (canEnd) {
      if (items.length) list.append(E('hr', null, 'placement-end-menu-divider'));
      list.append(entry('End placement early…', 'Ask the college to end it', 'box-arrow-right', () => requestDialog(T, placement, onChange), true));
    }
    const close = event => { if (!menu.contains(event.target)) menu.open = false; };
    menu.addEventListener('toggle', () => {
      if (menu.open) { document.addEventListener('click', close, true); list.querySelector('button')?.focus(); } else document.removeEventListener('click', close, true);
    });
    menu.addEventListener('keydown', event => {
      if (!menu.open) return;
      const buttons = [...list.querySelectorAll('button')], at = buttons.indexOf(document.activeElement);
      if (event.key === 'Escape') { event.stopPropagation(); menu.open = false; toggle.focus(); }
      else if (event.key === 'ArrowDown' || event.key === 'ArrowUp') { event.preventDefault(); buttons[(at + (event.key === 'ArrowDown' ? 1 : -1) + buttons.length) % buttons.length]?.focus(); }
    });
    menu.append(toggle, list);
    return menu;
  }

  function requestFacts(T, item) {
    const { E, A } = T;
    const facts = A(E('dl', null, 'placement-end-facts'),
      E('dt', 'Asked for'), E('dd', types[item.endType]?.[0] || item.endType),
      E('dt', 'Reason'), E('dd', item.reason));
    if (item.supervisorNote) facts.append(E('dt', 'Supervisor note'), E('dd', item.supervisorNote + (item.supervisorName ? ' — ' + item.supervisorName : '')));
    if (item.decidedAt) facts.append(E('dt', statusCopy[item.status] || item.status),
      E('dd', [item.decidedByName, day(item.decidedAt), item.decisionNote].filter(Boolean).join(' · ')));
    return facts;
  }

  function actionsFor(T, placement, item, onChange) {
    const { E, A, B, field } = T;
    const path = '/api/end-requests/' + encodeURIComponent(item.requestId);
    const bar = E('div', null, 'cycle-actions placement-end-actions');
    if (item.canDecide) {
      const approve = B('Approve and end placement', () => {
        const kind = typeChoice(T, Object.keys(types), item.endType, 'decide-type-' + item.requestId);
        const note = field('Reason recorded on the placement (optional)', '', 'textarea');
        note.input.maxLength = 1500;
        note.input.placeholder = 'Leave blank to use the requester’s reason';
        formDialog(T, 'Approve and end this placement?', [risk(T, placement, 'Approving ends the placement today'), kind.wrap, note.wrap],
          'Approve and end placement', (button, error) => run(T, placement, button, error,
            () => T.api.put(path + '/decision', { decision: 'approve', endType: kind.value(), note: note.input.value || null }), 'Placement ended.', onChange), true);
      });
      approve.className = 'cycle-button is-danger';
      const decline = B('Decline', () => {
        const note = field('Why the placement continues', '', 'textarea');
        note.input.required = true;
        note.input.maxLength = 1500;
        formDialog(T, 'Decline this request?', [E('p', 'The placement continues. Your note is shown to everyone on the placement.', 'cycle-muted'), note.wrap],
          'Decline request', (button, error) => run(T, placement, button, error,
            () => T.api.put(path + '/decision', { decision: 'decline', note: note.input.value }), 'Request declined. The placement continues.', onChange));
      });
      bar.append(approve, decline);
    }
    if (item.canNote) {
      bar.append(B(item.supervisorNote ? 'Edit your note' : 'Add a note for the college', () => {
        const note = field('Your note for the college', item.supervisorNote || '', 'textarea');
        note.input.required = true;
        note.input.maxLength = 1500;
        formDialog(T, item.supervisorNote ? 'Edit your note' : 'Add a note', [E('p', 'Your note informs the college’s decision. It does not approve or decline the request.', 'cycle-muted'), note.wrap],
          'Save note', (button, error) => run(T, placement, button, error, () => T.api.put(path + '/note', { note: note.input.value }), 'Note saved.', onChange));
      }));
    }
    if (item.canCancel) {
      const cancel = B('Cancel request', async () => {
        const ok = await confirmStep(T, { tone: 'neutral', glyph: 'arrow-counterclockwise', title: 'Cancel your request?',
          message: 'The placement continues as normal and the college will no longer be asked to decide. You can send a new request later.',
          back: 'Keep request', go: 'Cancel request' });
        if (!ok) return;
        const error = E('p', '', 'cycle-form-error');
        error.setAttribute('role', 'alert');
        bar.after(error);
        await run(T, placement, cancel, error, () => T.api.put(path + '/cancel'), 'Request cancelled. The placement continues.', onChange);
      });
      cancel.dataset.confirmation = 'custom';
      bar.append(cancel);
    }
    return bar.childElementCount ? bar : null;
  }

  function banner(placement, { onChange } = {}) {
    if (!window.BridgewayCycle || !placement) return null;
    const T = tools();
    const { E, A } = T;
    const requests = placement.endRequests || [];
    const open = requests.find(item => item.status === 'Open');
    const earlier = requests.filter(item => item !== open);
    const viewer = role();

    if (open) {
      const mine = open.canCancel;
      const who = mine ? 'You asked' : (open.requesterRole === 'Student' ? 'The student asked' : 'The host company asked');
      const title = viewer === 'CollegeAdmin' ? 'A request to end this placement needs your decision'
        : mine ? 'Your request to end this placement is with the college'
        : (open.requesterRole === 'Student' && viewer === 'Student') ? 'A request to end this placement is with the college'
        : `${open.requesterRole === 'CompanyAdmin' ? 'The host company' : 'The student'} asked the college to end this placement`;
      const details = A(E('details', null, 'placement-end-details'), E('summary', 'View request'), requestFacts(T, open),
        earlier.length ? A(E('div', null, 'placement-end-earlier'), E('p', 'Earlier requests', 'placement-end-label'), ...earlier.map(item => requestFacts(T, item))) : null);
      if (viewer === 'CollegeAdmin' || open.canNote) details.open = true;
      const root = A(E('section', null, 'placement-end-banner is-open'), T.icon('exclamation-triangle-fill', 'placement-end-glyph'),
        A(E('div', null, 'placement-end-body'), E('strong', title),
          E('p', `${who} for a ${(types[open.endType]?.[0] || open.endType).toLowerCase()} on ${day(open.createdAt)}. Training continues until the college decides.`),
          details, actionsFor(T, placement, open, onChange)));
      root.setAttribute('role', 'status');
      return root;
    }
    if (placement.status === 'Left') {
      const label = placement.endType ? types[placement.endType]?.[0] || placement.endType : 'Ended early';
      return A(E('section', null, 'placement-end-banner is-ended'), T.icon('sign-stop', 'placement-end-glyph'),
        A(E('div', null, 'placement-end-body'), E('strong', `Placement ended early${placement.endType ? ': ' + label.toLowerCase() : ''}`),
          E('p', [placement.endDate ? day(placement.endDate) : null, placement.endReason].filter(Boolean).join(' · ')),
          earlier.length ? A(E('details', null, 'placement-end-details'), E('summary', 'View requests'), ...earlier.map(item => requestFacts(T, item))) : null));
    }
    if (earlier.length && earlier[0].status === 'Declined' && viewer !== 'CollegeAdmin') {
      const last = earlier[0];
      return A(E('section', null, 'placement-end-banner is-declined'), T.icon('info-circle', 'placement-end-glyph'),
        A(E('div', null, 'placement-end-body'), E('strong', 'The college declined the request to end this placement'),
          E('p', [day(last.decidedAt), last.decisionNote].filter(Boolean).join(' · ')),
          A(E('details', null, 'placement-end-details'), E('summary', 'View request'), ...earlier.map(item => requestFacts(T, item)))));
    }
    return null;
  }

  /** An amber badge for list rows whose placement has a request waiting for the college. */
  function flag(row) {
    if (!row?.openEndRequest || !window.BridgewayCycle) return null;
    const T = tools();
    const badge = T.E('span', null, 'placement-end-flag');
    badge.append(T.icon('exclamation-triangle-fill'), T.E('span', role() === 'CollegeAdmin' ? 'End requested — decide' : 'End requested'));
    return badge;
  }

  window.BridgewayPlacementEnd = { trigger, banner, flag };
})();
