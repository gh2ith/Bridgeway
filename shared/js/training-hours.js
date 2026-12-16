/* Placement schedules allocate credit. Only supervisor report approval verifies it. */
(() => {
  'use strict';
  const WEEKS=8, WEEKLY=15, TOTAL=WEEKS*WEEKLY;
  const allocated=w=>Math.max(0,Number(w.hours)||0);
  const total=plan=>(plan||[]).reduce((sum,w)=>sum+allocated(w),0);
  const verified=plan=>(plan||[]).reduce((sum,w)=>sum+(w.status==='verified'?allocated(w):0),0);
  // A revision follows an earlier submission; it must not relock later work.
  // Keep existing submitted/verified records accessible, including legacy plans.
  const weekOpen=(plan,index)=>!!plan?.[index]&&(index===0||['submitted','verified','revision'].includes(plan[index].status)||!!plan[index-1]?.endedAt||['submitted','verified','revision'].includes(plan[index-1]?.status));
  const unfinishedTasks=week=>(week.tasks||[]).filter(task=>!task.removedAt&&task.submissions?.at(-1)?.review?.outcome!=='Completed');
  const evaluationReady=plan=>Array.isArray(plan)&&plan.length>0&&plan.every(w=>allocated(w)>0&&w.status==='verified'&&!unfinishedTasks(w).length)&&verified(plan)===total(plan);
  function focusWeek(plan,after){
    if(Number.isInteger(after))return Math.min(Math.max(0,(plan||[]).length-1),Math.max(0,after+1));
    const weeks=plan||[],unfinished=weeks.findIndex(w=>w.status!=='verified');
    return unfinished>=0?unfinished:Math.max(0,weeks.length-1);
  }
  function migrate(state){
    if(state.trainingHoursVersion>=3)return false;
    Object.values(state.plans||{}).forEach(plan=>plan.forEach(w=>{
      if(!Number.isFinite(Number(w.hours))||Number(w.hours)<=0)w.hours=WEEKLY;
    }));
    // Keep archived placements and previously issued certificates intact.
    state.trainingHoursVersion=3;
    return true;
  }
  function transition(week,action,actor,notes,persist,plan){
    const before=structuredClone(week),at=new Date().toISOString();
    if(action==='submit'){
      plan||=Object.values(workspace?.plans||{}).find(p=>p.includes(week));
      if(plan&&!weekOpen(plan,plan.indexOf(week)))throw new Error(`Submit Week ${plan.indexOf(week)} before starting this week.`);
      if(actor!=='company'||!['draft','revision'].includes(week.status))throw new Error('Only an unfinished company report can be submitted.');
      if(unfinishedTasks(week).length)throw new Error('Complete and review every active task for this week before submitting its report.');
      if(!String(notes||'').trim())throw new Error('Add weekly feedback before ending the week.');
      if(!allocated(week))throw new Error('This week needs a valid hour allocation.');
      week.notes=notes.trim();week.actualHours=allocated(week);week.status='submitted';week.endedAt=at;
    }else if(action==='verify'||action==='revise'){
      if(actor!=='supervisor'||week.status!=='submitted')throw new Error('Only a submitted report can be reviewed by its supervisor.');
      if(action==='verify'&&unfinishedTasks(week).length)throw new Error('This week still has unfinished tasks. Request a revision so the company can complete its task reviews before approval.');
      if(action==='revise'&&!String(notes||'').trim())throw new Error('Explain the required changes.');
      week.review=String(notes||'').trim();week.status=action==='verify'?'verified':'revision';
      if(action==='verify'){week.actualHours=allocated(week);week.verifiedAt=at;}
    }else throw new Error('Unknown report action.');
    week.updated=at;
    try{if(persist()===false)throw new Error('The report could not be saved. Your entries are still available; please retry.');}
    catch(error){for(const key of Object.keys(week))delete week[key];Object.assign(week,before);throw error;}
  }
  let workspace,partners;
  const schedule=l=>l.schedule||Array.from({length:8},(_,i)=>({title:l.syllabus?.[i]?.title||l.syllabus?.[i]||`Training week ${i+1}`,hours:15}));
  const requirement=college=>workspace.collegePrograms[college]||{hours:120,weeks:8,maxWeekly:0,version:1};
  const target=id=>workspace?.trainingAgreements?.[id]?.requirement.hours||total(workspace?.plans[id]);
  function eligibility(l,s,req=requirement(s.college)){
    const weeks=schedule(l),reasons=[];
    if(partners?.links?.some(link=>link.college===s.college&&link.company===l.company&&link.status!=='Active'))reasons.push('The partnership between your college and this company is paused. New applications are unavailable until it resumes.');
    if(!weeks.length||weeks.some(w=>!Number.isInteger(w.hours)||w.hours<1||w.hours>168))reasons.push('The company must provide a valid weekly schedule.');
    if(total(weeks)<req.hours)reasons.push(`${req.hours-total(weeks)} more planned hours required by your college.`);
    if(weeks.length<req.weeks)reasons.push(`${req.weeks-weeks.length} more training weeks required by your college.`);
    if(req.maxWeekly&&weeks.some(w=>w.hours>req.maxWeekly))reasons.push(`Your college allows at most ${req.maxWeekly} hours per week.`);
    return {ok:!reasons.length,reasons};
  }
  function configure(state,model){
    workspace=state;partners=model;state.collegePrograms||={};state.trainingAgreements||={};
    for(const s of model.students){
      if(!state.collegePrograms[s.college])state.collegePrograms[s.college]={hours:120,weeks:8,maxWeekly:0,version:1};
      if(state.plans[s.id]?.length&&!state.trainingAgreements[s.id])state.trainingAgreements[s.id]={requirement:{...requirement(s.college),hours:total(state.plans[s.id]),weeks:state.plans[s.id].length},schedule:structuredClone(state.plans[s.id].map(w=>({title:w.title,hours:w.hours}))),legacy:true};
    }
    for(const a of state.applications||[]){const s=model.students.find(s=>s.id===a.student),l=state.listings.find(l=>l.id===a.listing);if(s&&l){a.schedule||=structuredClone(schedule(l));a.requirement||=structuredClone(requirement(s.college));}}
  }
  function scheduleEditor(C,initial){
    const {E,A,B,field}=C,root=E('section',null,'cycle-section training-schedule-editor'),count=field('Training weeks',initial.length,'number'),weekly=field('Total planned hours',total(initial),'number'),rows=E('div',null,'training-schedule-rows'),summary=E('p','','cycle-muted');
    count.input.min=1;count.input.max=52;count.input.step=1;count.input.required=true;weekly.input.min=1;weekly.input.max=8736;weekly.input.step=1;
    let drafts=structuredClone(initial),fields=[];
    const capture=()=>fields.forEach((f,i)=>drafts[i]={title:f.title.input.value,hours:Number(f.hours.input.value)});
    const render=()=>{rows.replaceChildren();fields=Array.from({length:Number(count.input.value)},(_,i)=>{const w=drafts[i]||{title:`Training week ${i+1}`,hours:Math.max(1,Math.floor(Number(weekly.input.value)/Number(count.input.value)))||15},title=field(`Week ${i+1} title`,w.title),hours=field(`Week ${i+1} hours`,w.hours,'number');title.input.required=true;title.input.maxLength=160;hours.input.required=true;hours.input.min=1;hours.input.max=168;hours.input.step=1;rows.append(A(E('div',null,'cycle-plan-basics'),title.wrap,hours.wrap));return {title,hours};});update();};
    const update=()=>{summary.textContent=`${fields.length} weeks · ${fields.reduce((n,f)=>n+(Number(f.hours.input.value)||0),0)} planned hours`;};summary.setAttribute('role','status');
    count.input.addEventListener('change',()=>{if(!count.input.checkValidity()){count.input.reportValidity();return;}capture();render();});
    const distribute=B('Distribute hours across weeks',()=>{weekly.input.min=fields.length;if(!weekly.input.checkValidity()){weekly.input.reportValidity();return;}const base=Math.floor(Number(weekly.input.value)/fields.length),remainder=Number(weekly.input.value)%fields.length;if(base+(remainder?1:0)>168){weekly.input.setCustomValidity('Each week must have at most 168 hours.');weekly.input.reportValidity();return;}fields.forEach((f,i)=>f.hours.input.value=base+(i<remainder?1:0));capture();update();root.dispatchEvent(new Event('input',{bubbles:true}));});weekly.input.addEventListener('input',()=>weekly.input.setCustomValidity(''));
    root.append(E('h3','Training schedule'),E('p','Set the weeks and allocate hours. Students receive the full allocation only after each weekly report is approved.','cycle-muted'),A(E('div',null,'cycle-plan-basics'),count.wrap,weekly.wrap),distribute,summary,rows);rows.addEventListener('input',update);render();
    return {root,read:()=>{capture();return drafts.slice(0,fields.length);},valid:()=>count.input.checkValidity()&&fields.length===Number(count.input.value)&&fields.every(f=>f.title.input.checkValidity()&&f.title.input.value.trim()&&f.hours.input.checkValidity())};
  }
  function mount(C){
    if(document.body.dataset.portalRole!=='admin')return;
    const {E,A,B,field}=C,root=C.section('College training requirements','One training program applies to every student in your college. Changes apply to future applications; existing applications and placements keep their agreement.'),form=E('form',null,'cycle-form'),r=requirement('college-1'),hours=field('Required training hours',r.hours,'number'),weeks=field('Minimum training weeks',r.weeks,'number'),max=field('Maximum hours per week (0 means no limit)',r.maxWeekly,'number'),error=E('p','','cycle-form-error');
    for(const [f,min,limit]of [[hours,1,8736],[weeks,1,52],[max,0,168]]){f.input.min=min;f.input.max=limit;f.input.step=1;f.input.required=true;}
    const save=E('button','Save requirements','cycle-button is-primary');save.type='submit';error.setAttribute('role','alert');form.append(hours.wrap,weeks.wrap,max.wrap,error,save);root.append(form);
    const panel=E('section',null,'bw-tab-panel');panel.id='tab-training-program';panel.append(root);document.querySelector('.bw-main-content').append(panel);
    const nav=B('',()=>{document.querySelectorAll('.bw-tab-panel').forEach(p=>p.classList.toggle('is-active',p===panel));document.querySelectorAll('.bw-tab-btn[data-tab]').forEach(b=>b.classList.toggle('is-active',b===nav));history.replaceState(null,'','#tab-training-program');});nav.className='bw-masar-item bw-tab-btn';nav.dataset.tab=panel.id;nav.setAttribute('aria-label','Training requirements');const icon=E('i',null,'bi bi-calendar-check');icon.setAttribute('aria-hidden','true');nav.append(icon,E('span','Training requirements'));document.querySelector('.bw-masar-nav').append(nav);
    form.addEventListener('submit',ev=>{ev.preventDefault();const before=structuredClone(workspace.collegePrograms['college-1']);workspace.collegePrograms['college-1']={hours:Number(hours.input.value),weeks:Number(weeks.input.value),maxWeekly:Number(max.input.value),version:r.version+1,updated:new Date().toISOString()};if(C.commit('College training requirements updated')===false){workspace.collegePrograms['college-1']=before;error.textContent='Requirements could not be saved. Your entries are still available.';}else{error.textContent='';r.version++;window.BridgewayUX?.remember(form);}});
  }
  window.BridgewayTrainingHours={WEEKS,WEEKLY,TOTAL,allocated,total,verified,weekOpen,migrate,transition,focusWeek,unfinishedTasks,evaluationReady,configure,schedule,requirement,target,eligibility,scheduleEditor,mount};
})();
