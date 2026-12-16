/* Sign-out for signed-in pages. The server ends the session with a POST that carries the antiforgery
   token, so a link on another site cannot sign someone out. Browser-stored workspace records are kept. */
(() => {
  'use strict';
  const token = () => document.querySelector('meta[name="request-verification-token"]')?.content || '';

  function signOut() {
    if (window.BridgewayClerk) {
      window.BridgewayClerk.signOut().catch(() => window.alert('Could not sign out. Try again.'));
      return;
    }
    // The form is built only when needed, so page scripts that select forms never see it.
    const form = document.createElement('form');
    form.method = 'post';
    form.action = '/Account/Logout';
    form.hidden = true;
    const field = document.createElement('input');
    field.type = 'hidden';
    field.name = '__RequestVerificationToken';
    field.value = token();
    form.append(field);
    document.body.append(form);
    form.submit();
  }

  window.BridgewaySession = { signOut };

  // One listener covers every sign-out link, including links that page scripts add later.
  document.addEventListener('click', event => {
    if (event.defaultPrevented || event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return;
    // Portal pages carry a role. The home page does not, so its "Sign In" links keep working as links.
    if (!document.body.dataset.portalRole) return;
    const link = event.target instanceof Element ? event.target.closest('a[data-sign-out], a[href="/Account/Login"]') : null;
    if (!link) return;
    event.preventDefault();
    signOut();
  });
})();
