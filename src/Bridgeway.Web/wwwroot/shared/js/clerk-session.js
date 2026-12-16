(() => {
  'use strict';

  const ready = (async () => {
    if (!window.Clerk) throw new Error('Clerk is unavailable.');
    await window.Clerk.load({ ui: { ClerkUI: window.__internal_ClerkUICtor } });
    return window.Clerk;
  })();

  // Protected pages use the same session initializer for sign-out.
  ready.catch(() => {});
  window.BridgewayClerk = {
    ready,
    // redirectUrl is only ever a same-site page path chosen by our own scripts.
    async signOut(redirectUrl = '/Account/Login') {
      const clerk = await ready;
      await clerk.signOut({ redirectUrl });
    }
  };
})();
