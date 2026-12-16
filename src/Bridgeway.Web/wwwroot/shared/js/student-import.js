/* Preview a CSV/XLSX file before creating student accounts. */
(() => {
  'use strict';
  const columns=['name','studentId','email','phone','faculty','department','year','gpa','supervisor'];
  function normalizeHeader(value){
    const normalized=String(value).replace(/^\uFEFF/,'').trim().toLowerCase().replace(/[^a-z0-9]/g,'');
    const aliases={fullname:'name',studentid:'studentId',institutionalemail:'email',phonenumber:'phone',facultycollege:'faculty',departmentmajor:'department',yearofstudy:'year',cumulativegpa:'gpa',academicsupervisor:'supervisor'};
    return aliases[normalized]||columns.find(column=>column.toLowerCase()===normalized)||String(value).trim();
  }
  function validate(rows){
    const seenIds=new Set(),seenEmails=new Set();
    return rows.map((row,index)=>{
      const value=Object.fromEntries(columns.map(key=>[key,String(row[key]??'').trim()])),errors=[];
      for(const key of columns.filter(k=>k!=='supervisor'))if(!value[key])errors.push(`${key} is required`);
      if(Object.values(value).some(v=>v.length>160))errors.push('Fields must be 160 characters or fewer');
      if(!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(value.email))errors.push('Invalid email');
      if(!/^[+()0-9 .-]{7,30}$/.test(value.phone))errors.push('Invalid phone');
      if(!['1','2','3','4','5','6','Graduate'].includes(value.year))errors.push('Year must be 1–6 or Graduate');
      if(!value.gpa||!Number.isFinite(Number(value.gpa))||Number(value.gpa)<0||Number(value.gpa)>4)errors.push('GPA must be between 0 and 4');
      const email=value.email.toLowerCase();
      if(seenIds.has(value.studentId))errors.push('Duplicate student ID');
      if(seenEmails.has(email))errors.push('Duplicate email');
      seenIds.add(value.studentId);seenEmails.add(email);return {row:index+2,value,errors};
    });
  }
  function open(){
    const C=window.BridgewayCycle,directory=window.BridgewayCollegeDirectory;
    if(!directory)return;
    const {E,A,B}=C,body=E('div'),input=C.field('Student file · CSV or Excel (.xlsx), up to 2 MB','','file');input.input.accept='.csv,.xlsx';
    const minimum = Number(document.documentElement.dataset.passwordMinimum || 12);
    // With Clerk every student gets an invitation email and picks their own password, so there is no batch password.
    const invites=document.documentElement.dataset.accountInvitations==='true';
    const password=C.field('Temporary password for this batch','','password');
    password.input.required=!invites;
    password.input.minLength=minimum;
    password.input.autocomplete='new-password';
    password.input.dataset.credential='true';
    const passwordNote=E('p',invites?'Clerk will email each student an invitation. Students open the link and choose their own password.':`Use at least ${minimum} characters. Every student must replace this password at first sign-in.`,'cycle-muted');
    passwordNote.id='student-import-password-note';
    password.input.setAttribute('aria-describedby',passwordNote.id);
    const intro=E('p','Review the file before creating accounts. Students start with Active accounts.','cycle-muted');
    const error=E('p','','journey-import-error');error.setAttribute('role','alert');
    const preview=E('div',null,'journey-import-preview'),status=E('p','No file selected.');status.setAttribute('role','status');
    let checked=[],busy=false,fileVersion=0;

    function renderPreview(problems=[]){
      const table=E('table'),caption=E('caption','Student import validation'),thead=E('thead'),heading=E('tr'),tbody=E('tbody');
      for(const text of ['Row','Student','Student ID','Email','Validation']){
        const th=E('th',text);th.scope='col';heading.append(th);
      }
      const errorsByRow=new Map();
      for(const {row,message} of problems){
        if(!errorsByRow.has(row))errorsByRow.set(row,[]);
        errorsByRow.get(row).push(message);
      }
      let invalid=0;
      for(const record of checked){
        const errors=[...record.errors,...(errorsByRow.get(record.row)||[])];
        const row=E('tr');
        for(const value of [record.row,record.value.name,record.value.studentId,record.value.email,errors.join(' ')||'Ready']){
          row.append(E('td',String(value)));
        }
        if(errors.length){row.className='journey-import-error';invalid++;}
        tbody.append(row);
      }
      thead.append(heading);
      table.append(caption,thead,tbody);
      preview.replaceChildren(table);
      status.textContent=checked.length+' '+(checked.length===1?'student':'students')+' · '+(checked.length-invalid)+' ready · '+invalid+' with errors';
    }

    const confirm=B('Import students',async()=>{
      if(busy||!checked.length||checked.some(record=>record.errors.length))return;
      error.textContent='';
      if(!invites&&password.input.value.length<minimum){
        error.textContent=`Use at least ${minimum} characters for the temporary password.`;
        password.input.focus();
        return;
      }
      busy=confirm.disabled=true;
      try{
        const approved=await window.BridgewayUX.confirmAction({
          title:'Import these students?',
          message:'Create '+checked.length+' Active student accounts for your college?'+(invites?' Clerk will email each student an invitation.':''),
          action:'Import students'
        });
        if(!approved)return;
        const rows=checked.map(({value})=>({
          fullName:value.name,studentNumber:value.studentId,email:value.email,phone:value.phone,
          faculty:value.faculty,department:value.department,studyYear:value.year,gpa:Number(value.gpa),supervisor:value.supervisor
        }));
        const close=d.querySelector('header button');
        close.disabled=input.input.disabled=password.input.disabled=true;
        let result;
        try{
          result=await window.BridgewayApi.post(directory.collegePath()+'/students/import',{
            temporaryPassword:invites?null:password.input.value,rows
          });
        }finally{
          password.input.value='';
          close.disabled=input.input.disabled=password.input.disabled=false;
        }
        if(result?.created!==rows.length)throw new Error('The server did not confirm the student import. Reload the directory before retrying.');
        d.close();
        C.say(result.created+' '+(result.created===1?'student imported.':'students imported.')+(invites?' Clerk is sending their invitations.':''));
        await directory.refresh();
      }catch(failure){
        error.textContent=failure.message;
        renderPreview(failure.details?.problems||[]);
      }finally{
        busy=confirm.disabled=false;
      }
    },true);confirm.disabled=true;confirm.dataset.confirmation='custom';
    const template=B('Download CSV template',()=>{const url=URL.createObjectURL(new Blob([columns.join(',')+'\r\n'],{type:'text/csv;charset=utf-8'})),a=E('a');a.href=url;a.download='Bridgeway-student-import.csv';a.click();setTimeout(()=>URL.revokeObjectURL(url),1000);});
    body.append(intro,E('p','Required columns: '+columns.filter(c=>c!=='supervisor').join(', ')+'. The optional supervisor column accepts an email address or full name. Template headers and readable labels such as Full name and Student ID are accepted. Up to 500 students.'),input.wrap,...(invites?[]:[password.wrap]),passwordNote,status,error,preview,A(E('div',null,'journey-import-actions'),template,confirm));
    const d=C.dialog('Import students',body);
    d.addEventListener('cancel',event=>{if(busy)event.preventDefault();});
    d.addEventListener('close',()=>{password.input.value='';},{once:true});
    input.input.addEventListener('change',async()=>{
      const version=++fileVersion;
      checked=[];confirm.disabled=true;preview.replaceChildren();error.textContent='';
      const file=input.input.files[0];
      status.textContent=file?'Reading and validating your student file?':'No file selected.';
      if(!file)return;
      try{
        if(!/\.(csv|xlsx)$/i.test(file.name)||!file.size||file.size>2*1024*1024)throw new Error('Choose a non-empty CSV or XLSX up to 2 MB.');
        const book=XLSX.read(await file.arrayBuffer(),{type:'array',cellFormula:false,sheetRows:502}),sheet=book.Sheets[book.SheetNames[0]],rows=XLSX.utils.sheet_to_json(sheet,{header:1,raw:false,defval:'',blankrows:false});
        const headers=(rows.shift()||[]).map(normalizeHeader);
        if(new Set(headers).size!==headers.length||columns.filter(c=>c!=='supervisor').some(c=>!headers.includes(c)))throw new Error('Use the template column names without duplicate headers.');
        if(!rows.length||rows.length>500)throw new Error('Choose a file containing 1–500 student rows.');
        if(version!==fileVersion||!d.open)return;
        checked=validate(rows.map(row=>Object.fromEntries(headers.map((key,i)=>[key,row[i]||'']))));
        renderPreview();
        confirm.disabled=checked.some(record=>record.errors.length);
      }catch(failure){
        if(version!==fileVersion||!d.open)return;
        status.textContent='File could not be imported.';
        error.textContent=failure.message;
      }
    });
  }
  window.BridgewayStudentImport={validate,open,normalizeHeader};
  document.addEventListener('DOMContentLoaded',()=>{
    const root=document.getElementById('tab-students');if(!root)return;
    const button=window.BridgewayCycle.B('Import students',open);button.id='importStudentsButton';const add=root.querySelector('.bw-card-panel-header [data-open-modal="registerStudentModal"]');if(add)add.after(button);else root.prepend(button);
  });
})();
