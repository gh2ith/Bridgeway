// Run with playwright-cli run-code --filename tools/sidebar-layout-audit.cjs.
async page => {
  const results = [];
  for (const role of ['company', 'supervisor', 'admin', 'platform-admin', 'student']) {
    const folder = role === 'platform-admin' ? role : role + '-dashboard';
    await page.setViewportSize({width:1366,height:900});
    await page.goto(`http://127.0.0.1:8080/pages/${folder}/${folder}.html`);
    const tabs = await page.locator('.bw-masar-nav [data-tab]').evaluateAll(nodes => nodes.map(el => el.dataset.tab));
    for (const expanded of [true, false]) {
      await page.locator('#portalNavigation').hover();
      const pin = page.getByRole('switch', {name:'Keep sidebar open'});
      if ((await pin.getAttribute('aria-checked') === 'true') !== expanded) await pin.click();
      await page.mouse.move(1000,100);
      // Let the existing hover hold expire after moving out of the rail.
      await page.waitForTimeout(expanded ? 220 : 1500);
      for (const width of [1100,1366,1920]) {
        await page.setViewportSize({width,height:900});
        for (const tab of tabs) {
          await page.evaluate(id => window.switchTab(id), tab);
          // Tab selection intentionally holds the navigation open; close it for this state.
          if (!expanded && await page.locator('#bwSidebarToggle').getAttribute('aria-expanded') === 'true') {
            await page.locator('#bwSidebarToggle').press('Enter');
          }
          await page.evaluate(() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve))));
          const metrics = await page.evaluate(() => {
            const visible = el => el.getBoundingClientRect().height && el.getBoundingClientRect().width;
            const tables = [...document.querySelectorAll('#portalMain table.bw-data-table:not(.bw-reading-record)')].filter(visible);
            return {
              overflow: document.documentElement.scrollWidth > innerWidth + 2,
              expanded: document.querySelector('.bw-sidebar-rail').classList.contains('is-open'),
              tables: tables.map(table => ({
                id:table.id,
                display:getComputedStyle(table).display,
                head:getComputedStyle(table.tHead).position,
                headDisplay:getComputedStyle(table.tHead).display,
                row:table.tBodies[0]?.rows[0] && getComputedStyle(table.tBodies[0].rows[0]).display,
                scrollContained:table.parentElement.getBoundingClientRect().right <= innerWidth + 2
              }))
            };
          });
          results.push({role,tab,width,expectedExpanded:expanded,...metrics});
        }
      }
    }
  }
  return {
    checks:results.length,
    tables:results.reduce((sum,r) => sum+r.tables.length,0),
    failures:results.filter(r => r.overflow || r.expanded !== r.expectedExpanded || r.tables.some(t => t.display !== 'table' || t.head === 'absolute' || t.headDisplay === 'none' || t.row === 'grid' || !t.scrollContained))
  };
}
