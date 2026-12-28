/* One visibility policy per assigned supervisor. Report review state is separate. */
(() => {
  'use strict';
  function initialize(state,students){
    if(!state.reportVisibility||typeof state.reportVisibility!=='object'||Array.isArray(state.reportVisibility))state.reportVisibility={};
    for(const s of students){
      if(!s.supervisor||typeof state.reportVisibility[s.supervisor]==='boolean')continue;
      // Preserve privacy when migrating mixed per-week locks: any hidden report
      // starts the supervisor-wide policy in restricted mode.
      state.reportVisibility[s.supervisor]=students.filter(p=>p.supervisor===s.supervisor).some(p=>(state.plans[p.id]||[]).some(w=>w.locked));
    }
  }
  function restricted(state,students,id){
    const supervisor=students.find(s=>s.id===id)?.supervisor;
    if(supervisor&&typeof state.reportVisibility?.[supervisor]==='boolean')return state.reportVisibility[supervisor];
    return (state.plans[id]||[]).some(w=>w.locked);
  }
  function set(state,supervisor,value){
    if(typeof supervisor!=='string'||!supervisor||typeof value!=='boolean')return false;
    state.reportVisibility ||= {};state.reportVisibility[supervisor]=value;return true;
  }
  function mountSupervisor(C, api, panel) {
    const {E, A, select} = C;
    const policy = select('Student report visibility', [
      ['', 'Choose visibility'], ['visible', 'Show reports'], ['restricted', 'Hide report details']
    ], '');
    policy.input.id = 'supervisorReportVisibility';
    const save = E('button', 'Apply visibility', 'cycle-button is-primary');
    save.type = 'submit';
    save.disabled = policy.input.disabled = true;
    const message = E('p', 'Loading the current setting.', 'cycle-muted');
    message.setAttribute('role', 'status');
    const error = E('p', '', 'cycle-form-error');
    error.setAttribute('role', 'alert');
    const form = A(E('form', null, 'cycle-form'), message, policy.wrap, save, error);
    const scope = E('p', 'Applies to all your students and every week. Plans and verified totals always stay visible.', 'cycle-muted');
    panel.append(A(E('section', null, 'report-visibility'), E('h2', 'What students can see'), form, scope));
    api.get('/api/supervisor/report-visibility').then(current => {
      policy.input.value = current.restricted ? 'restricted' : 'visible';
      message.textContent = current.restricted ? 'Report details are currently hidden from students.' : 'Weekly reports are currently visible to students.';
    }).catch(() => {
      message.textContent = 'Current setting unavailable. Choose the policy to apply.';
    }).finally(() => {
      save.disabled = policy.input.disabled = false;
      window.BridgewayUX?.remember(form);
    });
    form.addEventListener('submit', async event => {
      event.preventDefault();
      if (save.disabled) return;
      if (!policy.input.value) {
        error.textContent = 'Choose what students can see.';
        return;
      }
      const restricted = policy.input.value === 'restricted';
      save.disabled = policy.input.disabled = true;
      error.textContent = '';
      let saved = false;
      try {
        await api.put('/api/supervisor/report-visibility', {restricted});
        saved = true;
        message.textContent = restricted
          ? 'Company feedback, objective results, review notes, and weekly report statuses are hidden.'
          : 'Weekly reports are visible to students.';
      } catch (failure) {
        error.textContent = failure.message;
      } finally {
        save.disabled = policy.input.disabled = false;
        if (saved) window.BridgewayUX?.remember(form);
      }
    });
  }
  window.BridgewayReportVisibility={initialize,restricted,set,mountSupervisor};
})();
