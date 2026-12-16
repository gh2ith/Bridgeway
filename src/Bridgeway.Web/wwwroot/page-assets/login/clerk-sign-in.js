(() => {
  'use strict';

  const $ = id => document.getElementById('bridgeway-auth-' + id);
  const form = $('form');
  const fields = [...form.querySelectorAll('[data-auth-field]')];
  const actions = [...form.querySelectorAll('[data-auth-action]')];
  const title = $('title');
  const description = $('description');
  const error = $('error');
  const status = $('status');
  const submit = $('submit');
  const password = $('password');
  const showPassword = $('show');
  const signOut = $('sign-out');
  const account = $('account');
  const codeInput = $('code');
  const panel = $('mail').parentElement;
  const cells = [...panel.querySelectorAll('.lb-code-cells i')];
  const dots = panel.querySelectorAll('.lb-mail-dots circle');
  const inbox = $('inbox');
  const resend = form.querySelector('[data-auth-action="resend"]');
  const altGroup = form.querySelector('[data-auth-group="email"]');
  const actionRow = form.querySelector('.lb-clerk-actions');
  const signInPath = '/Account/Login';
  const emailCode = 'email_code';
  const resetCode = 'reset_password_email_code';
  const query = new URLSearchParams(location.search);
  // An administrator created this account and Clerk emailed an invitation: the link carries a one-time ticket.
  const ticket = query.get('__clerk_ticket');
  const openedFromLink = !ticket && query.get('recovery') === 'link';
  const passwordLabel = form.querySelector('label[for="bridgeway-auth-password"]');
  let passwordJustChanged = query.get('password') === 'updated';

  // [heading, intro, submit label, visible fields, visible actions]
  const steps = {
    identify: ['Sign in to Bridgeway', 'Use the account provided by your administrator.', 'Continue', ['email'], ['email']],
    invite: ['Set up your Bridgeway access', 'Your administrator created your account. Choose a password to finish.', 'Create password and sign in', ['password'], []],
    credentials: ['Enter your password', '', 'Sign in', ['password'], ['change', 'recover']],
    email: ['Sign in with an email code', 'Enter the email address on your Bridgeway account.', 'Send code', ['email'], ['back']],
    recover: ['Reset your password', 'Enter your sign-in email. We’ll send you a one-time code.', 'Send reset code', ['email'], ['back']],
    newPassword: ['Choose a new password', '', 'Reset password', ['password'], ['back']],
    verify: ['You have a code', '', 'Verify and sign in', ['code'], ['back', 'resend']]
  };

  let clerk;
  let attempt;
  let step = 'identify';
  let delivery;
  let busy = false;
  let nextResend = 0;
  let resendTimer;
  let loadFailed = false;

  function setError(message, focus = true) {
    error.textContent = message;
    error.hidden = !message;
    if (message && focus) error.focus();
  }

  // The email step works before Clerk finishes loading, so the page is usable at once.
  // Only steps that talk to Clerk wait for it.
  function syncControls() {
    const waiting = !clerk && step !== 'identify';
    for (const field of fields) field.querySelector('input').disabled = busy || field.hidden;
    for (const action of actions) {
      action.disabled = busy || action.hidden ||
        (action.dataset.authAction === 'resend' && Date.now() < nextResend);
    }
    showPassword.disabled = password.disabled;
    submit.disabled = busy || waiting;
    form.setAttribute('aria-busy', String(busy));
    if (!busy) {
      if (loadFailed) status.textContent = 'Sign-in couldn’t load. Reload this page to try again.';
      else if (waiting) status.textContent = 'Loading sign-in…';
      status.hidden = !(waiting || loadFailed);
    }
  }

  function describeWithEmail(before, after) {
    const account = document.createElement('strong');
    account.textContent = $('email').value.trim();
    description.replaceChildren(before, account, after);
  }

  // One real input sits over six drawn boxes, so paste, autofill and screen readers all work as usual.
  function paintCode() {
    const code = codeInput.value;
    panel.style.setProperty('--n', code.length);
    dots.forEach((dot, i) => dot.classList.toggle('is-on', i < code.length));
    cells.forEach((cell, i) => {
      cell.textContent = code[i] || '';
      cell.className = i < code.length ? 'is-on' : i === code.length ? 'is-next' : '';
    });
  }

  function setCode(value) {
    codeInput.value = value;
    paintCode();
  }

  // A shortcut to the person's inbox, when their address tells us which one it is.
  function showInbox() {
    const domain = $('email').value.trim().split('@')[1]?.toLowerCase() || '';
    const [name, url] =
      /^(gmail|googlemail)\.com$/.test(domain) ? ['Gmail', 'https://mail.google.com/mail/'] :
      /^(outlook|hotmail|live|msn)\./.test(domain) ? ['Outlook', 'https://outlook.live.com/mail/'] :
      /^(yahoo|ymail)\./.test(domain) ? ['Yahoo Mail', 'https://mail.yahoo.com/'] :
      /^(icloud|me|mac)\.com$/.test(domain) ? ['iCloud Mail', 'https://www.icloud.com/mail'] : [];
    inbox.hidden = !url || step !== 'verify';
    if (url) { inbox.href = url; inbox.textContent = 'Open ' + name; }
  }

  // The letter comes out stamped while the workspace opens.
  function celebrate() {
    panel.classList.add('is-done');
    title.textContent = 'You’re in';
    description.textContent = 'Opening your workspace…';
    status.hidden = true;
    return new Promise(done => setTimeout(done, matchMedia('(prefers-reduced-motion: reduce)').matches ? 0 : 1100));
  }

  // The account chip on the password step: the same initials the badge shows, and the email being used.
  function showAccount() {
    const email = $('email').value.trim();
    // Same rule as the badge (login.js), so the chip and the card always show the same letters.
    const words = email.split('@')[0].replace(/[._]/g, ' ').split(' ');
    $('account-email').textContent = email;
    $('account-initials').textContent = words.map(word => word[0] || '').join('').slice(0, 2).toUpperCase() || '?';
  }

  function render(next, focus = true) {
    step = next;
    const [heading, intro, label, visibleFields, visibleActions] = steps[step];
    const verifyingReset = step === 'verify' && delivery?.strategy === resetCode;
    title.textContent = verifyingReset ? 'Enter your reset code' : heading;
    if (step === 'verify') describeWithEmail('Enter the 6 digits we sent to ', '.');
    else if (step === 'identify' && passwordJustChanged) description.textContent = 'Your password was changed. Sign in with your new password.';
    else description.textContent = intro;
    submit.textContent = verifyingReset ? 'Verify code' : label;
    for (const field of fields) field.hidden = !visibleFields.includes(field.dataset.authField);
    for (const action of actions) action.hidden = !visibleActions.includes(action.dataset.authAction);
    altGroup.hidden = !visibleActions.includes('email');
    actionRow.hidden = !actions.some(action => actionRow.contains(action) && !action.hidden);
    description.hidden = !description.textContent;
    account.hidden = step !== 'credentials';
    const choosingPassword = step === 'invite' || step === 'newPassword';
    passwordLabel.textContent = choosingPassword ? 'New password' : 'Password';
    password.autocomplete = choosingPassword ? 'new-password' : 'current-password';
    if (step === 'credentials') showAccount();
    showInbox();
    if (step === 'identify' || step === 'credentials') {
      attempt = null;
      delivery = null;
      password.value = '';
      setPasswordVisible(false);
    }
    setCode('');
    panel.classList.remove('is-wrong', 'is-done');
    $('mail').toggleAttribute('hidden', step !== 'verify');
    setError('', false);
    labelResend();
    syncControls();
    if (focus) title.focus();
  }

  function startCooldown() {
    nextResend = Date.now() + 30000;
    clearInterval(resendTimer);
    resendTimer = setInterval(() => {
      labelResend();
      if (Date.now() < nextResend) return;
      clearInterval(resendTimer);
      syncControls();
    }, 1000);
    labelResend();
  }

  function labelResend() {
    const left = Math.ceil((nextResend - Date.now()) / 1000);
    resend.textContent = 'Resend code' + (left > 0 ? ' in ' + left + 's' : '');
  }

  function messageFor(failure) {
    const code = failure?.errors?.[0]?.code;
    if (step === 'invite') {
      if (code?.startsWith('form_password')) return failure.errors[0].longMessage || 'Choose a stronger password.';
      if (code === 'form_identifier_exists' || code === 'session_exists')
        return 'This invitation was already used. Sign in with your email and password instead.';
      if (failure?.message === 'missing_requirements')
        return 'Your account needs details this page can’t collect. Contact your administrator.';
      if (failure?.status === 429 || code === 'too_many_requests') return 'Too many attempts. Wait a moment and try again.';
      if (code && /ticket|invitation|expired|revoked/.test(code))
        return 'This invitation link is no longer valid. Ask your administrator to send a new invitation.';
      return 'We couldn’t finish setting up your access. Try again, or ask your administrator for a new invitation.';
    }
    if (failure?.status === 429 || code === 'too_many_requests')
      return 'Too many attempts. Wait a moment and try again.';
    if (step === 'newPassword' && code?.startsWith('form_password'))
      return failure.errors[0].longMessage || 'Choose a different password.';
    if (code === 'form_identifier_not_found' || code === 'form_password_incorrect') {
      if (step === 'credentials') return 'Check your email address and password.';
      if (step === 'recover') return 'We couldn’t send a reset code. Check your account email or contact your administrator.';
      return 'We couldn’t send a code. Check your account email or contact your administrator.';
    }
    if (wrongCode(failure))
      return 'That code is incorrect or expired. Try again or request a new code.';
    return failure?.message === 'unsupported'
      ? 'This account needs a different verification method. Contact your administrator.'
      : 'We couldn’t complete that step. Try again.';
  }

  const wrongCode = failure => ['form_code_incorrect', 'verification_expired', 'form_code_expired'].includes(failure?.errors?.[0]?.code);


  async function run(text, operation) {
    if (!clerk || busy) return;
    busy = true;
    setError('', false);
    status.textContent = text;
    status.hidden = false;
    syncControls();
    try { await operation(); }
    catch (failure) {
      setError(messageFor(failure), step !== 'verify');
      if (step === 'verify' && wrongCode(failure)) {
        setCode('');
        panel.classList.add('is-wrong');
      }
    }
    finally {
      busy = false;
      syncControls();
      if (step === 'verify') codeInput.focus();   // ready to type the code, or to try again
    }
  }

  async function requestCode() {
    const { strategy, addressId, second } = delivery;
    if (strategy === resetCode) attempt = await clerk.client.signIn.create({ strategy, identifier: $('email').value.trim() });
    else if (second) attempt = await attempt.prepareSecondFactor({ strategy, emailAddressId: addressId });
    else attempt = await attempt.prepareFirstFactor({ strategy, emailAddressId: addressId });
    startCooldown();
  }


  async function finish() {
    if (attempt.status === 'complete' && attempt.createdSessionId) {
      await Promise.all([clerk.setActive({ session: attempt.createdSessionId }), step === 'verify' && celebrate()]);
      location.replace(signInPath);
      return;
    }
    if (attempt.status === 'needs_client_trust' || attempt.status === 'needs_second_factor') {
      const factor = attempt.supportedSecondFactors?.find(item => item.strategy === emailCode);
      if (!factor) throw new Error('unsupported');
      delivery = { strategy: emailCode, addressId: factor.emailAddressId, second: true };
      await requestCode();
      password.value = '';
      render('verify');
      return;
    }
    throw new Error('unsupported');
  }

  function setPasswordVisible(visible) {
    password.type = visible ? 'text' : 'password';
    showPassword.setAttribute('aria-label', visible ? 'Hide password' : 'Show password');
    showPassword.setAttribute('aria-pressed', String(visible));
    showPassword.firstElementChild.className = visible ? 'bi bi-eye-slash' : 'bi bi-eye';
  }

  showPassword.addEventListener('click', () => setPasswordVisible(password.type === 'password'));

  form.addEventListener('submit', event => {
    event.preventDefault();
    const identifier = $('email').value.trim();
    const code = codeInput.value;
    if (step === 'identify') {
      passwordJustChanged = false;
      render('credentials', false);
      password.focus();
      return;
    }
    run(step === 'verify' ? 'Checking your code…' : 'Working…', async () => {
      if (step === 'credentials') {
        attempt = await clerk.client.signIn.create({ identifier, password: password.value });
        await finish();
      } else if (step === 'invite') {
        // The ticket proves the invited email, so Clerk creates the user and signs them in. Bridgeway links the
        // new sign-in to the account on the server when it first sees the session.
        attempt = await clerk.client.signUp.create({ strategy: 'ticket', ticket, password: password.value });
        if (attempt.status !== 'complete' || !attempt.createdSessionId)
          throw new Error(attempt.status === 'missing_requirements' ? 'missing_requirements' : 'unsupported');
        password.value = '';
        await clerk.setActive({ session: attempt.createdSessionId });
        location.replace(signInPath);
      } else if (step === 'recover') {
        delivery = { strategy: resetCode };
        await requestCode();
        password.value = '';
        render('verify');
      } else if (step === 'newPassword') {
        attempt = await attempt.resetPassword({ password: password.value, signOutOfOtherSessions: true });
        password.value = '';
        await finish();
      } else if (step === 'email') {
        attempt = await clerk.client.signIn.create({ identifier });
        const factor = attempt.supportedFirstFactors?.find(item => item.strategy === emailCode);
        if (!factor) throw new Error('unsupported');
        delivery = { strategy: emailCode, addressId: factor.emailAddressId };
        await requestCode();
        password.value = '';
        render('verify');
      } else if (step === 'verify') {
        const params = { strategy: delivery.strategy, code };
        attempt = delivery.second ? await attempt.attemptSecondFactor(params) : await attempt.attemptFirstFactor(params);
        if (delivery.strategy === resetCode && attempt.status === 'needs_new_password') {
          render('newPassword');
        } else {
          await finish();
        }
      }
    });
  });

  // The sixth digit checks the code. Spaces and dashes in a pasted code are dropped.
  codeInput.addEventListener('input', () => {
    setCode(codeInput.value.replace(/\D/g, '').slice(0, 6));
    panel.classList.remove('is-wrong');
    setError('', false);
    if (codeInput.value.length === 6) form.requestSubmit();
  });
  codeInput.addEventListener('paste', event => {
    event.preventDefault();
    codeInput.value = event.clipboardData.getData('text');
    codeInput.dispatchEvent(new Event('input'));
  });
  // Typing always continues after the last digit.
  codeInput.addEventListener('click', () => codeInput.setSelectionRange(6, 6));

  for (const action of actions) {
    action.addEventListener('click', () => {
      const next = action.dataset.authAction;
      if (next === 'resend') {
        run('Requesting a new code…', async () => {
          await requestCode();
          setCode('');
          describeWithEmail('We sent a new code to ', '. Use the most recent email.');
        });
      } else render(next === 'back' || next === 'change' ? 'identify' : next);
    });
  }

  signOut.addEventListener('click', async () => {
    signOut.disabled = true;
    // With an invitation link open, come back to the same link so the invitee can finish setting up at once.
    try { await window.BridgewayClerk.signOut(ticket ? location.pathname + location.search : undefined); }
    catch {
      description.textContent = 'Could not sign out. Try again.';
      signOut.disabled = false;
    }
  });

  window.BridgewayClerk.ready.then(async client => {
    if (ticket && client.isSignedIn) {
      form.hidden = true;
      title.textContent = 'Another account is signed in';
      description.textContent = 'This invitation is for a new account. Sign out of the current one to continue.';
      description.hidden = false;
      status.hidden = true;
      signOut.hidden = false;
      return;
    }
    if (ticket) {
      clerk = client;
      syncControls();
      password.focus();
      return;
    }
    if (client.isSignedIn) {
      const response = await fetch(signInPath + '?handler=Session', { cache: 'no-store' });
      if (response.ok) {
        location.replace(signInPath);
        return;
      }
      form.hidden = true;
      title.textContent = 'Bridgeway access unavailable';
      description.textContent = 'Contact your administrator or sign in with another account.';
      signOut.hidden = false;
    } else {
      clerk = client;
      syncControls();
    }
  }).catch(() => {
    loadFailed = true;
    syncControls();
  });

  render(ticket ? 'invite' : openedFromLink ? 'recover' : 'identify', false);
  if (openedFromLink) {
    history.replaceState(null, '', signInPath);
    setError('Request a new password reset code below.', false);
  }
})();
