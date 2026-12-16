/* Academic meeting domain, using the existing browser-local workspace adapter. */
(() => {
  'use strict';
  const ACTIVE=['Requested','Confirmed','Reschedule requested'];
  function zoomUrl(value){if(String(value).length>2048)return '';try{const u=new URL(String(value).trim());if(u.protocol!=='https:'||u.username||u.password||u.port||!(u.hostname==='zoom.us'||u.hostname.endsWith('.zoom.us'))||!/^\/(j|my|wc)\/[A-Za-z0-9]/.test(u.pathname))return '';return u.href;}catch{return '';}}
  function timestamp(value){if(typeof value!=='string'||!/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}$/.test(value))return NaN;const t=Date.parse(value+'+03:00');return Number.isFinite(t)&&new Date(t+10800000).toISOString().slice(0,16)===value?t:NaN;}
  function createStore({state,students,viewer,persist,now=()=>Date.now(),uuid=()=>crypto.randomUUID(),supervisor=actor=>actor==='supervisor:ahmad'?{name:'Dr. Ahmad S.',college:'college-1'}:null}){
    const data=()=>state().supervisorMeetings||{version:1,records:[]},student=id=>students().find(s=>s.id===id),identity=()=>viewer();
    const assigned=(id,owner=identity())=>{const s=student(id),sup=supervisor(owner);return !!s&&!!sup&&s.supervisor===sup.name&&s.college===sup.college;};
    const current=m=>assigned(m.student,m.supervisor);
    const roster=()=>students().filter(s=>assigned(s.id)).map(s=>({...s}));
    const records=()=>data().records.filter(m=>m.supervisor===identity()||identity()==='student:'+m.student).map(m=>structuredClone(m));
    function transaction(label,fn){const before=structuredClone(state().supervisorMeetings);state().supervisorMeetings=structuredClone(data());try{const result=fn(state().supervisorMeetings);if(persist(label)===false)throw Error('The meeting change could not be saved in this browser. Your entries are still available.');return result;}catch(e){if(before)state().supervisorMeetings=before;else delete state().supervisorMeetings;throw e;}}
    function input(details,owner,except){
      if(!assigned(details.student,owner))throw Error('Choose a student currently assigned to you in your college.');
      const title=String(details.title||'').trim(),date=details.date,duration=Number(details.duration),url=zoomUrl(details.url),agenda=String(details.agenda||'').trim(),start=timestamp(date);
      if(!title||title.length>120)throw Error('Add a meeting title of up to 120 characters.');
      if(!Number.isFinite(start)||start<=now())throw Error('Choose a future date and time in Amman time.');
      if(![15,30,45,60,90].includes(duration))throw Error('Choose a meeting duration.');
      if(!url)throw Error('Paste a valid HTTPS Zoom meeting link, such as https://your-college.zoom.us/j/123456789.');
      if(agenda.length>2000)throw Error('Keep the agenda within 2,000 characters.');
      const overlap=data().records.some(m=>m.id!==except&&ACTIVE.includes(m.status)&&current(m)&&(m.supervisor===owner||m.student===details.student)&&start<timestamp(m.date)+m.duration*60000&&start+duration*60000>timestamp(m.date));
      if(overlap)throw Error('This time overlaps another meeting. Choose a different time.');
      return {student:details.student,title,date,duration,url,agenda};
    }
    const event=(action,extra={})=>({action,actor:identity(),at:now(),...extra});
    function owned(id){const m=data().records.find(m=>m.id===id);if(!m||m.supervisor!==identity()||!current(m))throw Error('Only the currently assigned academic supervisor can manage this request.');if(!ACTIVE.includes(m.status))throw Error('This meeting is closed and read-only.');return m;}
    function create(details){const owner=identity(),sup=supervisor(owner);if(!sup)throw Error('Only an academic supervisor can request a meeting.');const values=input(details,owner);return transaction('Supervisor Zoom request saved in this browser',d=>{const m={id:uuid(),...values,supervisor:owner,supervisorName:sup.name,college:sup.college,status:'Requested',revision:1,response:null,createdAt:now(),updatedAt:now(),history:[event('Requested')]};d.records.push(m);return structuredClone(m);});}
    function update(id,details){const old=owned(id);if(details.student!==old.student)throw Error('A meeting request cannot be transferred to another student.');const values=input(details,old.supervisor,id);return transaction('Updated Zoom request saved in this browser',d=>{const m=d.records.find(m=>m.id===id);m.history.push(event('Rescheduled',{previous:{title:m.title,date:m.date,duration:m.duration,url:m.url,agenda:m.agenda,status:m.status,response:m.response}}));Object.assign(m,values,{status:'Requested',response:null,revision:m.revision+1,updatedAt:now()});return structuredClone(m);});}
    function respond(id,response,{note='',alternative=''}={}){const m=data().records.find(m=>m.id===id);if(!m||identity()!=='student:'+m.student||!current(m)||!ACTIVE.includes(m.status))throw Error('This meeting request is not available for your response.');if(!['Confirmed','Reschedule requested'].includes(response))throw Error('Choose a valid meeting response.');
      if(response==='Confirmed'&&(m.status!=='Requested'||timestamp(m.date)<=now()))throw Error('This time cannot be confirmed. Ask your supervisor for another time.');
      if(response==='Reschedule requested'&&m.status==='Reschedule requested')throw Error('You have already requested another time.');
      note=String(note).trim();if(response==='Reschedule requested'&&(!note||note.length>1000))throw Error('Explain your availability in up to 1,000 characters.');
      if(alternative&&(!Number.isFinite(timestamp(alternative))||timestamp(alternative)<=now()))throw Error('Suggest a future time in Amman time.');
      return transaction('Meeting response saved in this browser',d=>{const record=d.records.find(r=>r.id===id);record.status=response;record.response=response==='Confirmed'?null:{note,alternative};record.updatedAt=now();record.history.push(event(response,{note:response==='Confirmed'?'':note,alternative:response==='Confirmed'?'':alternative}));return structuredClone(record);});
    }
    function cancel(id,reason){owned(id);reason=String(reason||'').trim();if(!reason||reason.length>1000)throw Error('Add a cancellation reason of up to 1,000 characters.');return transaction('Meeting cancellation saved in this browser',d=>{const m=d.records.find(m=>m.id===id);m.status='Cancelled';m.updatedAt=now();m.history.push(event('Cancelled',{reason}));return structuredClone(m);});}
    function complete(id){const m=owned(id);if(m.status!=='Confirmed'||timestamp(m.date)+m.duration*60000>now())throw Error('A confirmed meeting can be marked completed after its scheduled end.');return transaction('Meeting completion saved in this browser',d=>{const record=d.records.find(r=>r.id===id);record.status='Completed';record.updatedAt=now();record.history.push(event('Completed'));return structuredClone(record);});}
    return {roster,records,create,update,respond,cancel,complete,current,now};
  }
  function meetingEntries({academic=[],applications=[],student=null,org=id=>id,current=()=>true}){
    const entries=academic.filter(m=>!student||m.student===student).map(m=>({id:'academic:'+m.id,kind:'Academic meetings',record:m,title:m.title,person:m.supervisorName,start:timestamp(m.date),end:timestamp(m.date)+m.duration*60000,active:ACTIVE.includes(m.status)&&current(m)}));
    if(student)for(const application of applications){const m=application.interview;if(application.student!==student||!m)continue;const start=timestamp(m.date);if(!Number.isFinite(start))continue;entries.push({id:'interview:'+application.id,kind:'Company interviews',application,record:m,title:application.title||'Company interview',person:org(application.company),start,end:start+Number(m.duration||0)*60000,active:application.status==='Pending'&&!['Cancelled','Declined','Completed'].includes(m.status)});}
    return entries;
  }
  window.BridgewaySupervisorMeetings={createStore,zoomUrl,timestamp,ACTIVE,meetingEntries};
})();
