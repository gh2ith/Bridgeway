// Run in an isolated playwright-cli session against the development app on :5080.
async page => {
  const base='http://127.0.0.1:5080', errors=[], failed=[], results=[];
  page.on('pageerror',e=>errors.push(e.message));
  page.on('response',r=>{if(r.url().startsWith(base)&&r.status()>=400&&!r.url().endsWith('/favicon.ico'))failed.push([r.status(),r.url()]);});
  const routes=['/','/Account/Login','/Student/Dashboard','/Student/Profile','/Company/Dashboard','/Company/Listings','/Company/PostInternship','/Company/Profile','/Company/Applications','/College/Dashboard','/College/RegisterStudent','/Supervisor/Dashboard','/Platform/Dashboard','/Reference/Database',...['student','company','supervisor','admin','platform_admin'].map(r=>'/Account/Settings?role='+r)];
  await page.setViewportSize({width:1440,height:1000});
  for(const route of routes){
    const response=await page.goto(base+route);await page.waitForTimeout(180);
    if(response.status()!==200)throw Error(route+': '+response.status());
    const state=await page.evaluate(()=>({page:document.documentElement.dataset.page,body:document.body.dataset.portalRole,sheets:[...document.styleSheets].filter(s=>s.href?.startsWith(location.origin)).map(s=>s.cssRules.length),broken:[...document.images].filter(i=>!i.complete||!i.naturalWidth).map(i=>i.src),overflow:document.documentElement.scrollWidth>innerWidth+1}));
    if(state.sheets.some(n=>n===0))throw Error('Empty stylesheet: '+route);
    if(state.broken.length)throw Error('Broken image: '+JSON.stringify(state));
    if(route.startsWith('/Account/Settings')&&state.body!==route.split('=')[1])throw Error('Incorrect settings role: '+route);
    results.push({route,finalUrl:page.url(),...state});
  }
  await page.goto(base+'/Student/Dashboard?student=ghaith');
  for(const name of ['Attendance','Zoom meetings','Opportunities','Support']){
    await page.getByRole('button',{name,exact:true}).click();
    const active=await page.locator('.bw-masar-nav .is-active').count();
    if(active!==1)throw Error(name+': expected one active navigation item, got '+active);
    if(!await page.locator('.bw-tab-panel.is-active').isVisible())throw Error('No active panel: '+name);
  }
  await page.screenshot({path:'output/playwright/razor-tickets.png'});
  await page.goto(base+'/pages/student-dashboard/student-dashboard.html?student=lina#tab-attendance');
  if(!page.url().includes('/Student/Dashboard?student=lina#tab-attendance'))throw Error('Legacy query/hash lost: '+page.url());
  if(!await page.locator('#tab-attendance').isVisible())throw Error('Legacy attendance deep link failed');
  const records=await page.evaluate(()=>localStorage.getItem('bridgeway:partner-model:v1'));
  await page.reload();
  if(await page.evaluate(()=>localStorage.getItem('bridgeway:partner-model:v1'))!==records)throw Error('Records changed on reload');
  for(const route of ['/Student/Dashboard#tab-attendance','/Student/Dashboard#tab-supervisor-meetings','/Company/Listings','/College/Dashboard','/Supervisor/Dashboard','/Platform/Dashboard','/Account/Login']){
    await page.setViewportSize({width:390,height:844});await page.goto(base+route);await page.waitForTimeout(180);
    if(await page.evaluate(()=>document.documentElement.scrollWidth>innerWidth+1))throw Error('Mobile overflow: '+route);
  }
  await page.screenshot({path:'output/playwright/razor-login-mobile.png'});
  if(errors.length||failed.length)throw Error(JSON.stringify({errors,failed}));
  return {pageVariants:results.length,routes:results.map(p=>p.route),studentTabs:true,legacyQueryAndHash:true,reloadPersistence:true,mobileRoutes:7,errors,failed};
}
