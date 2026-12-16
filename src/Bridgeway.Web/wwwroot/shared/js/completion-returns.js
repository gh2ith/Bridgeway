/* Sending a completion review back one step: the academic supervisor returns the company evaluation to the company, and the
   college administrator returns the academic assessment to the supervisor. Shared by the company, supervisor and college screens. */
(() => {
  'use strict';
  const who = { Supervisor: 'the academic supervisor', College: 'the college administrator', Company: 'the company' };
  const day = value => new Date(value).toLocaleDateString(undefined, { day: 'numeric', month: 'short', year: 'numeric' });

  function el(tag, text, cls) {
    const node = document.createElement(tag);
    if (text != null) node.textContent = text;
    if (cls) node.className = cls;
    return node;
  }

  /** The open send-back addressed to the viewer: who sent it, when, the reason, and what to do now. */
  function note(item, instruction) {
    const box = el('div', null, 'bw-return-callout');
    const icon = el('i', null, 'bi bi-arrow-return-left');
    icon.setAttribute('aria-hidden', 'true');
    const body = el('div');
    body.append(el('p', 'Sent back by ' + who[item.from] + ' · ' + day(item.returnedAt), 'bw-return-title'),
      el('blockquote', item.reason, 'bw-return-reason'));
    if (instruction) body.append(el('p', instruction, 'bw-return-instruction'));
    box.append(icon, body);
    return box;
  }

  /** Where the review is while it waits on someone else after the viewer sent it back. */
  function waiting(item) {
    const box = el('div', null, 'bw-return-callout is-waiting');
    const icon = el('i', null, 'bi bi-hourglass-split');
    icon.setAttribute('aria-hidden', 'true');
    const body = el('div');
    body.append(el('p', 'Sent back to ' + who[item.to] + ' · ' + day(item.returnedAt), 'bw-return-title'),
      el('blockquote', item.reason, 'bw-return-reason'),
      el('p', 'Waiting for ' + who[item.to] + ' to send a revised version.', 'bw-return-instruction'));
    box.append(icon, body);
    return box;
  }

  /** Every send-back so far, oldest first, folded away so it never competes with the current step. */
  function history(returns) {
    if (!returns?.length) return null;
    const details = el('details', null, 'bw-return-history');
    details.append(el('summary', 'Send-back history (' + returns.length + ')'));
    const list = el('ol');
    for (const item of returns) {
      const li = el('li');
      li.append(el('strong', day(item.returnedAt) + ' · ' + item.returnedByName + ' sent it back to ' + who[item.to]),
        el('span', item.reason), el('small', item.resolvedAt ? 'Handled ' + day(item.resolvedAt) : 'Open'));
      list.append(li);
    }
    details.append(list);
    return details;
  }

  /**
   * A secondary "send back" action that opens a short reason field next to the primary action.
   * options: { label, title, hint, confirmTitle, confirmMessage, send(reason) → Promise }.
   */
  function action({ label, title, hint, confirmTitle, confirmMessage, send }) {
    const toggle = el('button', label, 'cycle-button bw-return-toggle');
    toggle.type = 'button';
    toggle.dataset.confirmation = 'custom';
    const panel = el('div', null, 'bw-return-panel');
    panel.hidden = true;
    const id = 'bw-return-' + Math.random().toString(36).slice(2);
    const heading = el('p', title, 'bw-return-panel-title');
    const fieldLabel = el('label', 'What needs to change or be clarified?', 'bw-return-label');
    fieldLabel.htmlFor = id;
    const reason = el('textarea', null, 'bw-input bw-return-input');
    reason.id = id;
    reason.rows = 3;
    reason.maxLength = 1000;
    reason.setAttribute('aria-required', 'true'); // checked on send; not `required`, so the form shows no generic required-fields note
    const hintText = el('p', hint, 'bw-return-hint');
    const error = el('p', '', 'cycle-form-error');
    error.setAttribute('role', 'alert');
    const sendButton = el('button', label, 'cycle-button is-primary');
    sendButton.type = 'button';
    sendButton.dataset.confirmation = 'custom';
    const cancel = el('button', 'Cancel', 'cycle-button');
    cancel.type = 'button';
    const actions = el('div', null, 'bw-return-panel-actions');
    actions.append(cancel, sendButton);
    panel.append(heading, fieldLabel, reason, hintText, error, actions);

    toggle.addEventListener('click', () => {
      panel.hidden = !panel.hidden;
      toggle.setAttribute('aria-expanded', String(!panel.hidden));
      if (!panel.hidden) reason.focus();
    });
    toggle.setAttribute('aria-expanded', 'false');
    toggle.setAttribute('aria-controls', panel.id = id + '-panel');
    cancel.addEventListener('click', () => { panel.hidden = true; toggle.setAttribute('aria-expanded', 'false'); toggle.focus(); });
    sendButton.addEventListener('click', async () => {
      if (sendButton.disabled) return;
      const text = reason.value.trim();
      if (!text) { error.textContent = 'Explain what needs to change before sending it back.'; reason.focus(); return; }
      if (!await window.BridgewayUX.confirmAction({ title: confirmTitle, message: confirmMessage, action: label })) return;
      sendButton.disabled = cancel.disabled = toggle.disabled = reason.readOnly = true;
      error.textContent = '';
      try {
        await send(text);
      } catch (failure) {
        error.textContent = failure.message;
      } finally {
        sendButton.disabled = cancel.disabled = toggle.disabled = reason.readOnly = false;
      }
    });
    return { toggle, panel };
  }

  window.BridgewayReturns = { note, waiting, history, action };
})();
