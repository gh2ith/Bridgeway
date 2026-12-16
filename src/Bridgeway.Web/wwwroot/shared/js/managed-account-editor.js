/* Shared editor for administrator-owned accounts. */
(() => {
  'use strict';
  const E=(tag,text,cls)=>{const n=document.createElement(tag);if(text!=null)n.textContent=text;if(cls)n.className=cls;return n;};
  const labels={student:'student',supervisor:'supervisor',company:'company',college:'college administrator'};
  const roles={student:'Student',supervisor:'Academic supervisor',company:'Company administrator',college:'College administrator'};
  const field=(name,label,type='text',required=true,options)=>({name,label,type,required,options});
  function schema(type,editing=false){
    const person=['student','supervisor'].includes(type);
    return [
      {title:person?'Identity & contact':'Organization details',fields:person?[
        field('name','Full name'),...(type==='student'?[field('studentId','Student ID')]:editing?[field('staffId','Staff ID','text',false)]:[]),field('email','Institutional email','email'),field('phone','Phone number','tel')
      ]:[field('name',type==='company'?'Company name':'College / university name'),field('registrationId','Organization reference ID'),field('location','City'),field('address','Address'),field('phone','Organization phone','tel'),field('website','Website','url',false)]},
      {title:person?'Academic details':'Administrator details',fields:person?[
        field('faculty','Faculty / college'),field('department','Department / major'),
        ...(type==='student'?[field('year','Year of study','select',true,['1','2','3','4','5','6','Graduate']),field('gpa','Cumulative GPA / 4.00','number'),field('supervisor','Academic supervisor','select',false,supervisors())]:[field('title','Academic title','select',true,['Dr.','Prof.','Mr.','Ms.']),...(editing?[field('office','Office / room', 'text',false),field('officeHours','Office hours','text',false)]:[])])
      ]:[field('admin','Administrator full name'),field('email','Administrator login email','email'),field('adminPhone','Administrator phone','tel'),field('jobTitle','Administrator job title')]},
      {title:'Account access',fields:editing?[field('status',person?'Account status':'Administrator account status','select',true,['Active','Suspended'])]:[]}
    ];
  }
  function supervisors(){
    return window.BridgewayCollegeDirectory?.supervisorOptions()||[];
  }
  function personFields(account){
    return {
      name:account.fullName, studentId:account.studentNumber, staffId:account.staffNumber,
      email:account.email, phone:account.phone, faculty:account.faculty, department:account.department,
      year:account.studyYear, gpa:account.gpa, supervisor:account.supervisorId,
      title:account.academicTitle, office:account.office, officeHours:account.officeHours, status:account.status
    };
  }
  function details(type,values){
    const contact={fullName:values.name,email:values.email?.toLowerCase(),phone:values.phone||'',
      faculty:values.faculty,department:values.department};
    return type==='student'
      ? {...contact,studentNumber:values.studentId,studyYear:values.year,gpa:Number(values.gpa)}
      : {...contact,academicTitle:values.title,office:values.office||null,officeHours:values.officeHours||null};
  }
  function organizationFields(organization){
    const admin=organization.admin;
    return {
      name:organization.name,registrationId:organization.referenceCode,location:organization.city,
      address:organization.address,phone:organization.phone,website:organization.website,
      admin:admin?.fullName,email:admin?.email,adminPhone:admin?.phone,jobTitle:admin?.jobTitle,status:admin?.status
    };
  }
  function organizationDetails(values){
    return {name:values.name,city:values.location??'',address:values.address??'',phone:values.phone??'',website:values.website||null};
  }
  function administratorDetails(values){
    return {fullName:values.admin,email:values.email?.toLowerCase(),phone:values.adminPhone??'',jobTitle:values.jobTitle??''};
  }
  function open(type,existing=null,onSave,reloadOrganizations){
    const C=window.BridgewayCycle;if(!C)return;
    const person=type==='student'||type==='supervisor';
    if(document.querySelector('.managed-account-dialog[open]'))return;
    if(!person&&window.BridgewayApi?.user()?.role!=='PlatformAdmin')return;
    const directory=window.BridgewayCollegeDirectory;
    const seed=existing?(person?personFields(existing):organizationFields(existing)):{status:'Active'};
    let rowVersion=existing?.rowVersion;
    let savedDetails=person&&existing?JSON.stringify(details(type,seed)):null;
    let savedStatus=seed.status, savedSupervisor=seed.supervisor||null;
    let savedOrganization=!person&&existing?JSON.stringify(organizationDetails(seed)):null;
    let savedAdmin=existing?.admin?JSON.stringify(administratorDetails(seed)):null;
    let adminVersion=existing?.admin?.rowVersion;
    let stale=false,createdOrganizationId=null;
    const form=E('form',null,'managed-account-form'),intro=E('p',person?'Enter the details this person will use across Bridgeway.':'Manage organization and administrator details.','managed-account-intro');form.append(intro);
    const body=E('div',null,'managed-account-fields'),inputs=new Map();
    const missingAdmin=!person&&existing&&!existing.admin;
    schema(type,Boolean(existing)).forEach(group=>{
      const section=E('fieldset'),legend=E('legend',group.title),grid=E('div',null,'managed-account-grid');section.append(legend,grid);
      if(missingAdmin&&group.title==='Administrator details')grid.append(E('p','No administrator account is assigned.'));
      group.fields.forEach(f=>{
        if(missingAdmin&&group.title!=='Organization details')return;
        const wrap=E('div',null,'cycle-field'),id='managed-'+f.name,label=E('label',f.label+(f.required?' *':''));label.htmlFor=id;
        if(type==='supervisor'&&f.name==='name')wrap.classList.add('managed-field-wide');
        const input=E(f.type==='select'?'select':'input');input.id=id;input.name=f.name;input.required=f.required;
        if(f.type==='select'){
          if(!f.required){const blank=E('option',f.name==='supervisor'?'Unassigned':'Select');blank.value='';input.append(blank);}
          (f.options||[]).forEach(item=>{const [value,label]=Array.isArray(item)?item:[item,item];const option=E('option',label);option.value=value;input.append(option);});
          if(seed[f.name]&&![...input.options].some(option=>option.value===seed[f.name])){
            const label=f.name==='supervisor'?existing.supervisorName||'Current supervisor':seed[f.name];
            const option=E('option',label);option.value=seed[f.name];input.append(option);
          }
        }else{input.type=f.type;input.maxLength=person?160:({name:200,registrationId:40,location:100,address:300,website:300}[f.name]||160);if(f.name==='gpa'){input.min='0';input.max='4';input.step='.01';}if(f.type==='tel'){input.autocomplete='tel';input.maxLength=30;input.pattern='[+\\(\\)0-9 .\\-]{7,30}';input.title='Use 7–30 characters: digits, spaces, +, brackets or hyphens.';}}
        input.value=seed[f.name]??'';if(f.name==='staffId'||existing&&!person&&f.name==='registrationId')input.readOnly=true;inputs.set(f.name,input);wrap.append(label,input);grid.append(wrap);
      });body.append(section);
    });
    const access=body.lastElementChild.querySelector('.managed-account-grid'),role=E('div',null,'managed-account-role');role.append(E('span','Account role'),E('strong',roles[type]));access.append(role);
    const invites=document.documentElement.dataset.accountInvitations==='true';
    if(!existing&&invites){
      body.lastElementChild.append(E('p',`Clerk will email an invitation to the ${person?'institutional':'administrator login'} email. The person opens the link and chooses their own password. No temporary password is needed.`,'managed-account-access-note'));
    }else if(!existing){
      const minimum = Number(document.documentElement.dataset.passwordMinimum || 12);
      ['Temporary password','Confirm temporary password'].forEach((label,i)=>{
        const wrap=E('div',null,'cycle-field'),input=E('input'),lab=E('label',label+' *');input.type='password';input.id='managed-password-'+i;input.autocomplete='new-password';input.minLength=minimum;input.required=true;lab.htmlFor=input.id;
        const control=E('div',null,'managed-password-control'),toggle=E('button',null,'managed-password-toggle'),icon=E('i',null,'bi bi-eye');icon.setAttribute('aria-hidden','true');toggle.type='button';toggle.append(icon);toggle.setAttribute('aria-label',`Show ${label.toLowerCase()}`);toggle.setAttribute('aria-controls',input.id);toggle.setAttribute('aria-pressed','false');
        toggle.addEventListener('click',()=>{const visible=input.type==='password';input.type=visible?'text':'password';toggle.setAttribute('aria-pressed',String(visible));toggle.setAttribute('aria-label',`${visible?'Hide':'Show'} ${label.toLowerCase()}`);icon.className=visible?'bi bi-eye-slash':'bi bi-eye';});
        input.dataset.credential='true';control.append(input,toggle);wrap.append(lab,control);access.append(wrap);inputs.set(i?'confirmPassword':'password',input);
      });
      const note=E('p',`Use at least ${minimum} characters. The account holder must replace the temporary password at first sign-in.`,'managed-account-access-note');body.lastElementChild.append(note);
    }
    const error=E('p',null,'managed-account-error');error.setAttribute('role','alert');form.append(body,error);
    const invitedUser=person?existing:existing?.admin;
    if(existing&&invites&&invitedUser?.invitation)access.append(invitationPanel(invitedUser));
    const footer=E('footer',null,'managed-account-footer'),cancel=E('button','Cancel','cycle-button'),submit=E('button',existing?'Save changes':'Create account','cycle-button is-primary');cancel.type='button';submit.type='submit';footer.append(cancel,submit);form.append(footer);
    const modal=C.dialog(`${existing?'Edit':'Create'} ${labels[type]} account`,form);modal.classList.add('managed-account-dialog');cancel.addEventListener('click',()=>modal.querySelector('header button').click());
    inputs.get('confirmPassword')?.addEventListener('input',()=>inputs.get('confirmPassword').setCustomValidity(''));
    inputs.get('password')?.addEventListener('input',()=>inputs.get('confirmPassword').setCustomValidity(''));
    const clearPasswords=()=>form.querySelectorAll('[data-credential]').forEach(input=>input.value='');
    const showError=message=>{error.textContent=message;error.tabIndex=-1;error.focus();};
    let busy=false, requesting=false;
    modal.addEventListener('cancel',event=>{
      if(!requesting)return;
      event.preventDefault();
      if(!person)event.stopImmediatePropagation();
    },!person);

    // Sign-in setup for someone created by invitation: shows where it stands and offers resend or revoke.
    function invitationPanel(user){
      const panel=E('div',null,'managed-invitation'),line=E('p',null,'managed-invitation-state'),actions=E('div',null,'managed-invitation-actions');
      line.setAttribute('role','status');
      const resend=E('button',null,'cycle-button'),revoke=E('button','Revoke invitation','cycle-button');resend.type=revoke.type='button';
      const when=iso=>iso?new Date(iso).toLocaleDateString(undefined,{day:'numeric',month:'short',year:'numeric'}):'';
      let invitation=user.invitation;
      const paint=()=>{
        const state=invitation.state, sent=when(invitation.sentAt);
        line.replaceChildren(E('span','Sign-in setup'),E('strong',{Pending:'Invitation pending',Expired:'Invitation expired',Revoked:'Invitation revoked',Accepted:'Invitation accepted'}[state]||state));
        if(sent&&state!=='Accepted')line.append(E('small',(state==='Pending'?'Sent ':'Last sent ')+sent));
        resend.textContent=state==='Pending'?'Resend invitation':'Send new invitation';
        resend.hidden=state==='Accepted';revoke.hidden=state!=='Pending';actions.hidden=state==='Accepted';
      };
      async function act(kind){
        if(busy||requesting)return;
        const approved=await window.BridgewayUX.confirmAction(kind==='resend'
          ?{title:'Send a new invitation?',message:'Clerk will email a new link to '+user.email+'. Any earlier link stops working.',action:'Send invitation'}
          :{title:'Revoke this invitation?',message:'The link sent to '+user.email+' will stop working. The account stays, and you can send a new invitation later.',action:'Revoke invitation'});
        if(!approved)return;
        busy=resend.disabled=revoke.disabled=submit.disabled=true;error.textContent='';
        try{
          const path='/api/accounts/'+encodeURIComponent(user.userId)+'/invitation';
          invitation=kind==='resend'?await window.BridgewayApi.post(path,{}):await window.BridgewayApi.request('DELETE',path);
          paint();
          window.showPortalToast(kind==='resend'?'Clerk is sending a new invitation to '+user.email+'.':'Invitation revoked.');
          // The account row changed, so pick up its new version if nobody else edited the details meanwhile.
          if(person){
            const current=(await directory.refresh()).find(account=>account.userId===user.userId);
            rowVersion=current&&JSON.stringify(details(type,personFields(current)))===savedDetails?current.rowVersion:null;
          }else{
            const current=await reloadOrganizations(existing.id);
            adminVersion=current?.admin?.userId===user.userId&&JSON.stringify(administratorDetails(organizationFields(current)))===savedAdmin?current.admin.rowVersion:null;
          }
        }catch(failure){showError(failure.message);}
        finally{busy=resend.disabled=revoke.disabled=submit.disabled=false;}
      }
      resend.addEventListener('click',()=>act('resend'));revoke.addEventListener('click',()=>act('revoke'));
      actions.append(resend,revoke);panel.append(line,actions);paint();
      return panel;
    }
    async function savePerson(values){
      const api=window.BridgewayApi;
      const payload=details(type,values);
      const supervisorId=values.supervisor||null;
      let changed=false, patched=false;
      try{
        if(!existing){
          const temporaryPassword=inputs.get('password')?.value;
          const {office,officeHours,...creation}=payload;
          const request=type==='student'?{...creation,supervisorId,temporaryPassword}:{...creation,temporaryPassword};
          try{
            await api.post(directory.collegePath()+(type==='student'?'/students':'/supervisors'),request);
            changed=true;
          }finally{clearPasswords();}
          return;
        }
        if(JSON.stringify(payload)!==savedDetails){
          await api.patch('/api/accounts/'+encodeURIComponent(existing.userId),{rowVersion,...payload});
          changed=patched=true;
          savedDetails=JSON.stringify(payload);
        }
        if(values.status!==savedStatus){
          await directory.setStatus(existing.userId,values.status);
          savedStatus=values.status;
          changed=true;
        }
        if(type==='student'&&supervisorId!==savedSupervisor){
          await directory.assign(existing.studentId,supervisorId);
          savedSupervisor=supervisorId;
          changed=true;
        }
      }catch(failure){
        if(failure.code==='conflict')stale=true;
        if(changed)failure.message+=' Earlier changes in this edit were saved.';
        throw failure;
      }finally{
        if(changed||stale){
          const accounts=await directory.refresh();
          if(patched){
            const current=accounts.find(account=>account.userId===existing.userId);
            // Use a fresh version for a retry only if the server still has the details just saved.
            rowVersion=current&&JSON.stringify(details(type,personFields(current)))===savedDetails?current.rowVersion:null;
          }
        }
      }
    }
    async function saveOrganization(values){
      const api=window.BridgewayApi;
      const organization=organizationDetails(values);
      const admin=administratorDetails(values);
      if(!existing){
        try{
          const created=await api.post(type==='college'?'/api/colleges':'/api/companies',{
            ...organization,referenceCode:values.registrationId,
            adminName:admin.fullName,adminEmail:admin.email,adminPhone:admin.phone,adminJobTitle:admin.jobTitle,
            adminTemporaryPassword:inputs.get('password')?.value
          });
          createdOrganizationId=created?.organizationId||null;
        }finally{clearPasswords();}
        await reloadOrganizations();
        return true;
      }
      const saved=[];
      const organizationPath='/api/organizations/'+encodeURIComponent(existing.id);
      const adminPath=existing.admin?'/api/accounts/'+encodeURIComponent(existing.admin.userId):null;
      let adminPatched=false;
      try{
        if(JSON.stringify(organization)!==savedOrganization){
          const updated=await api.patch(organizationPath,{rowVersion,...organization});
          rowVersion=updated.rowVersion;
          savedOrganization=JSON.stringify(organization);
          saved.push('organization details');
        }
        if(adminPath&&JSON.stringify(admin)!==savedAdmin){
          await api.patch(adminPath,{
            rowVersion:adminVersion,...admin,
            studentNumber:null,faculty:null,department:null,studyYear:null,gpa:null,academicTitle:null,office:null,officeHours:null
          });
          savedAdmin=JSON.stringify(admin);
          saved.push('administrator details');
          adminPatched=true;
        }
        if(adminPath&&values.status!==savedStatus){
          await api.put(adminPath+'/status',{status:values.status});
          savedStatus=values.status;
          saved.push('administrator status');
        }
      }catch(failure){
        if(failure.code==='conflict')stale=true;
        if(saved.length)failure.message+=' Saved before the error: '+saved.join(', ')+'.';
        throw failure;
      }finally{
        if(saved.length||stale){
          const current=await reloadOrganizations(existing.id);
          if(adminPatched){
            adminVersion=current?.admin?.userId===existing.admin.userId
              &&JSON.stringify(administratorDetails(organizationFields(current)))===savedAdmin
              ?current.admin.rowVersion:null;
          }
        }
      }
      return saved.length>0;
    }
    form.addEventListener('submit',async event=>{
      event.preventDefault();
      if(busy)return;
      const confirmation=inputs.get('confirmPassword');
      if(confirmation&&confirmation.value!==inputs.get('password').value){confirmation.setCustomValidity('Passwords must match.');confirmation.reportValidity();return;}
      const values={};
      inputs.forEach((input,name)=>{if(!['password','confirmPassword'].includes(name))values[name]=input.value.trim();});
      if(person){
        if(stale||existing&&!rowVersion&&JSON.stringify(details(type,values))!==savedDetails){
          showError('Open the account again from the directory to use its latest details.');
          return;
        }
        busy=submit.disabled=true;
        error.textContent='';
        try{
          const approved=await window.BridgewayUX.confirmAction({
            title:existing?'Save account changes?':'Create this account?',
            message:values.name+' · '+values.email+'. Role: '+roles[type]+'.'+(existing?' Account status: '+values.status+'.':''),
            action:existing?'Save changes':'Create account'
          });
          if(!approved)return;
          const close=modal.querySelector('header button');
          requesting=close.disabled=cancel.disabled=true;
          for(const section of body.children)section.disabled=true;
          try{
            await savePerson(values);
          }finally{
            requesting=close.disabled=cancel.disabled=false;
            for(const section of body.children)section.disabled=false;
          }
          if(onSave)onSave(values);
          form.dataset.committed='true';
          modal.close();
          window.showPortalToast(existing?'Account details updated.':invites?'Account added. Clerk is sending the invitation to '+values.email+'.':'Account details added.');
        }catch(failure){
          showError(failure.message+(stale?' Open the account again from the directory to review its latest details.':''));
        }finally{
          busy=submit.disabled=false;
        }
        return;
      }
      if(stale||existing?.admin&&!adminVersion&&JSON.stringify(administratorDetails(values))!==savedAdmin){
        showError('Your draft is still here. Open the account again from the directory to review its latest details.');
        return;
      }
      busy=submit.disabled=true;
      error.textContent='';
      try{
        const statusChange=existing?.admin&&values.status!==savedStatus;
        const statusMessage=statusChange?(values.status==='Suspended'?' Suspend the administrator account.':' Reactivate the administrator account.'):'';
        const approved=await window.BridgewayUX.confirmAction({
          title:existing?'Save account changes?':'Create this account?',
          message:values.name+(values.email?' · '+values.email:'')+'.'+statusMessage,
          action:existing?'Save changes':'Create account'
        });
        if(!approved||!modal.open)return;
        const close=modal.querySelector('header button');
        requesting=close.disabled=cancel.disabled=true;
        for(const section of body.children)section.disabled=true;
        let saved;
        try{
          saved=await saveOrganization(values);
        }finally{
          requesting=close.disabled=cancel.disabled=false;
          for(const section of body.children)section.disabled=false;
        }
        form.dataset.committed='true';
        modal.close();
        if(onSave)onSave(values,createdOrganizationId);
        if(saved)window.showPortalToast(existing?'Organization account changes saved.':'Organization and administrator account created.'+(invites?' Clerk is sending the invitation to '+values.email+'.':''));
      }catch(failure){
        showError(failure.message+(stale?' Your draft is still here. Open the account again from the directory to review its latest details.':''));
      }finally{
        busy=submit.disabled=false;
      }
    });
    modal.addEventListener('close',clearPasswords,{once:true});
    return modal;
  }
  window.BridgewayAccountEditor={open,schema,supervisors};
})();
