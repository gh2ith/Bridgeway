/* Shared account security block. Passwords are changed on the server page, never in this script. */
(() => {
  'use strict';
  window.BridgewayAccountSecurity = (section) => {
    const prefix = 'security-' + (document.body.dataset.portalRole || 'account');
    section.classList.add('account-security');
    section.replaceChildren();

    const heading = document.createElement('header');
    heading.className = 'account-security-heading';
    const title = document.createElement('h2');
    title.id = prefix + '-title';
    title.textContent = 'Account security';
    const intro = document.createElement('p');
    intro.textContent = 'Your sign-in password.';
    heading.append(title, intro);
    section.setAttribute('aria-labelledby', title.id);

    const body = document.createElement('div');
    body.className = 'pf-body';
    const note = document.createElement('p');
    note.id = prefix + '-note';
    note.className = 'account-security-note';
    note.textContent = 'You confirm your current password first, then choose a new one. The next page shows the length rules.';

    const change = document.createElement('a');
    change.href = '/Account/ChangePassword';
    change.className = 'cycle-button is-primary';
    change.setAttribute('aria-describedby', note.id);
    change.textContent = 'Change password';

    body.append(note, change);
    section.append(heading, body);
    return section;
  };
})();
