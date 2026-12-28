document.querySelector('[data-retry]')?.addEventListener('click', () => location.reload());
if ('serviceWorker' in navigator && window.isSecureContext) {
  navigator.serviceWorker.register('/bridgeway-sw.js').catch(() => {
    // The site still works online if the browser disables service workers.
  });
}
