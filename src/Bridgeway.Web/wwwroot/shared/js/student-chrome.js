/* One navigation model for the student workspace and academic profile. */
(() => {
  'use strict';
  window.BridgewayStudentChrome = (main, active, activate) => {
    document.body.classList.add('student-studio','student-shared-navigation');
    const dashboard=document.documentElement.dataset.page==='student-dashboard';
    const displayName=window.BridgewayApi?.user()?.name || 'Student';
    const initials=displayName.split(/\s+/).filter(Boolean).slice(0,2).map(word=>word[0]).join('').toUpperCase();
    if(dashboard){
      document.getElementById('portalAccountName').textContent=displayName;
      document.getElementById('portalInitials').textContent=initials;
      // The shared portal initializer rewrites legacy student links in a microtask.
      queueMicrotask(()=>{
        document.querySelectorAll('a[href]').forEach(link=>{
          if(link.pathname==='/Student/Profile')link.href='/Student/Profile';
        });
      });
    }
    const openSection=activate||((id)=>{location.href=window.BridgewayStudent.url(`/Student/Dashboard#${id}`);});
    const node=(tag,text,cls)=>{const n=document.createElement(tag);if(text)n.textContent=text;if(cls)n.className=cls;return n;};
    const top=node('header',null,'studio-top');top.setAttribute('aria-label','Student workspace header');
    const nav=node('nav',null,'studio-navigation bw-masar-nav');nav.setAttribute('aria-label','Student workspace');
    // Items come from the shared student list. On the dashboard, items owned by a feature script (attendance,
    // meetings) are added by that script with its panel; elsewhere every item links to its dashboard section.
    const shared=window.BridgewayRoleNavigation.items('student');
    const supportItem=shared.find(item=>item.section==='tab-tickets');
    shared.filter(item=>item!==supportItem&&!(dashboard&&item.owner)).map(item=>[item.section,item.label,'bi-'+item.icon]).forEach(([id,label,icon])=>{
      const item=node('button',null,'cycle-button bw-masar-item');item.append(node('span',label));item.dataset.studioTab=id;item.dataset.tab=id;
      const glyph=node('i',null,`bi ${icon}`);glyph.setAttribute('aria-hidden','true');item.prepend(glyph);
      item.type='button';item.addEventListener('click',()=>openSection(id));
      if(id===active)item.setAttribute('aria-current','page');nav.append(item);
    });
    const support=node('button',null,'cycle-button studio-support');support.append(node('span',supportItem.label));support.dataset.studioTab='tab-tickets';support.dataset.tab='tab-tickets';support.classList.add('bw-masar-item');
    support.type='button';support.addEventListener('click',()=>openSection('tab-tickets'));
    const theme=node('button',null,'cycle-button studio-appearance');theme.type='button';theme.addEventListener('click',()=>document.getElementById('bwThemeToggle')?.click());
    const profile=node('a',null,'studio-profile');profile.href='/Student/Profile';
    profile.setAttribute('aria-label',`My profile for ${displayName}`);
    if(active==='profile')profile.setAttribute('aria-current','page');
    const supportIcon=node('i',null,'bi bi-'+supportItem.icon);supportIcon.setAttribute('aria-hidden','true');support.prepend(supportIcon);nav.append(support);
    const account=node('details',null,'studio-account'),toggle=node('summary',null,'studio-account-toggle');
    const avatar=node('span',initials,'studio-avatar'),accountName=node('span',displayName,'studio-account-name');
    const plusBadge=node('span','Plus','studio-plus-badge'),plusUntil=node('p',null,'studio-plus-until');
    toggle.append(avatar,accountName,plusBadge);
    if(dashboard)main.addEventListener('submit',event=>{
      if(event.target.id!=='studentProfileForm')return;
      // Local profile edits can update the profile card while the header keeps the signed-in identity.
      avatar.textContent=document.getElementById('portalInitials').textContent=initials;
      accountName.textContent=document.getElementById('portalAccountName').textContent=displayName;
    });
    const chevron=node('i',null,'bi bi-chevron-down');chevron.setAttribute('aria-hidden','true');toggle.append(chevron);
    const menu=node('div',null,'studio-account-menu'),caption=node('p','Student account');
    profile.replaceChildren(node('i',null,'bi bi-person'),node('span','My profile'));
    const themeIcon=node('i');themeIcon.setAttribute('aria-hidden','true');theme.append(themeIcon);
    const updateTheme=()=>{const dark=document.documentElement.dataset.theme==='dark',label=dark?'Switch to light mode':'Switch to dark mode';themeIcon.className=dark?'bi bi-sun':'bi bi-moon-stars';theme.setAttribute('aria-label',label);theme.title=label;};
    updateTheme();new MutationObserver(updateTheme).observe(document.documentElement,{attributes:true,attributeFilter:['data-theme']});
    const logout=node('a','Sign out','studio-signout');logout.href='/Account/Login';logout.prepend(node('i',null,'bi bi-box-arrow-right'));
    // Also called after a purchase, so the badge appears without a reload.
    window.BridgewayStudentChrome.setPlus=until=>{
      const active=Boolean(until)&&new Date(until)>new Date();
      plusBadge.hidden=plusUntil.hidden=!active;
      if(active)plusUntil.textContent='Student Plus until '+new Date(until).toLocaleDateString('en-GB',{day:'numeric',month:'long',year:'numeric'});
    };
    window.BridgewayStudentChrome.setPlus(window.BridgewayApi?.user()?.plusUntil);
    menu.append(caption,plusUntil,profile,logout);account.append(toggle,menu);
    document.addEventListener('click',event=>{if(!account.contains(event.target))account.open=false;});
    account.addEventListener('keydown',event=>{if(event.key==='Escape'){account.open=false;toggle.focus();}});
    const actions=node('div',null,'studio-header-actions');actions.append(theme,account);
    const sidebar=document.querySelector('.bw-masar-sidebar');
    sidebar.querySelector('.bw-masar-nav').replaceWith(nav);
    nav.classList.remove('studio-navigation');
    nav.querySelectorAll('[data-tab]').forEach(item=>{
      item.title=item.textContent.trim();
      item.classList.remove('cycle-button');
    });
    // Attendance and meetings join this navigation after the student shell is built.
    // Keep every item's visual state aligned with its current-page marker.
    const syncNavigation=()=>nav.querySelectorAll('[data-tab]').forEach(item=>{
      item.classList.toggle('is-active',item.getAttribute('aria-current')==='page');
    });
    syncNavigation();
    new MutationObserver(syncNavigation).observe(nav,{subtree:true,childList:true,attributes:true,attributeFilter:['aria-current']});
    top.append(node('span','Your workspace','student-top-caption'),actions);main.prepend(top);
    window.BridgewayPortalNavigation(sidebar,document.getElementById('bwSidebarToggle'),main);
    return sidebar;
  };
})();
