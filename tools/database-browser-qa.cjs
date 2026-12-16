// playwright-cli run-code --filename tools/database-browser-qa.cjs
async page => {
  const errors=[];page.on('pageerror',e=>errors.push(e.message));
  await page.setViewportSize({width:1440,height:1000});
  await page.goto('http://127.0.0.1:8080/docs/database/database.html');
  const tabs=page.getByRole('tab');if(await tabs.count()!==5)throw new Error('Expected five tabs');
  await page.getByRole('tab',{name:'ER diagram',exact:true}).focus();await page.keyboard.press('ArrowRight');
  if(await page.getByRole('tab',{name:'Schema diagram',exact:true}).getAttribute('aria-selected')!=='true')throw new Error('Arrow-key tab selection failed');
  await page.locator('#panel-schema [data-zoom=actual]').click();
  const collisions=await page.locator('#diagram-schema .entity').evaluateAll(nodes=>nodes.flatMap(n=>{
    const names=[...n.querySelectorAll('.column-name')],types=[...n.querySelectorAll('.column-type')];
    return names.filter((x,i)=>x.getBBox().x+x.getBBox().width+8>types[i].getBBox().x).map(x=>n.dataset.table+':'+x.textContent);
  }));if(collisions.length)throw new Error('Field/type overlap: '+collisions.join(','));
  await page.locator('#panel-schema .hide-account').check();
  const hidden=await page.locator('#diagram-schema .relations>g').evaluateAll(nodes=>nodes.filter(n=>n.dataset.source==='core.UserAccount'||n.dataset.target==='core.UserAccount').every(n=>getComputedStyle(n).display==='none'));
  if(!hidden)throw new Error('SVG hidden state failed');
  await page.locator('#panel-schema .show-labels').check();
  if(!await page.locator('#diagram-schema .relation-label:not([hidden])').count())throw new Error('Relationship labels are missing');
  const entity=page.locator('#diagram-schema .entity').first();await entity.focus();await page.keyboard.press('Enter');
  if(await entity.getAttribute('aria-pressed')!=='true')throw new Error('Keyboard table selection failed');
  await page.keyboard.press('Enter');if(await entity.getAttribute('aria-pressed')!=='false')throw new Error('Table deselection failed');
  await page.getByRole('tab',{name:'Tables',exact:true}).click();await page.locator('#search').fill('Certificate');
  if(await page.locator('.table-record').count()!==1)throw new Error('Table search failed');
  await page.locator('.table-record summary').click();
  if(!await page.locator('.table-record table').isVisible())throw new Error('Column details failed');
  await page.getByRole('tab',{name:'SQL script',exact:true}).click();
  const downloading=page.waitForEvent('download');await page.locator('#download-sql').click();await(await downloading).saveAs('output/playwright/database-downloaded-schema.sql');
  await page.context().grantPermissions(['clipboard-read','clipboard-write']);await page.locator('#copy-sql').click();
  await page.waitForFunction(()=>document.getElementById('sql-status').textContent.includes('copied'));
  const copied=await page.evaluate(async()=>(await navigator.clipboard.readText()).replace(/\r\n/g,'\n')===BridgewayDatabase.ddl());if(!copied)throw new Error('Clipboard SQL differs after normalizing Windows line endings');
  const scripts=await page.evaluate(()=>BridgewayDatabase.queries);
  for(const script of scripts){
    await page.locator('#query-choice').selectOption(script.id);
    if(await page.locator('#sql-code').textContent()!==script.sql)throw new Error('Wrong query SQL: '+script.id);
    if(await page.locator('#query-description').textContent()!==script.description)throw new Error('Wrong query instructions: '+script.id);
  }
  const queryDownload=page.waitForEvent('download');
  await page.locator('#download-sql').click();
  if((await queryDownload).suggestedFilename()!==scripts.at(-1).id+'.sql')throw new Error('Wrong query download');
  await page.getByRole('tab',{name:'Rules',exact:true}).click();if(await page.locator('.rule').count()!==15)throw new Error('Rules missing');
  await page.getByRole('tab',{name:'Schema diagram',exact:true}).click();await page.locator('#search').fill('');await page.locator('#group').selectOption('support');await page.locator('#panel-schema [data-zoom=fit]').click();
  await page.waitForTimeout(200);await page.screenshot({path:'output/playwright/database-desktop-after.png',fullPage:true});
  await page.emulateMedia({colorScheme:'dark'});await page.waitForTimeout(200);
  const contrast=await page.locator('#clear').evaluate(n=>{const s=getComputedStyle(n);return {color:s.color,background:s.backgroundColor};});
  await page.screenshot({path:'output/playwright/database-dark-after.png',fullPage:true});
  await page.emulateMedia({colorScheme:'light'});await page.setViewportSize({width:390,height:844});await page.waitForTimeout(200);
  if(await page.evaluate(()=>document.documentElement.scrollWidth>innerWidth))throw new Error('Mobile horizontal page overflow');
  await page.screenshot({path:'output/playwright/database-mobile-after.png',fullPage:true});
  if(errors.length)throw new Error(errors.join(';'));
  return {tabs:5,readQueries:scripts.length,diagramTables:await page.evaluate(()=>BridgewayDatabase.tables.length),fieldTypeCollisions:collisions,svgVisibilityVerified:hidden,copyVerified:copied,mobileOverflow:false,consoleErrors:errors,darkButtonColors:contrast};
}
