async (page) => {
  const paths = [
    'home/index.html','login/login.html','company-dashboard/company-dashboard.html#tab-posts',
    'supervisor-dashboard/supervisor-dashboard.html#tab-reports','admin-dashboard/admin-dashboard.html#tab-approved',
    'platform-admin/platform-admin.html#platform-students','platform-admin/platform-admin.html#platform-publications',
    'student-dashboard/student-dashboard.html#tab-opportunities','student-dashboard/student-dashboard.html#tab-profile',
    'company-listings/company-listings.html','company-post-role/company-post-role.html',
    'company-candidates/company-candidates.html','company-profile/company-profile.html',
    'account-settings/account-settings.html?role=admin','admin-register-student/admin-register-student.html',
    'supervisor-dashboard/supervisor-dashboard.html#tab-tickets'
  ];
  const sizes = [[375,812],[768,1024],[1024,768],[1366,768],[1920,1080],[3840,2160]];
  const results=[];
  for (const path of paths) {
    await page.goto('http://127.0.0.1:8080/pages/'+path, {waitUntil:'load'});
    await page.waitForTimeout(1100);
    for (const [width,height] of sizes) {
      await page.setViewportSize({width,height});
      await page.waitForTimeout(250);
      await page.evaluate(() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve))));
      const metrics=await page.evaluate(() => {
        const viewport=document.documentElement.clientWidth;
        const overflow=[...document.querySelectorAll('body *')].filter(el => {
          const r=el.getBoundingClientRect(),s=getComputedStyle(el);
          if(!r.width||!r.height||s.position==='fixed'||s.visibility==='hidden'||s.display==='none'||Number(s.opacity)===0)return false;
          if(el.closest('aside,.bw-sidebar-rail,dialog,.gallery-stage,svg,[hidden],.ws-sr,.gallery-announcement'))return false;
          let parent=el.parentElement;
          while(parent&&parent!==document.body){const style=getComputedStyle(parent);if(['auto','scroll','hidden','clip'].includes(style.overflowX))return false;parent=parent.parentElement;}
          return r.right>viewport+2||r.left < -2;
        }).slice(0,10).map(el=>({tag:el.tagName,cls:el.className,id:el.id,width:Math.round(el.getBoundingClientRect().width)}));
        return {viewport,document:document.documentElement.scrollWidth,overflow};
      });
      results.push({path,width,height,...metrics});
      if(width===375||width===1366)await page.screenshot({path:'output/playwright/responsive/'+path.replace(/[^a-z0-9]/gi,'-')+'-'+width+'.png',fullPage:false});
    }
  }
  return {checks:results.length,failures:results.filter(r=>r.overflow.length||r.document>r.viewport+2)};
}
