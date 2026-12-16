async page => {
  const results=[];
  for(const role of ['company','supervisor','admin','platform-admin','student']) {
    const folder=role==='platform-admin'?role:role+'-dashboard';
    const file=role==='platform-admin'?'platform-admin.html':folder+'.html';
    await page.setViewportSize({width:375,height:812});
    await page.goto('http://127.0.0.1:8080/pages/'+folder+'/'+file);
    await page.waitForTimeout(300);
    const menu=page.locator('.portal-mobile-menu');
    await menu.click();
    await page.waitForTimeout(200);
    const opened=await page.locator('#portalNavigation').evaluate(el=>{
      const r=el.getBoundingClientRect();return {left:r.left,right:r.right,inert:el.inert,links:[...el.querySelectorAll('.bw-masar-item')].filter(n=>n.getBoundingClientRect().width).length};
    });
    await page.keyboard.press('Escape');
    const closed=await menu.getAttribute('aria-expanded');
    const account=page.locator('#portalAccountToggle,#companyAccountToggle,.studio-account-toggle').filter({visible:true}).first();
    if(await account.count())await account.click();
    const popovers=await page.locator('.company-account-dropdown,.studio-account-menu').evaluateAll(nodes=>nodes.filter(el=>el.getBoundingClientRect().width&&getComputedStyle(el).display!=='none').map(el=>{const r=el.getBoundingClientRect();return {left:r.left,right:r.right,contained:r.left>=0&&r.right<=innerWidth};}));
    await page.screenshot({path:'output/playwright/responsive/'+role+'-mobile-account.png'});
    results.push({role,opened,closed,popovers});
  }
  return results;
}
