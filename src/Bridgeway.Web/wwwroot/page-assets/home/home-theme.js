/* Homepage theme: light by default, dark if the visitor chose it before.
 * Runs in <head> right after theme-init.js so the page never flashes the wrong theme. */
try {
  if (localStorage.getItem('bridgeway-home-theme') === 'dark') {
    document.documentElement.setAttribute('data-theme', 'dark');
    document.querySelector('meta[name="theme-color"]').content = '#0b1328';
  }
} catch (e) { /* storage blocked: stay light */ }
