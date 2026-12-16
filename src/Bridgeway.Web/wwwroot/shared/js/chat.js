/* Bridgeway Help chat. Layout follows common messenger patterns (welcome screen with suggested questions,
   grouped bubbles with an assistant avatar, typing indicator, inline retry). Replies are inserted as text only. */
(() => {
  const dialog = document.getElementById('bw-chat');
  const launcher = document.getElementById('bw-chat-launch');
  if (!dialog || !launcher) return;
  const form = dialog.querySelector('form');
  const input = form.elements.question;
  const send = form.querySelector('button[type="submit"]');
  const log = dialog.querySelector('[role="log"]');
  const welcome = dialog.querySelector('.bw-chat-welcome');
  const sr = dialog.querySelector('.bw-chat-sr');
  const reset = dialog.querySelector('.bw-chat-reset');
  const counter = dialog.querySelector('.bw-chat-count');
  const avatar = dialog.querySelector('.bw-chat-avatar svg');
  const LIMIT = 1500;
  const history = [];
  let busy = false;

  const time = () => new Date().toLocaleTimeString([], { hour: 'numeric', minute: '2-digit' });
  const el = (tag, className, text) => {
    const node = document.createElement(tag);
    if (className) node.className = className;
    if (text !== undefined) node.textContent = text;
    return node;
  };
  const scrollDown = () => { log.scrollTop = log.scrollHeight; };

  function open() { dialog.showModal(); launcher.setAttribute('aria-expanded', 'true'); input.focus(); }
  launcher.addEventListener('click', open);
  dialog.querySelector('.bw-chat-close').addEventListener('click', () => dialog.close());
  dialog.addEventListener('close', () => { launcher.setAttribute('aria-expanded', 'false'); launcher.focus(); });
  dialog.addEventListener('click', event => { if (event.target === dialog) dialog.close(); });

  // One message row. The assistant avatar shows only on the first bubble of a run.
  function addMessage(role, content) {
    const last = log.lastElementChild;
    const row = el('div', 'bw-chat-msg');
    row.dataset.role = role;
    if (role === 'assistant') {
      const badge = el('span', 'bw-chat-msg-avatar');
      badge.setAttribute('aria-hidden', 'true');
      if (last?.dataset.role === 'assistant') badge.classList.add('is-hidden');
      else badge.append(avatar.cloneNode(true));
      row.append(badge);
    }
    const body = el('div', 'bw-chat-msg-body');
    const bubble = el('p', 'bw-chat-bubble');
    bubble.dir = 'auto';
    bubble.append(el('span', 'bw-chat-sr', role === 'user' ? 'You: ' : 'Bridgeway Help: '), document.createTextNode(content));
    const meta = el('div', 'bw-chat-meta');
    meta.append(el('time', '', time()));
    body.append(bubble, meta);
    row.append(body);
    log.append(row);
    scrollDown();
    return row;
  }

  function addCopy(row, content) {
    const button = el('button', 'bw-chat-copy', 'Copy');
    button.type = 'button';
    button.addEventListener('click', async () => {
      try { await navigator.clipboard.writeText(content); button.textContent = 'Copied'; }
      catch { button.textContent = 'Copy failed'; }
      setTimeout(() => { button.textContent = 'Copy'; }, 1600);
    });
    row.querySelector('.bw-chat-meta').append(button);
  }

  function showTyping() {
    const row = addMessage('assistant', '');
    row.classList.add('is-typing');
    row.querySelector('.bw-chat-bubble').replaceChildren(el('span', 'bw-chat-dots'));
    row.querySelector('.bw-chat-bubble').setAttribute('aria-hidden', 'true');
    row.querySelector('.bw-chat-meta').remove();
    sr.textContent = 'Bridgeway Help is replying…';
    return row;
  }

  function showError(message, retry) {
    const row = el('div', 'bw-chat-error');
    row.setAttribute('role', 'alert');
    row.append(el('span', '', message));
    const button = el('button', '', 'Retry');
    button.type = 'button';
    button.addEventListener('click', () => { row.remove(); retry(); });
    row.append(button);
    log.append(row);
    scrollDown();
  }

  function sync() {
    input.style.height = 'auto';
    input.style.height = Math.min(input.scrollHeight, 132) + 'px';
    input.style.overflowY = input.scrollHeight > 132 ? 'auto' : 'hidden';
    const length = input.value.length;
    send.disabled = busy || !input.value.trim();
    counter.hidden = length < LIMIT - 300;
    counter.textContent = `${length} / ${LIMIT}`;
  }
  input.addEventListener('input', sync);
  input.addEventListener('keydown', event => {
    if (event.key === 'Enter' && !event.shiftKey && !event.isComposing) {
      event.preventDefault();
      form.requestSubmit();
    }
  });

  welcome?.addEventListener('click', event => {
    const button = event.target.closest('[data-ask]');
    if (!button || busy) return;
    ask(button.dataset.ask);
  });

  reset.addEventListener('click', () => {
    if (busy) return;
    history.length = 0;
    log.replaceChildren(welcome);
    welcome.hidden = false;
    reset.hidden = true;
    sr.textContent = 'New chat started.';
    input.focus();
  });

  form.addEventListener('submit', event => {
    event.preventDefault();
    const content = input.value.trim();
    if (!content || busy) return;
    input.value = '';
    sync();
    ask(content);
  });

  // Sends one question. On failure the question stays in the conversation with a Retry that resends it unchanged.
  async function ask(content, existing) {
    busy = true;
    sync();
    if (welcome) welcome.hidden = true;
    reset.hidden = false;
    const question = { role: 'user', content };
    const sent = existing || addMessage('user', content);
    sent.classList.remove('is-failed');
    const typing = showTyping();
    try {
      const response = await fetch('/api/chat', {
        method: 'POST',
        headers: {
          'Content-Type': 'application/json',
          RequestVerificationToken: document.querySelector('meta[name="request-verification-token"]').content
        },
        body: JSON.stringify([...history, question])
      });
      const result = await response.json().catch(() => null);
      if (response.status === 429) throw new Error('Too many questions. Try again in a minute.');
      if (!response.ok || !result?.reply) throw new Error(result?.message || 'Chat is unavailable right now.');
      typing.remove();
      addCopy(addMessage('assistant', result.reply), result.reply);
      history.push(question, { role: 'assistant', content: result.reply.slice(0, LIMIT) });
      if (history.length > 6) history.splice(0, 2);
      sr.textContent = '';
    } catch (error) {
      typing.remove();
      sent.classList.add('is-failed');
      const message = error instanceof TypeError ? 'Could not connect.' : error.message;
      sr.textContent = message;
      showError(message, () => ask(content, sent));
    } finally {
      busy = false;
      sync();
      if (dialog.open && (document.activeElement === document.body || !dialog.contains(document.activeElement))) input.focus();
    }
  }

  sync();
})();
