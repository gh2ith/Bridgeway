document.addEventListener('DOMContentLoaded', () => {
  const api = window.BridgewayApi;
  const user = api.user();
  const find = id => document.getElementById(id);
  // The sidebar items come from the shared per-role list in role-navigation.js.
  const workspaces = {
    Student: ['Student', '/Student/Dashboard', '/Student/Profile'],
    Supervisor: ['Academic supervisor', '/Supervisor/Dashboard', '/Account/Settings'],
    CompanyAdmin: ['Company administrator', '/Company/Dashboard', '/Company/Profile'],
    CollegeAdmin: ['College administrator', '/College/Dashboard', '/Account/Settings'],
    PlatformAdmin: ['Platform administrator', '/Platform/Dashboard', '/Account/Settings']
  };
  const [role, dashboard, profilePage] = workspaces[user.role];
  const links = window.BridgewayRoleNavigation.items(user.role);
  const sidebar = document.querySelector('.bw-masar-sidebar');
  const nav = sidebar.querySelector('.bw-masar-nav');
  const name = user.name;
  find('settingsName').textContent = find('portalAccountName').textContent = name;
  find('settingsRole').textContent = find('portalRoleLabel').textContent = role;
  find('settingsInitials').textContent = find('portalInitials').textContent = name.trim().split(/\s+/).slice(0, 2).map(word => word[0]).join('').toUpperCase();
  find('settingsDashboardLink').href = dashboard;
  sidebar.setAttribute('aria-label', role + ' navigation');
  sidebar.querySelector('.portal-role-label').textContent = role;
  sidebar.querySelector('.bw-masar-bottom a[href="/Student/Profile"]').href = profilePage;
  nav.replaceChildren(...links.map(({ label, icon, section, href }) => {
    const link = document.createElement('a');
    const caption = document.createElement('span');
    link.className = 'bw-masar-item';
    link.href = href;
    if (section) link.dataset.tab = section;
    caption.textContent = label;
    link.append(window.BridgewayRoleNavigation.icon(icon), caption);
    return link;
  }));
  window.BridgewayPortalNavigation(sidebar, find('bwSidebarToggle'), find('portalMain'));

  const account = find('portalAccountToggle');
  const menu = find('portalAccountDropdown');
  function setAccount(open) {
    menu.hidden = !open;
    account.setAttribute('aria-expanded', String(open));
  }
  account.addEventListener('click', () => setAccount(menu.hidden));
  account.addEventListener('keydown', event => {
    if (event.key !== 'ArrowDown') return;
    event.preventDefault();
    setAccount(true);
    menu.querySelector('a').focus();
  });
  for (const type of ['click', 'focusin']) {
    document.addEventListener(type, event => {
      if (!account.parentElement.contains(event.target)) setAccount(false);
    });
  }
  document.addEventListener('keydown', event => {
    if (event.key !== 'Escape' || menu.hidden) return;
    setAccount(false);
    account.focus();
  });

  const endpoint = '/api/preferences';
  const form = find('settingsPreferencesForm');
  const fields = [...form.querySelectorAll('[data-preference]')];
  const status = find('settingsPreferenceStatus');
  const retry = find('retrySettingsPreferences');
  const themeToggle = find('bwThemeToggle');
  const save = form.querySelector('[type="submit"]');
  const defaults = Object.fromEntries(fields.map(field => [field.dataset.preference, field.defaultChecked]));
  let saved;
  let busy = false;
  let theme = 'light';

  function setTheme(value) {
    theme = value;
    document.documentElement.dataset.theme = theme;
    const dark = theme === 'dark';
    find('bwThemeIcon').className = dark ? 'bi bi-sun' : 'bi bi-moon-stars';
    find('bwThemeText').textContent = dark ? 'Light mode' : 'Dark mode';
    themeToggle.setAttribute('aria-label', dark ? 'Switch to light mode' : 'Switch to dark mode');
  }

  function render(preferences) {
    saved = {...defaults, theme: 'light', ...preferences};
    fields.forEach(field => {
      const key = field.dataset.preference;
      if (typeof saved[key] !== 'boolean') saved[key] = defaults[key];
      field.checked = saved[key];
    });
    saved.theme = saved.theme === 'dark' ? 'dark' : 'light';
    setTheme(saved.theme);
  }

  function draft() {
    return {...Object.fromEntries(fields.map(field => [field.dataset.preference, field.checked])), theme};
  }

  function changes() {
    return Object.fromEntries(Object.entries(draft()).filter(([key, value]) => saved[key] !== value));
  }

  function controls() {
    fields.forEach(field => field.disabled = busy || !saved);
    themeToggle.disabled = busy || !saved;
    save.disabled = busy || !saved || Object.keys(changes()).length === 0;
    retry.disabled = busy;
    retry.hidden = !!saved || busy;
  }

  async function run(action) {
    busy = true;
    controls();
    try {
      await action();
      return true;
    } catch (error) {
      status.textContent = error.message;
      return false;
    } finally {
      busy = false;
      controls();
    }
  }

  async function load() {
    if (busy) return;
    status.textContent = 'Loading preferences…';
    const loaded = await run(async () => {
      render(await api.get(endpoint));
      status.textContent = '';
    });
    if (loaded) window.BridgewayUX?.remember(form);
  }
  retry.addEventListener('click', load);
  themeToggle.addEventListener('click', () => {
    setTheme(theme === 'dark' ? 'light' : 'dark');
    if (theme === saved.theme) {
      controls();
      status.textContent = '';
      return;
    }
    status.textContent = 'Saving theme…';
    run(async () => {
      const preferences = await api.put(endpoint, {theme});
      saved.theme = preferences.theme;
      setTheme(saved.theme);
      status.textContent = 'Theme saved.';
    });
  });
  form.addEventListener('change', () => {
    status.textContent = '';
    controls();
  });
  form.addEventListener('submit', async event => {
    event.preventDefault();
    if (save.disabled) return;
    const values = changes();
    status.textContent = 'Saving preferences…';
    const updated = await run(async () => {
      render(await api.put(endpoint, values));
      status.textContent = 'Preferences saved.';
    });
    if (updated) window.BridgewayUX?.remember(form);
  });
  load();
});
