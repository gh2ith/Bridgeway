/* Academic Zoom requests, separate from company application interviews. */
document.addEventListener('DOMContentLoaded',()=>{
  'use strict';
  const C=window.BridgewayCycle,M=window.BridgewaySupervisorMeetings,role=document.body.dataset.portalRole;if(!C||!M||!['student','supervisor'].includes(role))return;
  const {E,A,field,select}=C,store=M.createStore({state:()=>C.state,students:()=>window.BridgewayPartners.students,viewer:C.identity,persist:C.commit});M.store=store;
  const B=(...args)=>{const button=C.B(...args);button.dataset.confirmation='custom';return button;};
  const localNote=role==='student'?'Meeting requests are kept in this browser. No invitation or notification is sent. Each meeting uses the link and format supplied by its organizer.':'Meeting requests are kept in this browser. No invitation or notification is sent. Zoom opens separately using the link supplied by the supervisor.';
  const format=value=>new Intl.DateTimeFormat('en-GB',{day:'numeric',month:'short',year:'numeric',hour:'2-digit',minute:'2-digit',timeZone:'Asia/Amman'}).format(new Date(M.timestamp(value)));
  const active=m=>M.ACTIVE.includes(m.status),end=m=>M.timestamp(m.date)+m.duration*60000;
  const icon=name=>{const i=E('i',null,'bi bi-'+name);i.setAttribute('aria-hidden','true');return i;};
  const errorField=()=>{const p=E('p','','supervisor-meeting-error');p.setAttribute('role','alert');return p;};
  const panel=E('section',null,'bw-tab-panel supervisor-meetings-panel');panel.id='tab-supervisor-meetings';document.querySelector('.bw-main-content').append(panel);
  const nav=B('',open);nav.className='bw-masar-item bw-tab-btn';nav.dataset.tab=panel.id;nav.dataset.studioTab=panel.id;nav.title='Zoom meetings';nav.setAttribute('aria-label','Zoom meetings');nav.append(icon('camera-video'),E('span','Zoom meetings'));const sidebar=document.querySelector('.bw-masar-nav'),anchor=sidebar.querySelector('[data-tab="tab-attendance"]')||sidebar.querySelector('[data-tab="tab-progress"],[data-tab="tab-reports"]');if(anchor)anchor.after(nav);else sidebar.append(nav);
  let query='',view='All meetings',meetingType='All types';
  function open(){document.querySelectorAll('.bw-tab-panel').forEach(p=>p.classList.toggle('is-active',p===panel));sidebar.querySelectorAll('[data-tab]').forEach(b=>{b.classList.toggle('is-active',b===nav);if(b===nav)b.setAttribute('aria-current','page');else b.removeAttribute('aria-current');});history.replaceState(null,'','#'+panel.id);const h=document.querySelector('.bw-main-content h1');if(h)h.textContent='Zoom meetings';render();window.scrollTo({top:0,behavior:'instant'});}
  const dialog=(title,body)=>{body.querySelectorAll('button').forEach(button=>button.dataset.confirmation='custom');const d=C.dialog(title,body);d.classList.add('supervisor-meeting-dialog');return d;};
  function request(studentId='',meeting=null){
    const roster=store.roster();if(!roster.length){C.say('Assign a student to your academic supervision before requesting a meeting.');return;}
    const body=E('form',null,'cycle-form'),student=select('Student', [['','Choose an assigned student'],...roster.map(s=>[s.id,`${s.name} · ${s.studentId}`])],meeting?.student||studentId),title=field('Meeting title',meeting?.title||''),date=field('Date and time (Amman)',meeting?.date||'','datetime-local'),duration=select('Duration',[[15,'15 minutes'],[30,'30 minutes'],[45,'45 minutes'],[60,'60 minutes'],[90,'90 minutes']],String(meeting?.duration||30)),url=field('Zoom meeting link',meeting?.url||'','url'),agenda=field('Agenda and preparation (optional)',meeting?.agenda||'','textarea'),error=errorField();
    for(const f of [student,title,date,url])f.input.required=true;student.input.disabled=!!meeting;title.input.maxLength=120;title.input.placeholder='e.g. Training progress review';agenda.input.maxLength=2000;url.input.maxLength=2048;url.input.placeholder='https://your-college.zoom.us/j/…';
    date.input.min=new Date(Date.now()+10800000+60000).toISOString().slice(0,16);
    const hint=E('p','Create the meeting in Zoom and paste its meeting link here. Bridgeway does not create a Zoom room.','supervisor-meeting-hint');url.wrap.append(hint);
    if(meeting?.response){body.append(E('p','Student availability','supervisor-meeting-response-label'),E('p',meeting.response.note));if(meeting.response.alternative)body.append(E('p','Suggested: '+format(meeting.response.alternative)+' (Amman)'));}
    body.append(student.wrap,title.wrap,A(E('div',null,'supervisor-meeting-pair'),date.wrap,duration.wrap),url.wrap,agenda.wrap,E('p',meeting?'Updating the details asks the student to confirm the revised meeting.':'The assigned student can confirm or request another time.','supervisor-meeting-hint'),E('p',localNote,'supervisor-meeting-local-note'),error);
    const save=E('button',meeting?'Save revised request':'Request Zoom meeting','cycle-button is-primary');save.type='submit';body.append(save);const d=dialog(meeting?'Revise Zoom meeting':'Request Zoom meeting',body);
    body.addEventListener('submit',ev=>{ev.preventDefault();error.textContent='';try{const values={student:student.input.value,title:title.input.value,date:date.input.value,duration:duration.input.value,url:url.input.value,agenda:agenda.input.value};meeting?store.update(meeting.id,values):store.create(values);body.dataset.committed='true';d.close();}catch(e){error.textContent=e.message;error.tabIndex=-1;error.focus();}});
  }
  M.request=request;
  function reschedule(m){const form=E('form',null,'cycle-form'),note=field('Your availability','','textarea'),alternative=field('Suggest a date and time (Amman, optional)','','datetime-local'),error=errorField(),save=E('button','Request another time','cycle-button is-primary');note.input.required=true;note.input.maxLength=1000;alternative.input.min=new Date(Date.now()+10800000+60000).toISOString().slice(0,16);save.type='submit';form.append(E('p',m.title),note.wrap,alternative.wrap,E('p','Your supervisor will propose a revised meeting for you to confirm.','supervisor-meeting-hint'),error,save);const d=dialog('Request another meeting time',form);form.addEventListener('submit',ev=>{ev.preventDefault();try{store.respond(m.id,'Reschedule requested',{note:note.input.value,alternative:alternative.input.value});form.dataset.committed='true';d.close();}catch(e){error.textContent=e.message;}});}
  function cancel(m){const form=E('form',null,'cycle-form'),reason=field('Reason for cancelling','','textarea'),error=errorField(),save=E('button','Cancel meeting','cycle-button is-primary');reason.input.required=true;reason.input.maxLength=1000;save.type='submit';form.append(E('p',m.title),E('p','The request will remain in meeting history. Training and applications stay unchanged.','supervisor-meeting-hint'),reason.wrap,error,save);const d=dialog('Cancel this meeting?',form);form.addEventListener('submit',ev=>{ev.preventDefault();try{store.cancel(m.id,reason.input.value);form.dataset.committed='true';d.close();}catch(e){error.textContent=e.message;}});}
  function meetingHistory(m){const body=E('div',null,'supervisor-meeting-history');body.append(E('h3',m.title));const list=E('ol');m.history.forEach(h=>{const who=h.actor===m.supervisor?m.supervisorName:C.student(m.student)?.name||'Student',item=E('li');item.append(E('strong',h.action),E('p',new Intl.DateTimeFormat('en-GB',{day:'numeric',month:'short',year:'numeric',hour:'2-digit',minute:'2-digit',timeZone:'Asia/Amman'}).format(new Date(h.at))+' (Amman) · '+who));if(h.reason||h.note)item.append(E('p',h.reason||h.note));if(h.alternative)item.append(E('p','Suggested time: '+format(h.alternative)));if(h.previous){item.append(E('p',`Previous schedule: ${format(h.previous.date)} · ${h.previous.duration} minutes`));if(h.previous.response?.note)item.append(E('p','Previous student response: '+h.previous.response.note));}list.append(item);});body.append(list);dialog('Meeting history',body);}
  function card(m){
    const node=E('article',null,'supervisor-meeting-card'),heading=E('header'),identity=E('div'),state=E('span',m.status,'supervisor-meeting-state');state.dataset.status=m.status;
    identity.append(E('h3',m.title),E('p',role==='supervisor'?C.student(m.student)?.name||'Student':m.supervisorName+' · Academic supervisor','supervisor-meeting-person'));heading.append(identity,state);node.append(heading);
    const facts=E('dl',null,'supervisor-meeting-facts');for(const [label,value]of [['When',format(m.date)],['Duration',`${m.duration} minutes`],['Time zone','Amman (UTC+3)']])facts.append(A(E('div'),E('dt',label),E('dd',value)));node.append(facts);
    if(m.agenda)node.append(E('p',m.agenda,'supervisor-meeting-agenda'));
    if(m.response){const response=E('div',null,'supervisor-meeting-response');response.append(E('strong',role==='supervisor'?'Student requested another time':'Your availability request'),E('p',m.response.note));if(m.response.alternative)response.append(E('p','Suggested: '+format(m.response.alternative)+' (Amman)'));node.append(response);}
    const current=store.current(m),passed=end(m)<store.now(),actions=E('div',null,'supervisor-meeting-actions'),error=errorField();node.append(error,actions);
    if(!current)node.append(E('p','The academic supervisor assignment has changed. This request is kept as read-only history.','supervisor-meeting-hint'));
    if(passed&&active(m))node.append(E('p','The scheduled time has passed. It does not automatically mark the meeting completed.','supervisor-meeting-hint'));
    const attempt=fn=>{try{fn();}catch(e){error.textContent=e.message;}};
    if(current&&active(m)){
      if(role==='student'){
        if(m.status==='Requested'&&M.timestamp(m.date)>store.now())actions.append(B('Confirm time',()=>attempt(()=>store.respond(m.id,'Confirmed')),true));
        if(m.status!=='Reschedule requested')actions.append(B('Request another time',()=>reschedule(m)));
      }else{
        actions.append(B(m.status==='Reschedule requested'?'Propose another time':'Change details',()=>request(m.student,m)),B('Cancel meeting',()=>cancel(m)));
        if(m.status==='Confirmed'&&end(m)<=store.now())actions.append(B('Mark completed',()=>{const body=E('div');body.append(E('p','Confirm that this meeting took place. This does not verify any training hours.'));const popup=dialog('Mark meeting completed?',body);body.append(B('Keep open',()=>popup.close()),B('Mark completed',()=>{try{store.complete(m.id);popup.close();}catch(e){body.append(E('p',e.message,'supervisor-meeting-error'));}},true));}));
      }
      if(m.status==='Confirmed'&&!passed&&M.zoomUrl(m.url)){
        const link=E('a',role==='student'?'Join Zoom meeting':'Open Zoom meeting','cycle-button is-primary');link.href=M.zoomUrl(m.url);link.target='_blank';link.rel='noopener noreferrer';link.append(icon('box-arrow-up-right'));link.setAttribute('aria-label',link.textContent+' (opens in a new tab)');actions.prepend(link);
      }
    }
    actions.append(B('View history',()=>meetingHistory(m)));return node;
  }
  function interviewCard(application){
    const root=C.interviews?.card(application,false);if(!root)return null;
    root.classList.add('supervisor-meeting-card','student-company-interview');root.dataset.applicationId=application.id;
    const title=C.state.listings.find(l=>l.id===application.listing)?.title||'Internship';root.querySelector('h3').textContent='Interview for '+title;
    const company=root.querySelector('header small');if(company)company.textContent=C.org(application.company)+' · Company interview';
    root.querySelector('.cycle-actions').append(B('View application',()=>{window.switchTab('tab-applications');window.scrollTo({top:0,behavior:'instant'});}));
    return root;
  }
  function render(){
    panel.replaceChildren();const head=E('header',null,'supervisor-meetings-heading'),intro=E('div');
    intro.append(E('h2',role==='student'?'Your meetings and interviews':'Meetings with assigned students'),E('p',role==='student'?'Review company interview and academic supervisor requests, confirm a time, or suggest another.':'Arrange a Zoom conversation about training progress, questions, or academic guidance.','supervisor-meeting-hint'));head.append(intro);
    if(role==='supervisor'){const create=B('Request Zoom meeting',()=>request(),true);create.disabled=!store.roster().length;head.append(create);}panel.append(head);
    const tools=E('div',null,'supervisor-meeting-toolbar'),search=field('Find a meeting',query,'search'),scope=select('Meeting view',['All meetings','Upcoming','History'],view),type=select('Meeting type',['All types','Academic meetings','Company interviews'],meetingType);
    search.input.placeholder=role==='supervisor'?'Title or student name':'Title, company or supervisor';tools.append(search.wrap,scope.wrap);if(role==='student'){tools.classList.add('has-meeting-types');tools.append(type.wrap);}panel.append(tools);
    const live=E('p','','supervisor-meeting-results');live.setAttribute('role','status');const list=E('div',null,'supervisor-meeting-list');panel.append(live,list);
    function draw(){
      list.replaceChildren();const applications=role==='student'?C.state.applications.map(a=>({...a,title:C.state.listings.find(l=>l.id===a.listing)?.title||'Company interview'})):[];
      const entries=M.meetingEntries({academic:store.records(),applications,student:role==='student'?C.identity().slice(8):null,org:C.org,current:store.current}).filter(entry=>(role!=='student'||meetingType==='All types'||entry.kind===meetingType)&&`${entry.title} ${role==='supervisor'?C.student(entry.record.student)?.name:entry.person}`.toLowerCase().includes(query.toLowerCase())).filter(entry=>view==='All meetings'||(view==='Upcoming'?entry.active&&entry.end>=store.now():!entry.active||entry.end<store.now())).sort((a,b)=>Number(b.active)-Number(a.active)||(a.active?a.start-b.start:b.start-a.start));
      live.textContent=`${entries.length} ${entries.length===1?'meeting':'meetings'}`;
      if(!entries.length){const empty=E('div',null,'supervisor-meeting-empty');empty.append(icon('camera-video'),E('h3',query?'No matching meetings':'No meetings here yet'),E('p',query?'Try another title or name.':role==='supervisor'?(store.roster().length?'Request a meeting with one of your assigned students.':'Your college must assign students to you before you can request meetings.'):'Company interviews and academic supervisor meetings will appear here.'));list.append(empty);}else for(const entry of entries){const node=entry.kind==='Company interviews'?interviewCard(C.state.applications.find(a=>a.id===entry.application.id)):card(entry.record);if(node)list.append(node);}
    }
    search.input.addEventListener('input',()=>{query=search.input.value;draw();});scope.input.addEventListener('change',()=>{view=scope.input.value;draw();});type.input.addEventListener('change',()=>{meetingType=type.input.value;draw();});draw();panel.append(E('p',localNote,'supervisor-meeting-local-note'));
  }
  render();document.addEventListener('bridgeway:cycle-change',ev=>{if(ev.detail?.stored!==false)render();});
  if(location.hash==='#'+panel.id)open();
  document.dispatchEvent(new Event('bridgeway:sidebar-views-ready'));
});
