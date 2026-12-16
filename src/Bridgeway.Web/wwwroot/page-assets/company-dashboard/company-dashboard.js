const progressNavigation = document.createElement('button');
progressNavigation.type = 'button';
progressNavigation.className = 'bw-masar-item bw-tab-btn';
progressNavigation.dataset.tab = 'tab-progress-monitor';
const progressIcon = document.createElement('i');
progressIcon.className = 'bi bi-clipboard-check';
progressIcon.setAttribute('aria-hidden', 'true');
const progressLabel = document.createElement('span');
progressLabel.textContent = 'Progress monitor';
progressNavigation.append(progressIcon, progressLabel);
document.querySelector('.bw-masar-nav').append(progressNavigation);
document.getElementById('companyAcceptedCount')?.remove();

/* Presentation enhancements scoped to the company workspace. */
document.addEventListener('DOMContentLoaded', () => {
  const name = window.BridgewayApi.user()?.name || 'Company account';
  document.getElementById('companyWorkspaceName').textContent = name;
  document.getElementById('companyAccountName').textContent = name;
  document.querySelector('.company-monogram').textContent = name.trim().split(/\s+/).slice(0, 2).map(part => part[0]).join('').toUpperCase();
  document.getElementById('companyAccountToggle').setAttribute('aria-label', name + ' account options');
  queueMicrotask(() => {
    const workspaceName = document.querySelector('.portal-workspace-identity strong');
    if (workspaceName) workspaceName.textContent = name;
  });
  const accountWrap = document.querySelector('.company-account-wrap');
  const accountToggle = document.getElementById('companyAccountToggle');
  const accountDropdown = document.getElementById('companyAccountDropdown');
  function setAccountOpen(open) {
    accountToggle.setAttribute('aria-expanded', String(open));
    accountDropdown.hidden = !open;
  }
  accountToggle.addEventListener('click', () => setAccountOpen(accountDropdown.hidden));
  accountToggle.addEventListener('keydown', event => {
    if (event.key === 'ArrowDown') {
      event.preventDefault();
      setAccountOpen(true);
      accountDropdown.querySelector('a').focus();
    }
  });
  document.addEventListener('click', event => {
    if (!accountWrap.contains(event.target)) setAccountOpen(false);
  });
  document.addEventListener('focusin', event => {
    if (!accountWrap.contains(event.target)) setAccountOpen(false);
  });
  document.addEventListener('keydown', event => {
    if (event.key === 'Escape' && !accountDropdown.hidden) {
      setAccountOpen(false);
      accountToggle.focus();
    }
  });
  accountDropdown.addEventListener('click', event => {
    if (event.target.closest('a')) setAccountOpen(false);
  });
  const headings = {
    'tab-posts': ['Internship overview', 'Keep hiring and training moving.'],
    'tab-candidates': ['Applications', 'Review applicants to your company listings.'],
    'tab-meetings': ['Application interviews', 'Arrange a conversation with applicants before making a hiring decision.'],
    'tab-accepted-students': ['Interns', 'Your internship roster and training status, separate from applications.'],
    'tab-partners': ['Partner colleges', 'Your company college connections and internship cycle.'],
    'tab-weekly-reports': ['Weekly training', 'Assign tasks, follow the weekly plan, and report on your intern’s progress.'],
    'tab-progress-monitor': ['Progress monitor', 'Track tasks, reports, and verified hours for your placements.'],
    'tab-attendance': ['Attendance', 'Record attendance and follow up on corrections.'],
    'tab-final-evaluation': ['Evaluations', 'Complete the internship evaluation required by the college at the end of term.']
  };
  function updateHeading() {
    const current = document.querySelector('.bw-tab-panel.is-active');
    const heading = headings[current?.id];
    if (!heading) return;
    document.querySelector('.bw-company-content').dataset.currentView = current.id;
    document.getElementById('companyPageTitle').textContent = heading[0];
    document.getElementById('companyPageDescription').textContent = heading[1];
    document.querySelectorAll('.bw-masar-nav [data-tab]').forEach(button => {
      if (button.dataset.tab === current.id) button.setAttribute('aria-current', 'page');
      else button.removeAttribute('aria-current');
    });
  }
  document.querySelectorAll('.bw-tab-panel').forEach(panel => {
    new MutationObserver(updateHeading).observe(panel, { attributes: true, attributeFilter: ['class'] });
  });
  updateHeading();
  const search = document.getElementById('companyListingSearch');
  const grid = document.querySelector('#tab-posts .bw-opportunities-grid');
  if (search && grid) {
    let listingStatus = 'all';
    function filterListings() {
    let visible = 0;
    grid.querySelectorAll('.bw-opp-card').forEach(card => {
      const matchesSearch = card.textContent.toLowerCase().includes(search.value.trim().toLowerCase());
      card.hidden = !matchesSearch || (listingStatus !== 'all' && card.dataset.listingStatus !== listingStatus);
      if (!card.hidden) visible++;
    });
    const empty = document.getElementById('companyListingsEmpty');
    empty.hidden = visible > 0;
    empty.textContent = grid.querySelector('.bw-opp-card') ? 'No matching internships. Try a different search or status.' : 'No internships yet. Post an internship to get started.';
    document.getElementById('companyListingCount').textContent = `Showing ${visible} of ${grid.querySelectorAll('.bw-opp-card').length} listings`;
    document.getElementById('kpiActivePosts').textContent = grid.querySelectorAll('[data-listing-status="active"]').length;
    }
    document.querySelectorAll('[data-listing-filter]').forEach(button => {
    button.addEventListener('click', () => {
      listingStatus = button.dataset.listingFilter;
      document.querySelectorAll('[data-listing-filter]').forEach(item => item.setAttribute('aria-pressed', String(item === button)));
      filterListings();
    });
    });
    grid.querySelectorAll('[data-listing-details]').forEach(button => {
    button.addEventListener('click', () => {
      const detail = document.getElementById(button.getAttribute('aria-controls'));
      const open = detail.hidden;
      detail.hidden = !open;
      button.closest('.bw-opp-card').querySelectorAll('[data-listing-details]').forEach(item => item.setAttribute('aria-expanded', String(open)));
    });
    });
    grid.querySelectorAll('[data-listing-pause]').forEach(button => {
    button.onclick = null;
    button.addEventListener('click', () => {
      const row = button.closest('.bw-opp-card');
      const paused = row.dataset.listingStatus === 'active';
      row.dataset.listingStatus = paused ? 'paused' : 'active';
      row.querySelector('.post-status-badge').textContent = paused ? 'Paused' : 'Active';
      button.textContent = paused ? 'Resume listing' : 'Pause Post';
      filterListings();
      if (row.hidden) document.querySelector(`[data-listing-filter="${listingStatus}"]`).focus();
    });
    });
    search.addEventListener('input', filterListings);
    new MutationObserver(filterListings).observe(grid, { childList: true });
    filterListings();
  }
});

