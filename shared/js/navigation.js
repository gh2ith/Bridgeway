/* portal-unified */
/* Shared page-only navigation. No session or persistent state. */
document.addEventListener('DOMContentLoaded', () => {
  const button = document.getElementById('portalAccountToggle');
  const menu = document.getElementById('portalAccountDropdown');
  const wrap = button?.parentElement;
  function closeAccount() { if (menu) menu.hidden = true; button?.setAttribute('aria-expanded', 'false'); }
  button?.addEventListener('click', () => { menu.hidden = !menu.hidden; button.setAttribute('aria-expanded', String(!menu.hidden)); });
  button?.addEventListener('keydown', event => {
    if (event.key === 'ArrowDown') { event.preventDefault(); menu.hidden = false; button.setAttribute('aria-expanded','true'); menu.querySelector('a').focus(); }
  });
  document.addEventListener('click', event => { if (wrap && !wrap.contains(event.target)) closeAccount(); });
  document.addEventListener('focusin', event => { if (wrap && !wrap.contains(event.target)) closeAccount(); });
  document.addEventListener('keydown', event => { if (event.key === 'Escape' && menu && !menu.hidden) { closeAccount(); button.focus(); } });
  const role = document.body.dataset.portalRole;
  document.querySelectorAll('a[href="../account-settings/account-settings.html"]').forEach(link => link.href = `../account-settings/account-settings.html?role=${role}`);
  document.querySelectorAll('.bw-masar-nav [data-tab]').forEach(item => {
    item.title = item.textContent.trim().replace(/\s+/g,' ');
    item.addEventListener('click', () => {
      document.querySelectorAll('.bw-masar-nav [data-tab]').forEach(other => {
        if (item === other) other.setAttribute('aria-current','page'); else other.removeAttribute('aria-current');
      });
    });
  });
  document.querySelectorAll('.bw-kpi-card[data-onclick]').forEach(card => {
    if (card.tagName !== 'BUTTON') {
      card.tabIndex = 0; card.setAttribute('role','button');
      card.addEventListener('keydown', event => { if (event.key === 'Enter' || event.key === ' ') { event.preventDefault(); card.click(); } });
    }
  });
  // Role context is a URL presentation hint only; real permissions belong to the backend.
  if (location.pathname.endsWith('account-settings.html')) {
    const roles = {
      student:['Student','Ghaith Amourah','GA','../student-dashboard/student-dashboard.html','../student-profile/student-profile.html','student@bau.edu.jo'],
      supervisor:['Supervisor','Dr. Ahmad','DA','../supervisor-dashboard/supervisor-dashboard.html','../account-settings/account-settings.html?role=supervisor','dr.ahmad@bau.edu.jo'],
      company:['Company','Tech Corp Inc.','TC','../company-dashboard/company-dashboard.html','../company-profile/company-profile.html','hr@techcorp.com'],
      admin:['College Admin','Al-Balqa Applied University','BA','../admin-dashboard/admin-dashboard.html','../account-settings/account-settings.html?role=admin','admin@bau.edu.jo'],
      platform_admin:['Platform Admin','Platform Admin','PA','../platform-admin/platform-admin.html','../account-settings/account-settings.html?role=platform_admin','platform@bridgeway.edu']
    };
    const requested = new URLSearchParams(location.search).get('role');
    const key = Object.hasOwn(roles,requested) ? requested : 'student';
    const [label,name,initials,dashboard,profile,email] = roles[key];
    document.body.dataset.portalRole = key;
    document.getElementById('portalRoleLabel').textContent = label;
    document.getElementById('portalAccountName').textContent = name;
    document.getElementById('portalInitials').textContent = initials;
    document.querySelector('.portal-role-label').textContent = label;
    const nav = document.querySelector('.bw-masar-nav');
    nav.replaceChildren();
    const menus={
      admin:[['Overview','grid','tab-overview'],['College users','people','tab-users'],['Students','mortarboard','tab-students'],['Supervisors','person-workspace','tab-supervisors'],['Internship listings','briefcase','tab-posts'],['Student internships','check-circle','tab-approved'],['Partner companies','buildings','tab-companies'],['Support','chat-square-text','tab-tickets'],['Progress monitor','clipboard-check','tab-progress-monitor'],['Completion review','clipboard-check','tab-completion']],
      supervisor:[['Assigned students','people','tab-roster'],['Weekly reports','calendar3','tab-reports'],['Evaluations','check2-square','tab-endorsement'],['Support','chat-square-text','tab-tickets'],['Progress monitor','clipboard-check','tab-progress-monitor']],
      platform_admin:[['Overview','grid','platform-overview'],['Companies','buildings','platform-companies'],['Colleges','mortarboard','platform-colleges'],['Support','chat-square-text','platform-issues'],['Partnerships','link-45deg','platform-partnerships'],['Student register','people','platform-students'],['Listing review','clipboard-check','platform-publications']],
      company:[['Dashboard','grid','tab-posts'],['Applications','people','tab-candidates'],['Interns','person-check','tab-accepted-students'],['Weekly training','calendar3','tab-weekly-reports'],['Evaluations','check2-square','tab-final-evaluation'],['Partner colleges','link-45deg','tab-partners'],['Support','chat-square-text','tab-tickets'],['Progress monitor','clipboard-check','tab-progress-monitor']],
      student:[['Opportunities','briefcase','tab-opportunities'],['Applications','send','tab-applications'],['My training','journal-text','tab-progress'],['Courses','book','tab-courses'],['Support','chat-square-text','tab-tickets']]
    };
    (menus[key]||[]).forEach(([text,icon,tab])=>{const link=document.createElement('a');link.className='bw-masar-item';link.href=dashboard+'#'+tab;link.setAttribute('aria-label',text);link.title=text;const glyph=document.createElement('i');glyph.className='bi bi-'+icon;glyph.setAttribute('aria-hidden','true');const caption=document.createElement('span');caption.textContent=text;link.append(glyph,caption);nav.append(link);});
    document.querySelectorAll('a[href="../student-dashboard/student-dashboard.html"]').forEach(item => item.href = dashboard);
    document.querySelectorAll('a[href="../student-profile/student-profile.html"], [data-portal-profile]').forEach(item => item.href = profile);
    document.querySelectorAll('[data-portal-settings]').forEach(item => item.href = `../account-settings/account-settings.html?role=${key}`);
    document.querySelectorAll('.bw-form-group > div > span:first-child').forEach(item => {
      if (item.textContent.includes('student@bau.edu.jo')) item.textContent = email;
      if (item.textContent.includes('Student / Undergraduate Intern')) item.textContent = label;
    });
  }
});
