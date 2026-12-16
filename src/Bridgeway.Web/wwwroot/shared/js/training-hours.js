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
  // Company schedule editor (post internship). One compact row per week: number, title, hours. The total field only feeds
  // "Distribute evenly"; the summary always shows the real sum of the weekly hours and flags a mismatch with that total.
  function scheduleEditor(C,initial){
    const {E,A,B,field}=C,root=E('section',null,'cycle-section training-schedule-editor');
    const count=field('Training weeks',initial.length,'number'),weekly=field('Total hours',total(initial)||'','number');
    count.wrap.classList.add('training-schedule-count');weekly.wrap.classList.add('training-schedule-total');
    count.input.min=1;count.input.max=52;count.input.step=1;count.input.required=true;count.input.inputMode='numeric';
    weekly.input.min=1;weekly.input.max=8736;weekly.input.step=1;weekly.input.inputMode='numeric';
    const rows=E('ol',null,'training-schedule-rows'),summary=E('div',null,'training-schedule-summary'),stats=E('p','','training-schedule-stats'),note=E('p','','training-schedule-note');
    summary.setAttribute('role','status');summary.append(stats,note);
    const head=E('div',null,'training-schedule-head');head.setAttribute('aria-hidden','true');head.append(E('span','Week'),E('span','Title'),E('span','Hours'));
    let drafts=structuredClone(initial),fields=[];
    const defaultTitle=i=>`Training week ${i+1}`;
    const capture=()=>fields.forEach((f,i)=>drafts[i]={title:f.title.value,hours:f.hours.value===''?'':Number(f.hours.value)});
    const row=(w,i)=>{
      const item=E('li',null,'training-schedule-row'),number=E('span',String(i+1),'training-schedule-number'),title=E('input'),hours=E('input'),unit=E('span','h','training-schedule-unit'),hoursWrap=E('span',null,'training-schedule-hours');
      number.setAttribute('aria-hidden','true');unit.setAttribute('aria-hidden','true');
      title.type='text';title.value=w.title||defaultTitle(i);title.required=true;title.maxLength=160;title.placeholder=defaultTitle(i);title.setAttribute('aria-label',`Week ${i+1} title`);
      hours.type='number';hours.value=w.hours??'';hours.required=true;hours.min=1;hours.max=168;hours.step=1;hours.inputMode='numeric';hours.setAttribute('aria-label',`Week ${i+1} hours`);
      hoursWrap.append(hours,unit);item.append(number,title,hoursWrap);rows.append(item);return {title,hours};
    };
    const render=()=>{
      rows.replaceChildren();
      const n=Number(count.input.value),even=Number(weekly.input.value)?Math.max(1,Math.floor(Number(weekly.input.value)/n)):'';
      fields=Array.from({length:n},(_,i)=>row(drafts[i]||{title:defaultTitle(i),hours:even},i));update();
    };
    const update=()=>{
      const sum=fields.reduce((s,f)=>s+(Number(f.hours.value)||0),0),target=Number(weekly.input.value)||0,n=fields.length;
      stats.replaceChildren(E('strong',`${n} ${n===1?'week':'weeks'}`),document.createTextNode(` · ${sum} hours`+(n&&sum?` · about ${Math.round(sum/n*10)/10} h a week`:'')));
      const gap=target-sum;
      note.textContent=!target||!gap?'':gap>0?`${gap} hours short of the ${target} total. Use Distribute evenly or adjust the weeks.`:`${-gap} hours over the ${target} total. Use Distribute evenly or adjust the weeks.`;
      summary.classList.toggle('has-gap',Boolean(target&&gap));
    };
    count.input.addEventListener('change',()=>{if(!count.input.checkValidity()){count.input.reportValidity();return;}capture();render();root.dispatchEvent(new Event('input',{bubbles:true}));});
    const distribute=B('Distribute evenly',()=>{
      weekly.input.min=fields.length;
      if(!weekly.input.value||!weekly.input.checkValidity()){if(!weekly.input.value)weekly.input.setCustomValidity('Enter the total hours to distribute.');weekly.input.reportValidity();return;}
      const all=Number(weekly.input.value),base=Math.floor(all/fields.length),remainder=all%fields.length;
      if(base+(remainder?1:0)>168){weekly.input.setCustomValidity('Each week must have at most 168 hours.');weekly.input.reportValidity();return;}
      fields.forEach((f,i)=>f.hours.value=base+(i<remainder?1:0));capture();update();root.dispatchEvent(new Event('input',{bubbles:true}));
    });
    distribute.classList.add('training-schedule-distribute');
    weekly.input.addEventListener('input',()=>{weekly.input.setCustomValidity('');update();});
    root.append(E('h3','Training schedule'),E('p','Set the weeks and the hours for each. Students receive a week\'s hours only after its weekly report is approved.','cycle-muted'),A(E('div',null,'training-schedule-controls'),count.wrap,weekly.wrap,distribute),summary,head,rows);
    rows.addEventListener('input',update);render();
    return {root,read:()=>{capture();return drafts.slice(0,fields.length);},valid:()=>count.input.checkValidity()&&fields.length===Number(count.input.value)&&fields.every(f=>f.title.checkValidity()&&f.title.value.trim()&&f.hours.checkValidity())};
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