// Explicit handlers keep HTML presentation-only and preserve native event semantics.
(function () {
  document.querySelectorAll('[data-onclick="switchTab-tab-posts-1"]').forEach(element => {
    element.onclick = function(event) { window.switchTab('tab-posts') };
  });
  document.querySelectorAll('[data-onclick="switchTab-tab-candidates-2"]').forEach(element => {
    element.onclick = function(event) { window.switchTab('tab-candidates') };
  });
  document.querySelectorAll('[data-onclick="switchTab-tab-accepted-students"]').forEach(element => {
    element.onclick = function(event) { window.switchTab('tab-accepted-students') };
  });
  document.querySelectorAll('[data-onclick="switchTab-tab-weekly-reports-3"]').forEach(element => {
    element.onclick = function(event) { window.switchTab('tab-weekly-reports') };
  });
  document.querySelectorAll('[data-onclick="switchTab-tab-final-evaluation-4"]').forEach(element => {
    element.onclick = function(event) { window.switchTab('tab-final-evaluation') };
  });
  document.querySelectorAll('[data-onclick="toggleCompanyPost--5"]').forEach(element => {
    element.onclick = function(event) { toggleCompanyPost(this) };
  });
  document.querySelectorAll('[data-onclick="resetRubricRatings--21"]').forEach(element => {
    element.onclick = function(event) { resetRubricRatings(); };
  });
  document.querySelectorAll('[data-onclick="insertFeedbackText--22"]').forEach(element => {
    element.onclick = function(event) { insertFeedbackText('Demonstrated exceptional technical velocity, writing robust code and excelling in code reviews.'); };
  });
  document.querySelectorAll('[data-onclick="insertFeedbackText--23"]').forEach(element => {
    element.onclick = function(event) { insertFeedbackText('Active and proactive communicator during daily standups and engineering sprint planning.'); };
  });
  document.querySelectorAll('[data-onclick="insertFeedbackText--24"]').forEach(element => {
    element.onclick = function(event) { insertFeedbackText('Strongly endorsed for a full-time junior engineering offer upon university graduation.'); };
  });
})();
