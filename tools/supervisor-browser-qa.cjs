// Isolated Playwright session: sign in to the local QA portal as a Supervisor first.
// playwright-cli -s=<isolated-session> run-code --filename tools/supervisor-browser-qa.cjs
// The responses below are fixtures; this test does not write application data.
async page => {
  const here = new URL(page.url());
  if (!['localhost', '127.0.0.1', '[::1]'].includes(here.hostname) || here.pathname !== '/Supervisor/Dashboard' ||
      await page.evaluate(() => window.BridgewayApi?.user()?.role) !== 'Supervisor') {
    throw new Error('Open the local QA dashboard in an isolated Supervisor session first.');
  }

  const placementId = '12345678-0000-4000-8000-000000000001';
  const reportId = '12345678-0000-4000-8000-000000000002';
  const placementPath = '/api/placements/' + placementId;
  const reportPath = '/api/reports/' + reportId + '/review';
  const visibilityPath = '/api/supervisor/report-visibility';
  const file = { fileId: '12345678-0000-4000-8000-000000000003', fileName: 'brief.pdf', byteSize: 100, storageState: 'Available' };
  const submission = { fileId: '12345678-0000-4000-8000-000000000004', fileName: 'evidence.pdf', byteSize: 200, storageState: 'Available' };
  let reviewed = false, restricted = false, rejectVisibility = true;
  const placement = () => {
    const row = {
      placementId, studentId: '12345678-0000-4000-8000-000000000005', studentName: 'QA Supervisor Fixture',
      roleTitle: 'QA internship', companyName: 'QA company', collegeName: 'QA college', supervisorName: 'QA supervisor',
      status: 'Active', startDate: '2026-01-01', verifiedHours: reviewed ? 15 : 0, requiredHours: 15,
      verifiedWeeks: reviewed ? 1 : 0, totalWeeks: 1, agreedHours: 15, endRequests: []
    };
    const report = {
      reportId, submissionNumber: 1, reportedHours: 15, submittedAt: '2026-01-02T12:00:00Z',
      objectives: [], companyFeedback: 'QA report', decision: reviewed ? 'Verified' : null
    };
    const task = {
      title: 'QA task', instructions: 'Review the task and evidence.', latestOutcome: 'Completed',
      files: [file, { fileName: 'missing.pdf', storageState: 'Unavailable' }],
      submissions: [{ versionNumber: 1, submittedAt: report.submittedAt, outcome: 'Completed', files: [submission] }]
    };
    return { ...row, weeks: [{ weekId: 'qa-week', weekNumber: 1, status: reviewed ? 'Verified' : 'Submitted',
      allocatedHours: 15, workTitle: 'QA week', objectives: [], unlocked: true, reports: [report], tasks: [task] }] };
  };

  const mock = async route => {
    const url = new URL(route.request().url()), method = route.request().method(), p = url.pathname;
    if (url.origin !== here.origin) return route.abort();
    if (p === '/api/placements' && method === 'GET') return route.fulfill({ json: [placement()] });
    if (p === placementPath && method === 'GET') return route.fulfill({ json: placement() });
    if (p === visibilityPath && method === 'GET') return route.fulfill({ json: { restricted } });
    if (p === visibilityPath && method === 'PUT') {
      if (rejectVisibility) return route.fulfill({ status: 400, json: { code: 'invalid', message: 'QA: setting not saved.' } });
      restricted = route.request().postDataJSON().restricted;
      return route.fulfill({ json: true });
    }
    if (p === reportPath && method === 'PUT') {
      reviewed = true;
      return route.fulfill({ status: 409, json: { code: 'conflict', message: 'QA: someone already verified this report.' } });
    }
    return ['GET', 'HEAD'].includes(method) ? route.fallback() : route.abort();
  };
  const check = (condition, detail) => { if (!condition) throw new Error(detail); };
  const tab = async id => {
    await page.locator('.bw-masar-nav [data-tab="tab-' + id + '"]').click();
    await page.locator('#tab-' + id + '.is-active').waitFor({ timeout: 3000 });
  };
  await page.setViewportSize({ width: 1440, height: 900 });
  await page.route('**/*', mock);
  try {
    await page.reload({ waitUntil: 'domcontentloaded' });
    await tab('reports');
    const choice = page.locator('#supervisorReportVisibility');
    const apply = page.getByRole('button', { name: 'Apply visibility', exact: true });
    await page.waitForFunction(() => document.querySelector('#supervisorReportVisibility')?.value === 'visible');
    await tab('endorsement');
    check(await page.locator('dialog[open]').count() === 0, 'Loading the saved visibility triggered a discard dialog.');

    await tab('reports');
    await choice.selectOption('restricted');
    await apply.click();
    await page.getByRole('alert').filter({ hasText: 'QA: setting not saved.' }).waitFor({ timeout: 3000 });
    check(await choice.inputValue() === 'restricted', 'A failed save cleared the visibility choice.');
    check(await choice.evaluate(el => el.form.hasAttribute('data-ux-dirty')), 'A failed save marked an unsaved visibility change clean.');
    rejectVisibility = false;
    await apply.click();
    await page.waitForFunction(() => {
      const input = document.querySelector('#supervisorReportVisibility');
      return input && !input.disabled && !input.form.hasAttribute('data-ux-dirty');
    });
    await tab('endorsement');
    check(restricted && await page.locator('dialog[open]').count() === 0, 'A successful visibility save did not reset the dirty baseline.');

    await tab('reports');
    await page.locator('#supervisorReportStudents button').filter({ hasText: 'QA Supervisor Fixture' }).click();
    const review = page.locator('#supervisorWeeklyReview');
    await review.locator('summary').filter({ hasText: 'QA task' }).click();
    for (const pdf of [file, submission]) {
      const download = review.getByRole('link', { name: 'Attached \u00b7 ' + pdf.fileName, exact: true });
      check(await download.isVisible() && await download.getAttribute('download') === pdf.fileName &&
        await download.getAttribute('href') === '/api/training/files/' + pdf.fileId, 'Missing scoped download for ' + pdf.fileName);
    }
    check(await review.getByText('Attached \u00b7 missing.pdf (download unavailable)', { exact: true }).isVisible() &&
      await review.getByRole('link', { name: /missing[.]pdf/ }).count() === 0, 'Unavailable PDF incorrectly offers a download.');

    const draft = 'QA draft entered before the concurrent review.';
    await review.getByLabel('Review notes (required for revisions)').fill(draft);
    await review.getByRole('button', { name: 'Verify 15 h', exact: true }).click();
    await page.getByRole('dialog').getByRole('button', { name: 'Verify training hours', exact: true }).click();
    await review.getByRole('alert').filter({ hasText: 'QA: someone already verified this report.' }).waitFor({ timeout: 3000 });
    const recovery = review.getByLabel('Your unsaved review notes');
    check(await recovery.inputValue() === draft && await recovery.evaluate(el => el.readOnly), 'The conflict lost the review draft.');
    check(reviewed && await review.getByRole('button', { name: 'Verify 15 h', exact: true }).count() === 0, 'The refreshed verified report still offers a review action.');
    return { cleanOnLoad: true, failedSavePreservesChoice: true, cleanOnSave: true, scopedPdfLinks: true, recoverableConflict: true };
  } finally {
    await page.unroute('**/*', mock);
  }
}
