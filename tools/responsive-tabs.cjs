async page => {
  const results=[];
  for(const role of ['company','supervisor','admin','platform-admin','student']) {
    const folder=role==='platform-admin'?role:role+'-dashboard';
    const file=role==='platform-admin'?'platform-admin.html':folder+'.html';
    await page.setViewportSize({width:1366,height:768});
    await page.goto('http://127.0.0.1:8080/pages/'+folder+'/'+file);
    await page.locator('#portalNavigation').hover();
    const pin=page.getByRole('switch',{name:'Keep sidebar open'});
    if(await pin.getAttribute('aria-checked')!=='true')await pin.click();
    const tabs=await page.locator('.bw-masar-nav [data-tab]').evaluateAll(nodes=>nodes.map(el=>el.dataset.tab));
    for(const tab of tabs){
      await page.evaluate(id=>window.switchTab(id),tab);
      for(const width of [1100,1366,1920]){
        await page.setViewportSize({width,height:width<768?812:900});
        await page.waitForTimeout(180);
        const measure=await page.evaluate(()=>{
          const width=innerWidth;
          const main=document.querySelector('main');
          const nodes=[...main.querySelectorAll('*')].filter(el=>{const r=el.getBoundingClientRect(),s=getComputedStyle(el);if(!r.width||!r.height||s.visibility==='hidden'||Number(s.opacity)===0||el.closest('[hidden],dialog,svg,.gallery-stage,.insight-tooltip,.ws-sr,.gallery-announcement'))return false;let parent=el.parentElement;while(parent&&parent!==document.body){if(['auto','scroll','hidden','clip'].includes(getComputedStyle(parent).overflowX))return false;parent=parent.parentElement;}return r.left < -2||r.right>width+2;}).slice(0,4).map(el=>({cls:el.className,id:el.id}));
          return {document:document.documentElement.scrollWidth,viewport:width,nodes};
        });results.push({role,tab,width,...measure});
      }
    }
  }
  return {checks:results.length,failures:results.filter(r=>r.document>r.viewport+2||r.nodes.length)};
}
