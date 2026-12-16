/* Browser-local attendance adapter. Replace this store with authenticated API calls for cross-device use. */
(() => {
  'use strict';
  const PREFIX='BRIDGEWAY-ATTENDANCE:1:',TTL=120000;
  const day=timestamp=>new Intl.DateTimeFormat('en-CA',{timeZone:'Asia/Amman',year:'numeric',month:'2-digit',day:'2-digit'}).format(new Date(timestamp));
  function createStore({state,students,viewer,persist,now=()=>Date.now(),uuid=()=>crypto.randomUUID()}){
    const data=()=>state().attendance||{version:1,sessions:[],records:[]};
    const person=id=>students().find(s=>s.id===id);
    const placement=id=>(state().histories||[]).find(h=>h.student===id);
    const account=()=>viewer();
    const company=()=>account().startsWith('company:')?account().slice(8):null;
    function visible(record){const s=person(record.student);return account()==='student:'+record.student||account()==='company:'+record.company||!!s&&(account()==='admin:'+s.college||account()==='supervisor:ahmad'&&s.supervisor==='Dr. Ahmad S.');}
    function active(id){const s=person(id),p=placement(id);if(!s||!p||p.status!=='Active')throw Error('Attendance requires an active internship placement.');return {s,p};}
    function transact(label,fn){const before=structuredClone(state().attendance);state().attendance=structuredClone(data());try{const result=fn(state().attendance);if(persist(label)===false)throw Error('Attendance could not be saved in this browser. Please retry.');return result;}catch(error){if(before)state().attendance=before;else delete state().attendance;throw error;}}
    const roster=()=>students().filter(s=>{const p=placement(s.id);return p?.status==='Active'&&(company()?p.company===company():account()==='student:'+s.id||account()==='admin:'+s.college||account()==='supervisor:ahmad'&&s.supervisor==='Dr. Ahmad S.');});
    const records=()=>data().records.filter(visible).map(r=>structuredClone(r));
    function issue({kind,action,studentIds=[]}){
      if(!company())throw Error('Only the host company can issue attendance codes.');
      if(!['individual','shared'].includes(kind)||!['checkIn','checkOut'].includes(action))throw Error('Choose a valid attendance action.');
      const ids=[...new Set(studentIds)];if(kind==='individual'&&(!ids.length||ids.length>200))throw Error('Select at least one active intern.');
      if(kind==='shared'&&!roster().length)throw Error('No active interns are available for attendance.');
      const selected=kind==='individual'?ids.map(id=>{const {p}=active(id);if(p.company!==company())throw Error('Select only interns placed at your company.');const r=data().records.find(r=>r.placement===p.id&&r.date===day(now()));if(action==='checkIn'&&r?.checkInAt)throw Error(person(id).name+' has already checked in today.');if(action==='checkOut'&&(!r?.checkInAt||r.checkOutAt))throw Error(person(id).name+' needs an open check-in before check-out.');return {student:id,placement:p.id};}):[{}];
      return transact('Attendance QR issued',d=>selected.map(item=>{for(const old of d.sessions)if(old.company===company()&&old.kind===kind&&old.action===action&&old.student===item.student&&old.status==='open')old.status='replaced';const session={id:uuid(),kind,action,...item,company:company(),date:day(now()),issuedAt:now(),expiresAt:now()+TTL,status:'open'};d.sessions.push(session);return structuredClone(session);}));
    }
    function sessions(){return data().sessions.filter(s=>company()?s.company===company():account()==='student:'+s.student&&placement(s.student)?.id===s.placement).map(s=>structuredClone(s));}
    function redeem(token){
      if(typeof token!=='string'||!token.startsWith(PREFIX)||token.length>200)throw Error('This is not a Bridgeway attendance QR.');
      const session=data().sessions.find(s=>s.id===token.slice(PREFIX.length));
      if(!session)throw Error('This code is unavailable in this browser. Attendance between devices needs the connected attendance service.');
      if(session.status!=='open')throw Error(session.status==='consumed'?'This code has already been used.':'This attendance code has been closed or replaced.');
      if(session.expiresAt<=now()||session.date!==day(now()))throw Error('This QR has expired. Ask the company to issue a new code.');
      let id;if(session.kind==='individual'){if(company()!==session.company)throw Error('Only the issuing company can scan this student code.');id=session.student;}else{if(!account().startsWith('student:'))throw Error('Scan a shared company code from your student attendance page.');id=account().slice(8);}
      const {p}=active(id);if(p.company!==session.company||session.kind==='individual'&&p.id!==session.placement)throw Error('This code does not belong to the student’s current placement.');
      const existing=data().records.find(r=>r.placement===p.id&&r.date===session.date);
      if(session.action==='checkIn'&&existing?.checkInAt)throw Error('Attendance already includes a check-in for today.');
      if(session.action==='checkOut'&&(!existing?.checkInAt||existing.checkOutAt))throw Error(existing?.checkOutAt?'Check-out has already been recorded.':'Check in before recording a check-out.');
      return transact('Attendance '+(session.action==='checkIn'?'check-in':'check-out')+' recorded in this browser',d=>{let record=d.records.find(r=>r.placement===p.id&&r.date===session.date);if(!record){record={id:uuid(),student:id,placement:p.id,company:p.company,college:person(id).college,date:session.date,status:'Present',checkInAt:null,checkOutAt:null,history:[],concerns:[]};d.records.push(record);}record[session.action==='checkIn'?'checkInAt':'checkOutAt']=now();record.status='Present';record.history.push({action:session.action,method:session.kind,actor:account(),at:now()});if(session.kind==='individual')d.sessions.find(s=>s.id===session.id).status='consumed';return structuredClone(record);});
    }
    function close(id){const s=data().sessions.find(s=>s.id===id);if(!s||company()!==s.company)throw Error('Only the issuing company can close this code.');return transact('Attendance code closed',d=>{d.sessions.find(s=>s.id===id).status='closed';});}
    function correct({student,date,status,reason}){
      const s=person(student),p=placement(student);if(!company()||!p||p.company!==company()||p.status!=='Active')throw Error('Only the current host company can record a correction.');
      if(!['Present','Absent','Excused'].includes(status)||!/^\d{4}-\d{2}-\d{2}$/.test(date)||!Number.isFinite(Date.parse(date))||new Date(date+'T00:00:00Z').toISOString().slice(0,10)!==date||date>day(now())||p.start&&date<p.start)throw Error('Choose a valid training date up to today and an attendance status.');
      if(!reason?.trim()||reason.trim().length>1000)throw Error('Add a correction reason of up to 1,000 characters.');
      return transact('Attendance correction recorded in this browser',d=>{let r=d.records.find(r=>r.placement===p.id&&r.date===date);if(!r){r={id:uuid(),student:s.id,placement:p.id,company:p.company,college:s.college,date,checkInAt:null,checkOutAt:null,status:'Not recorded',history:[],concerns:[]};d.records.push(r);}r.history.push({action:'correction',before:r.status,after:status,reason:reason.trim(),actor:account(),at:now()});r.status=status;r.concerns.forEach(c=>{if(!c.resolvedAt){c.resolvedAt=now();c.resolvedBy=account();}});return structuredClone(r);});
    }
    function concern(id,reason){const r=data().records.find(r=>r.id===id);if(!r||account()!=='student:'+r.student)throw Error('Choose one of your own attendance records.');if(!reason?.trim()||reason.trim().length>1000)throw Error('Explain the attendance mistake in up to 1,000 characters.');if(r.concerns.some(c=>!c.resolvedAt))throw Error('This record already has an open correction request.');return transact('Attendance correction request saved in this browser',d=>{d.records.find(r=>r.id===id).concerns.push({id:uuid(),reason:reason.trim(),at:now(),actor:account()});});}
    return {roster,records,sessions,issue,redeem,close,correct,concern,token:s=>PREFIX+s.id,today:()=>day(now()),now};
  }
  window.BridgewayAttendance={createStore,TTL,PREFIX};
})();
