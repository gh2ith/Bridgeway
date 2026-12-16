document.addEventListener('DOMContentLoaded', () => {
  const form = document.getElementById('companyProfileForm');
  if (!form) return;
  const api = window.BridgewayApi;
  const endpoint = '/api/company/profile';
  const find = id => document.getElementById(id);
  const fields = {
    name: find('companyNameInput'),
    city: find('companyLocationInput'),
    address: find('companyAddressInput'),
    phone: find('companyPhoneInput'),
    website: find('companyWebsiteInput'),
    industry: find('companyIndustryInput'),
    about: find('companyAboutInput')
  };
  const identity = find('companyIdentity');
  const status = find('companyProfileStatus');
  const reload = find('reloadCompanyProfile');
  const save = form.querySelector('[type="submit"]');
  const initials = name => name.trim().split(/\s+/).slice(0, 2).map(word => word[0]).join('').toUpperCase();
  let profile;
  let busy = false;
  let needsReload = false;

  const name = api.user()?.name || 'Company administrator';
  find('portalAccountName').textContent = name;
  find('portalInitials').textContent = initials(name);
  document.querySelector('.portal-notifications')?.remove();
  window.BridgewayPortalNavigation(document.querySelector('.bw-masar-sidebar'), find('bwSidebarToggle'), document.querySelector('main'));
  window.BridgewayAccountSecurity(find('companySecurity'));

  // Show a contact chip only when the saved record has a value.
  function chip(id, value) {
    const item = find(id);
    item.hidden = !value;
    const text = item.querySelector('span, a');
    text.textContent = value || '';
    if (text.tagName !== 'A') return;
    if (value) text.href = /^https?:\/\//i.test(value) ? value : 'https://' + value;
    else text.removeAttribute('href');
  }

  function render(record, keepDraft) {
    Object.entries(fields).forEach(([key, field]) => {
      if (!keepDraft || field.value === (profile[key] ?? '')) field.value = record[key] ?? '';
    });
    profile = record;
    identity.querySelector('h2').textContent = record.name;
    find('companyIdentityIndustry').textContent = record.industry || '';
    identity.querySelector('.pf-avatar').textContent = initials(record.name);
    chip('companyChipCity', record.city);
    chip('companyChipPhone', record.phone);
    chip('companyChipWebsite', record.website);
  }

  function controls() {
    Object.values(fields).forEach(field => field.disabled = busy || !profile);
    save.disabled = busy || !profile || needsReload;
    reload.disabled = busy;
    reload.hidden = !!profile && !needsReload;
    reload.textContent = profile ? 'Load latest profile' : 'Try again';
  }

  async function run(action) {
    busy = true;
    controls();
    try {
      await action();
      return true;
    } catch (error) {
      status.textContent = error.message;
      if (error.status === 409) {
        needsReload = true;
        status.textContent += ' Another change was saved. Load the latest profile to continue with your draft.';
      }
      return false;
    } finally {
      busy = false;
      controls();
    }
  }

  async function load() {
    if (busy) return;
    const refreshing = !!profile;
    status.textContent = 'Loading company profile…';
    const loaded = await run(async () => {
      render(await api.get(endpoint), refreshing);
      needsReload = false;
      status.textContent = refreshing ? 'Latest profile loaded. Review your draft before saving.' : '';
    });
    if (loaded && !refreshing) window.BridgewayUX?.remember(form);
  }

  reload.addEventListener('click', load);
  form.addEventListener('submit', async event => {
    event.preventDefault();
    if (busy || !profile || needsReload) return;
    const draft = Object.fromEntries(Object.entries(fields).map(([key, field]) => [key, field.value]));
    status.textContent = 'Saving company profile…';
    const saved = await run(async () => {
      render(await api.put(endpoint, {...draft, rowVersion: profile.rowVersion}), false);
      status.textContent = 'Company profile saved.';
    });
    if (saved) window.BridgewayUX?.remember(form);
  });
  load();
});
