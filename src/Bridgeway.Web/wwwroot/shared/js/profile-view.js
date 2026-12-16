/* Profile pages: editable sections open as a read view with an Edit button.
   Saving is unchanged: every section still belongs to the page's one form and one save bar.
   The page scripts keep filling the inputs; this file only reads them. */
(() => {
  'use strict';
  const el = (tag, className, text) => {
    const node = document.createElement(tag);
    if (className) node.className = className;
    if (text != null) node.textContent = text;
    return node;
  };
  const icon = name => {
    const node = el('i', 'bi ' + name);
    node.setAttribute('aria-hidden', 'true');
    return node;
  };
  // The label's own words, without the "Read-only" note or the required star.
  const labelText = label => [...label.childNodes]
    .filter(node => node.nodeType === Node.TEXT_NODE)
    .map(node => node.textContent).join(' ').replace(/\*/g, '').replace(/\s+/g, ' ').trim();

  function addIcons(root) {
    root.querySelectorAll('.pf-section[data-pf-icon] > header').forEach(header => {
      if (header.querySelector('.pf-ic')) return;
      const box = el('span', 'pf-ic');
      box.setAttribute('aria-hidden', 'true');
      box.append(icon(header.parentElement.dataset.pfIcon));
      header.prepend(box);
    });
  }

  function editable(section) {
    const header = section.querySelector(':scope > header');
    const body = section.querySelector(':scope > .pf-body');
    const title = header.querySelector('h2');
    const view = el('dl', 'pf-view');
    const button = el('button', 'pf-edit');
    button.type = 'button';
    body.id ||= section.id ? section.id + 'Fields' : 'pf-fields-' + Math.random().toString(36).slice(2);
    button.setAttribute('aria-controls', body.id);
    header.append(button);
    body.before(view);
    const groups = [...body.querySelectorAll('.bw-form-group')]
      .map(group => ({group, label: group.querySelector('label'), control: group.querySelector('input, textarea')}))
      .filter(item => item.label && item.control);
    let signature = '';

    function setEditing(on, focus) {
      section.classList.toggle('pf-editing', on);
      section.classList.toggle('pf-viewing', !on);
      button.replaceChildren(icon(on ? 'bi-check2' : 'bi-pencil'), document.createTextNode(on ? 'Done' : 'Edit'));
      button.setAttribute('aria-label', (on ? 'Done editing ' : 'Edit ') + title.textContent.toLowerCase());
      button.setAttribute('aria-expanded', String(on));
      if (on && focus) body.querySelector('input:not([readonly]):not(:disabled), textarea:not([readonly]):not(:disabled)')?.focus();
      if (!on && focus) button.focus();
    }

    function refresh() {
      const next = groups.map(({control}) => control.value).join('\u0000');
      // Assign only on change: rewriting an attribute would wake the observer again.
      const locked = groups.every(({control}) => control.disabled || control.readOnly);
      if (button.disabled !== locked) button.disabled = locked;
      if (next === signature) return;
      signature = next;
      view.replaceChildren(...groups.map(({group, label, control}) => {
        const row = el('div', group.classList.contains('pf-wide') ? 'pf-wide' : '');
        const term = el('dt', '', labelText(label));
        if (control.readOnly) {
          term.append(icon('bi-lock'));
          term.append(el('span', 'sr-only', '(read-only)'));
        }
        const detail = el('dd', control.tagName === 'TEXTAREA' && control.dataset.pfView !== 'tags' ? 'pf-long' : '');
        const value = control.value.trim();
        if (!value) detail.append(el('span', 'pf-empty', 'Not added yet'));
        else if (control.dataset.pfView === 'tags') {
          const list = el('ul', 'pf-tags');
          value.split(/\r?\n/).map(item => item.trim()).filter(Boolean).forEach(item => list.append(el('li', '', item)));
          detail.append(list);
        } else detail.textContent = value;
        row.append(term, detail);
        return row;
      }));
    }

    button.addEventListener('click', () => setEditing(!section.classList.contains('pf-editing'), true));
    setEditing(false, false);
    refresh();
    return {section, refresh, open: focus => setEditing(true, focus), editing: () => section.classList.contains('pf-editing')};
  }

  function progress(root, box, sections) {
    const items = [...box.querySelectorAll('[data-pf-check]')].map(item => ({
      label: item.textContent.trim(),
      add: item.dataset.pfAdd || 'Add ' + item.textContent.trim().toLowerCase(),
      target: root.querySelector(item.dataset.pfCheck),
      visible: item.hasAttribute('data-pf-check-visible')
    })).filter(item => item.target);
    const heading = el('h3');
    const meter = el('div', 'pf-meter');
    const fill = el('span');
    meter.append(fill);
    meter.setAttribute('role', 'presentation');
    const list = el('ul', 'pf-checks');
    box.replaceChildren(heading, meter, list);
    let ready = false;
    let signature = '';
    const done = item => item.visible ? !item.target.hidden : item.target.value.trim() !== '';

    function go(item) {
      const section = item.target.closest('.pf-section');
      const view = sections.find(entry => entry.section === section);
      if (view) view.open(false);
      section?.scrollIntoView({block: 'center', behavior: matchMedia('(prefers-reduced-motion: reduce)').matches ? 'auto' : 'smooth'});
      const focusable = item.visible ? section?.querySelector('input[type="file"]') : item.target;
      focusable?.focus({preventScroll: true});
    }

    return () => {
      // Wait for the page script to load the record before counting anything.
      ready ||= items.some(item => !item.visible && !item.target.disabled);
      if (box.hidden === ready) box.hidden = !ready;
      if (!ready) return;
      const states = items.map(done);
      const next = states.join();
      if (next === signature) return;
      signature = next;
      const count = states.filter(Boolean).length;
      heading.textContent = `Profile ${count} of ${items.length} done`;
      fill.style.width = (count / items.length * 100) + '%';
      list.replaceChildren(...items.map((item, index) => {
        const row = el('li', states[index] ? 'is-done' : '');
        row.append(icon(states[index] ? 'bi-check-circle-fill' : 'bi-circle'));
        if (states[index]) row.append(document.createTextNode(item.label));
        else {
          const action = el('button', '', item.add);
          action.type = 'button';
          action.addEventListener('click', () => go(item));
          row.append(action);
        }
        return row;
      }));
    };
  }

  function mount(root) {
    if (!root || root.dataset.pfView) return;
    root.dataset.pfView = 'ready';
    addIcons(root);
    const sections = [...root.querySelectorAll('.pf-section[data-pf-edit]')].map(editable);
    const progressBox = root.querySelector('[data-pf-progress]');
    const updateProgress = progressBox ? progress(root, progressBox, sections) : () => {};
    const forms = [...root.querySelectorAll('.pf-form')].filter(form => form.querySelector('.pf-section[data-pf-edit]'));

    // Show the save bar only when there is something to save, retry or report.
    function quiet(form) {
      const editing = sections.some(view => view.editing() && form.contains(view.section));
      const draft = form.querySelector('.bw-ux-draft:not([hidden])');
      const retry = [...form.querySelectorAll('.pf-bar-status button')].some(button => !button.hidden);
      const message = form.querySelector('.pf-bar-status [role="status"]:not(.bw-ux-draft)')?.textContent.trim() || '';
      const settled = message === '' || /^Loading|saved\.$/i.test(message);
      form.classList.toggle('pf-quiet', !editing && !draft && !retry && settled);
    }

    function refresh() {
      sections.forEach(view => view.refresh());
      forms.forEach(quiet);
      updateProgress();
    }

    forms.forEach(form => {
      // Open any section holding an invalid field before the browser checks the form,
      // so the browser can focus that field and show its message.
      const openInvalid = () => sections.forEach(view => {
        if (form.contains(view.section) && view.section.querySelector(':invalid')) view.open(false);
      });
      form.addEventListener('click', event => {
        if (event.target.closest('[type="submit"]')) openInvalid();
      }, true);
      form.addEventListener('keydown', event => {
        if (event.key === 'Enter' && event.target.matches('input')) openInvalid();
      }, true);
      form.addEventListener('invalid', event => {
        sections.find(view => view.section.contains(event.target))?.open(false);
      }, true);
    });
    root.addEventListener('click', event => {
      if (event.target.closest('.pf-edit')) queueMicrotask(refresh);
    });
    root.addEventListener('input', refresh);
    root.addEventListener('change', () => queueMicrotask(refresh));
    // The page scripts set values, enable fields and write status text without events.
    let queued = false;
    new MutationObserver(() => {
      if (queued) return;
      queued = true;
      requestAnimationFrame(() => { queued = false; refresh(); });
    }).observe(root, {subtree: true, childList: true, characterData: true, attributes: true, attributeFilter: ['disabled', 'hidden']});
    refresh();
  }

  window.BridgewayProfileView = root => root?.querySelectorAll?.('.pf').forEach(mount);
  document.addEventListener('DOMContentLoaded', () => setTimeout(() => window.BridgewayProfileView(document)));
})();
