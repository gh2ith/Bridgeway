(() => {
  const form = document.querySelector('#advice');
  if (!form) return;
  const search = document.querySelector('#search');
  const priority = document.querySelector('#priority');
  const rows = [...form.querySelectorAll('.record')];
  function filter() {
    const query = search.value.trim().toLowerCase();
    let count = 0;
    for (const row of rows) {
      row.hidden = (priority.value && priority.value !== row.dataset.level) ||
        !row.querySelector('summary').textContent.toLowerCase().includes(query);
      if (!row.hidden) count++;
    }
    document.querySelector('#count').textContent = count + (count === 1 ? ' placement' : ' placements');
    document.querySelector('#empty').hidden = count > 0;
  }
  search.addEventListener('input', filter);
  priority.addEventListener('change', filter);
  document.querySelector('#reset').addEventListener('click', () => {
    search.value = priority.value = '';
    filter();
  });
  filter();
  form.addEventListener('submit', event => event.preventDefault());
  form.addEventListener('click', async event => {
    const button = event.target.closest('[data-advice]');
    if (!button || button.disabled) return;
    const output = button.parentElement.querySelector('.advice');
    const body = new FormData(form);
    body.set('placementId', button.dataset.advice);
    button.disabled = true;
    output.textContent = 'Preparing suggestions…';
    try {
      const result = await fetch(form.action, {method:'POST', body});
      if (result.status === 401) { location.assign('/session-expired'); return; }
      if (result.status === 403) { location.assign('/403'); return; }
      const data = await result.json();
      if (!result.ok || !data.advice) throw new Error(data.message || 'Please refresh and try again.');
      output.textContent = 'AI suggestions\n' + data.advice;
      button.textContent = 'Refresh AI suggestions';
    } catch (error) {
      output.textContent = error instanceof SyntaxError || error instanceof TypeError
        ? 'Could not load suggestions. Check your connection or refresh the page.' : error.message;
    } finally { button.disabled = false; }
  });
})();
