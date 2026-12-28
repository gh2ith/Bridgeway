/* Guided listing creation and editing through the company listings API. */
document.addEventListener('DOMContentLoaded',async()=>{
  const root=document.getElementById('internshipEditor'),form=document.getElementById('standalonePostForm');
  if(!root||!form)return;
  const api=window.BridgewayApi,trainingHours=window.BridgewayTrainingHours;
  const $=id=>document.getElementById(id),panels=[...root.querySelectorAll('.ie-panel')],steps=[...root.querySelectorAll('[data-step]')];
  const back=$('postingBack'),next=$('postingNext'),submit=$('postingSubmit');
  const title=$('formRoleTitle'),category=$('formRoleCategory'),custom=$('formCustomCategory'),city=$('formRoleCity'),description=$('formRoleDesc'),capacity=$('formCapacity'),deadline=$('formDeadline'),skillInput=$('postingSkillInput'),error=$('postingError');
  const make=(tag,text,cls)=>{const node=document.createElement(tag);if(text!=null)node.textContent=text;if(cls)node.className=cls;return node;};
  function field(label,value='',type='text'){
    const wrap=make('label',null,'cycle-field');
    const input=make(type==='textarea'?'textarea':'input');
    if(type!=='textarea')input.type=type;
    input.value=value;
    wrap.append(make('span',label),input);
    return {wrap,input};
  }
  const scheduleControls={
    E:make,field,
    A(node,...children){node.append(...children);return node;},
    B(label,action){
      const button=make('button',label,'cycle-button');
      button.type='button';
      button.addEventListener('click',action);
      return button;
    }
  };
  const questions=field('Application questions (optional)', '', 'textarea');
  questions.input.id='postingQuestions';questions.input.maxLength=3009;questions.input.rows=5;
  questions.wrap.className='ie-field ie-question-field';
  const questionHint=make('small','Add one question per line. Applicants must answer every question. You can add up to 10 questions, with 300 characters each.','ie-hint');questionHint.id='postingQuestionHint';
  questions.input.setAttribute('aria-describedby',questionHint.id);questions.wrap.append(questionHint);
  panels[1].querySelector('.ie-fields').append(make('hr',null,'ie-rule'),questions.wrap);
  const questionList=()=>questions.input.value.split('\n').map(q=>q.trim()).filter(Boolean);
  const icon=name=>{const node=make('i',null,'bi '+name);node.setAttribute('aria-hidden','true');return node;};
  let step=0,technologies=[],prerequisites=[],busy=false,reviewEditing=false,conflictMessage='';
  const collection='/api/listings';
  const requested=new URLSearchParams(location.search).get('listing');
  const listingUrl=requested===null?null:`${collection}/${encodeURIComponent(requested)}`;
  let editing=null;
  document.querySelector('.portal-notifications')?.remove();
  const accountName=$('portalAccountName').textContent.trim();
  $('portalInitials').textContent=accountName.split(/\s+/).slice(0,2).map(word=>Array.from(word)[0]).join('').toUpperCase();

  function lockEditor(locked){
    busy=locked;
    [...steps,back,next,submit].forEach(button=>{button.disabled=locked;});
    panels.forEach(panel=>{panel.inert=locked;});
  }
  if(!api||listingUrl!==null){
    lockEditor(true);
    if(listingUrl!==null){
      root.querySelector('h1').textContent='Edit internship';
      root.querySelector('.ie-page-heading p').textContent='Update the listing and submit it for Platform Admin approval.';
      document.title='Edit internship | Bridgeway';
      form.setAttribute('aria-busy','true');
      $('postingAnnouncement').textContent='Loading internship…';
    }
    try{
      if(!api)throw new Error('The listings service is unavailable. Reload the page to try again.');
      editing=await api.get(listingUrl);
      if(!editing?.listingId||!editing.rowVersion)throw new Error('The listing could not be loaded. Return to listings or reload to try again.');
    }catch(failure){
      error.textContent=failure.message;
      return;
    }finally{
      form.removeAttribute('aria-busy');
      $('postingAnnouncement').textContent='';
    }
    lockEditor(false);
  }
  const initialSchedule=editing
    ? editing.schedule.map(week=>({title:week.title,hours:week.allocatedHours}))
    : [{title:'',hours:''}];
  const scheduleEditor=trainingHours.scheduleEditor(scheduleControls,initialSchedule);
  const targetHours=scheduleEditor.root.querySelector('.training-schedule-total input');
  targetHours.closest('label').querySelector('span').textContent='Target hours (optional)';
  const scheduleHint=scheduleEditor.root.querySelector('.cycle-muted');
  scheduleHint.id='postingScheduleHint';
  scheduleHint.append(' If you enter a target, the weekly hours must add up to it.');
  targetHours.setAttribute('aria-describedby',scheduleHint.id);
  panels[1].querySelector('.ie-fields').append(scheduleEditor.root);
  // Colleges this listing is offered to. Choices are the company's active partner colleges, plus colleges already chosen
  // whose partnership is now paused (kept so an edit does not drop them silently).
  let partners=[],partnersFailed=false;
  try{partners=(await api.get('/api/partnerships')).filter(p=>p.status==='Active').map(p=>({id:p.collegeId,name:p.collegeName,active:true}));}
  catch{partnersFailed=true;}
  for(const chosen of editing?.colleges||[])if(!partners.some(p=>p.id===chosen.collegeId))partners.push({id:chosen.collegeId,name:chosen.name,active:chosen.partnershipActive});
  partners.sort((a,b)=>a.name.localeCompare(b.name));
  const chosenIds=new Set((editing?.colleges||[]).map(c=>c.collegeId));
  const collegeSet=make('fieldset',null,'ie-field ie-college-field');collegeSet.id='postingColleges';collegeSet.tabIndex=-1;
  const collegeHint=make('small','Only students at the colleges you select can see and apply to this listing.','ie-hint');collegeHint.id='postingCollegeHint';
  collegeSet.setAttribute('aria-describedby',collegeHint.id);collegeSet.append(make('legend','Offer to colleges'),collegeHint);
  const collegeList=make('div',null,'ie-college-list');
  partners.forEach((college,index)=>{
    const option=make('label',null,'ie-college-option'),box=make('input'),text=make('span',null,'ie-college-text');
    box.type='checkbox';box.name='collegeIds';box.value=college.id;box.id=`postingCollege${index}`;box.checked=editing?chosenIds.has(college.id):college.active;
    text.append(make('span',college.name,'ie-college-name'));
    if(!college.active)text.append(make('small','Partnership paused. Students there cannot see this listing until it resumes.','ie-college-note'));
    option.append(box,text);collegeList.append(option);
  });
  if(partners.length)collegeSet.append(collegeList);
  else collegeSet.append(make('p',partnersFailed?'Your partner colleges could not be loaded. Reload the page to try again.':'Your company has no active college partners yet. Platform Admin links colleges to companies.','ie-college-empty'));
  panels[1].querySelector('.ie-fields').append(make('hr',null,'ie-rule'),collegeSet);
  const selectedColleges=()=>partners.filter((_,i)=>$(`postingCollege${i}`).checked);
  const todayParts=new Intl.DateTimeFormat('en-CA',{timeZone:'Asia/Amman',year:'numeric',month:'2-digit',day:'2-digit'}).formatToParts(new Date());
  const part=type=>todayParts.find(p=>p.type===type).value;deadline.min=`${part('year')}-${part('month')}-${part('day')}`;
  const skillRecord=make('input');skillRecord.type='hidden';skillRecord.name='technologies';form.append(skillRecord);
  const mode=()=>form.querySelector('[name=workplaceMode]:checked').value;
  function categoryLabel(){
    if(category.value==='other')return custom.value.trim();
    if(category.value===editing?.category&&editing.categoryLabel)return editing.categoryLabel;
    return category.selectedOptions[0].textContent;
  }
  const announce=text=>{$('postingAnnouncement').textContent=text;};
  function syncSkillRecord(){skillRecord.value=JSON.stringify(technologies);skillRecord.dispatchEvent(new Event('input',{bubbles:true}));}
  function renderSkills(){
    const tags=$('postingSkillTags');tags.replaceChildren();
    technologies.forEach((text,index)=>{const tag=make('span',text,'ie-tag'),remove=make('button',null,'ie-remove');remove.type='button';remove.setAttribute('aria-label',`Remove ${text}`);remove.append(icon('bi-x-lg'));remove.addEventListener('click',()=>{technologies.splice(index,1);renderSkills();syncSkillRecord();announce(`${text} removed.`);skillInput.focus();});tag.append(remove);tags.append(tag);});
    const suggestions=$('postingSkillSuggestions');suggestions.replaceChildren();
    const options={software:['Git','SQL','JavaScript','Docker'],cloud:['Docker','Linux','AWS','CI/CD'],cybersecurity:['Linux','Networking','Python'],data:['Python','SQL','Data analysis'],mobile:['Flutter','Kotlin','Swift','Git']};
    const common=Object.hasOwn(options,category.value)?options[category.value]:[];
    const available=common.filter(text=>!technologies.some(t=>t.toLowerCase()===text.toLowerCase()));
    if(available.length)suggestions.append(make('span','Quick add'));
    available.forEach(text=>{const button=make('button',`+ ${text}`);button.type='button';button.addEventListener('click',()=>addSkills(text));suggestions.append(button);});
  }
  function addSkills(value=skillInput.value){
    const entries=value.split(/[,\n]+/).map(v=>v.trim()).filter(Boolean),added=[];
    const seen=new Set(technologies.map(text=>text.toLowerCase()));
    for(const text of entries){
      const key=text.toLowerCase();
      if(!seen.has(key)){seen.add(key);added.push(text);}
    }
    if(!entries.length)return true;
    if(technologies.length+added.length>20||added.some(text=>text.length>80)){
      if(step!==1)showStep(1);
      error.textContent='Use up to 20 skills, with no more than 80 characters per skill.';
      skillInput.focus();
      return false;
    }
    if(!added.length){announce('That skill is already listed.');skillInput.value='';return true;}
    technologies.push(...added);
    skillInput.value='';skillInput.setCustomValidity('');error.textContent='';renderSkills();syncSkillRecord();announce(`${added.join(', ')} added.`);skillInput.focus();
    return true;
  }
  function renderPrerequisites(){
    const list=$('postingPrerequisites');list.replaceChildren();
    prerequisites.forEach((text,index)=>{
      const row=make('div',null,'ie-req-row'),number=make('span',`${index+1}.`),input=make('input'),remove=make('button',null,'ie-remove');number.setAttribute('aria-hidden','true');input.value=text;input.name='prerequisite';input.maxLength=160;input.setAttribute('aria-label',`Prerequisite ${index+1}`);input.placeholder='e.g. Basic understanding of object-oriented programming';
      input.addEventListener('input',()=>{prerequisites[index]=input.value;});remove.type='button';remove.setAttribute('aria-label',`Remove prerequisite ${index+1}`);remove.append(icon('bi-x-lg'));remove.addEventListener('click',()=>{prerequisites.splice(index,1);renderPrerequisites();form.dispatchEvent(new Event('input',{bubbles:true}));announce('Prerequisite removed.');$('postingAddPrerequisite').focus();});row.append(number,input,remove);list.append(row);
    });
  }
  function updateCategory(){const other=category.value==='other';$('customCategoryField').hidden=!other;custom.disabled=!other;custom.required=other;renderSkills();}
  function updateCityHint(){$('postingCityHint').textContent=mode()==='Remote'?'Select the company’s base city. The internship remains remote.':'Select the city where the internship is based.';}
  function showStep(target,focus=true){
    if(target===2)reviewEditing=false;
    step=target;panels.forEach((panel,index)=>{panel.hidden=index!==step;});
    steps.forEach((button,index)=>{if(index===step)button.setAttribute('aria-current','step');else button.removeAttribute('aria-current');button.querySelector('.ie-step-number').textContent=index<step?'✓':String(index+1);});
    back.hidden=step===0;next.hidden=step===2;submit.hidden=step!==2;
    $('postingConflict').hidden=step!==2||!conflictMessage;
    next.replaceChildren(make('span',reviewEditing?'Return to review':step===0?'Continue to requirements':'Review internship'),icon('bi-arrow-right'));$('postingStepLabel').textContent=`Step ${step+1} of 3`;error.textContent=step===2?conflictMessage:'';
    if(step===2)renderReview();
    if(focus){panels[step].querySelector('h2').focus({preventScroll:true});root.scrollIntoView({block:'start',behavior:matchMedia('(prefers-reduced-motion:reduce)').matches?'instant':'smooth'});}
  }
  function validatePanel(index){
    if(index===1&&(questionList().length>10||questionList().some(q=>q.length>300))){showStep(1);error.textContent='Use up to 10 questions, with no more than 300 characters per question.';questions.input.focus();return false;}
    if(index===1&&skillInput.value.trim()&&!addSkills())return false;
    for(const field of panels[index].querySelectorAll('input,textarea,select')){
      if(field.disabled)continue;field.setCustomValidity('');
      if(field.required&&!field.value.trim())field.setCustomValidity('Enter a value for this field.');
      if(!field.checkValidity()){showStep(index);field.reportValidity();field.focus();return false;}
    }
    if(index===1&&!selectedColleges().length){
      showStep(1);
      error.textContent=partners.length?'Select at least one college to offer this listing to.':'You need an active college partner before you can submit a listing.';
      ($('postingCollege0')||collegeSet).focus();
      return false;
    }
    if(index===1){
      if(!scheduleEditor.valid()){
        showStep(1);
        error.textContent='Set 1 to 52 weeks with a title and 1 to 168 allocated hours for each week.';
        scheduleEditor.root.querySelector('input').focus();
        return false;
      }
      const target=targetHours.valueAsNumber;
      if(Number.isFinite(target)){
        const weeklyTotal=trainingHours.total(scheduleEditor.read());
        if(weeklyTotal!==target){
          showStep(1,false);
          error.textContent=`The weekly hours add up to ${weeklyTotal}, but the target is ${target}. Adjust the weeks, use Distribute evenly, or change the target.`;
          targetHours.focus();
          return false;
        }
      }
    }
    return true;
  }
  function navigate(next){if(busy)return;if(next>step){for(let i=0;i<next;i++)if(!validatePanel(i))return;}showStep(next);}
  function reviewEdit(label,target,inputId){
    const button=make('button',null,'ie-btn quiet ie-review-edit');button.type='button';button.setAttribute('aria-label',label);button.append(icon('bi-pencil'),make('span',label,'ie-edit-long'),make('span',label.startsWith('Add')?'Add':'Edit','ie-edit-short'));
    button.addEventListener('click',()=>{reviewEditing=true;showStep(target,false);const input=$(inputId);input.focus({preventScroll:true});input.scrollIntoView({block:'center',behavior:matchMedia('(prefers-reduced-motion:reduce)').matches?'instant':'smooth'});});return button;
  }
  function renderReview(){
    const area=$('postingReviewContent');area.replaceChildren();
    const overview=make('section',null,'ie-review-overview'),heading=make('div',null,'ie-review-heading');
    heading.append(make('h3',title.value.trim(),'ie-review-title'),reviewEdit('Edit details',0,'formRoleTitle'));overview.append(heading);
    const meta=make('div',null,'ie-review-meta');
    const details=[[`${city.value}, Jordan`,'bi-geo-alt'],[mode(),'bi-briefcase']];
    if(editing?.companyName)details.unshift([editing.companyName,'bi-building']);
    details.forEach(([text,name])=>{const item=make('span');item.append(icon(name),document.createTextNode(text));meta.append(item);});overview.append(meta);area.append(overview);
    const facts=make('dl',null,'ie-summary');
    const deadlineText=new Intl.DateTimeFormat('en-GB',{day:'numeric',month:'short',year:'numeric',timeZone:'Asia/Amman'}).format(new Date(deadline.value+'T00:00:00Z'));
    [['Category',categoryLabel()],['Open places',capacity.value],['Application deadline',deadlineText]].forEach(([label,text])=>{const item=make('div');item.append(make('dt',label),make('dd',text));facts.append(item);});overview.append(facts);
    const schedule=make('section',null,'ie-review-section');schedule.append(make('h3','Training schedule'));const planned=scheduleEditor.read();schedule.append(make('p',`${planned.length} weeks · ${window.BridgewayTrainingHours.total(planned)} planned hours`));const weekly=make('ol');planned.forEach((w,i)=>weekly.append(make('li',`Week ${i+1}: ${w.title} · ${w.hours} hours`)));schedule.append(weekly);area.append(schedule);
    const work=make('section',null,'ie-review-section');work.append(make('h3','Work and responsibilities'),make('p',description.value.trim()));area.append(work);
    const requirements=make('section',null,'ie-review-section'),requirementsHeading=make('div',null,'ie-review-heading');requirementsHeading.append(make('h3','Skills and availability'),reviewEdit('Edit requirements',1,'postingSkillInput'));requirements.append(requirementsHeading);
    const tags=make('div',null,'ie-tags');technologies.forEach(text=>tags.append(make('span',text,'ie-tag')));requirements.append(tags);
    const reqs=prerequisites.map(text=>text.trim()).filter(Boolean);if(reqs.length){const list=make('ul');reqs.forEach(text=>list.append(make('li',text)));requirements.append(make('h4','Prerequisites'),list);}area.append(requirements);
    const offered=make('section',null,'ie-review-section'),offeredHeading=make('div',null,'ie-review-heading'),offeredList=make('ul');
    offeredHeading.append(make('h3','Offered to'),reviewEdit('Edit colleges',1,'postingCollege0'));offered.append(offeredHeading);
    selectedColleges().forEach(c=>offeredList.append(make('li',c.active?c.name:`${c.name} (partnership paused)`)));offered.append(offeredList);area.append(offered);
    const application=make('section',null,'ie-review-section ie-review-questions'),applicationHeading=make('div',null,'ie-review-heading'),questionTitle=make('div',null,'ie-question-heading'),items=questionList();questionTitle.append(make('h3','Application questions'));
    questionTitle.append(make('span',items.length?`${items.length} required`:'Optional','ie-question-count'));applicationHeading.append(questionTitle,reviewEdit(items.length?'Edit questions':'Add questions',1,'postingQuestions'));application.append(applicationHeading);
    if(items.length){application.append(make('p','Students will answer these questions when applying.','ie-review-helper'));const list=make('ol',null,'ie-question-review-list');items.forEach(q=>list.append(make('li',q)));application.append(list);}else application.append(make('p','No questions added. Students can apply with their profile and CV.','ie-review-helper'));area.append(application);
    const note=make('div',null,'ie-notice'),copy=make('div');copy.append(make('strong','Platform review comes next'),make('p',editing?.status==='Published'?'Submitting these changes returns the listing to Platform Admin for approval. Existing applications and training are retained.':'Platform Admin reviews your listing before students can apply. Your company then reviews applications and makes hiring decisions.'));note.append(icon('bi-shield-check'),copy);area.append(note);
  }
  if(editing){
    questions.input.value=editing.questions.join('\n');
    title.value=editing.title;description.value=editing.description;capacity.value=editing.capacity;deadline.value=editing.applicationDeadline;
    for(const [select,value,label] of [[category,editing.category,editing.categoryLabel],[city,editing.city,editing.city]]){
      if(!Array.from(select.options).some(option=>option.value===value))select.append(new Option(label||value,value));
      select.value=value;
    }
    if(editing.category==='other')custom.value=editing.categoryLabel;
    form.querySelectorAll('[name=workplaceMode]').forEach(input=>{input.checked=input.value===editing.workplaceMode;});
    technologies=[...editing.skills];prerequisites=[...editing.prerequisites];
    submit.textContent='Save & submit for review';
  }
  updateCategory();updateCityHint();renderPrerequisites();skillRecord.value=JSON.stringify(technologies);showStep(0,false);
  if(editing)window.BridgewayUX.remember(form);
  category.addEventListener('change',()=>{updateCategory();if(!custom.disabled)custom.focus();});
  form.querySelectorAll('[name=workplaceMode]').forEach(input=>input.addEventListener('change',updateCityHint));
  $('postingAddSkill').addEventListener('click',()=>addSkills());
  $('postingAddPrerequisite').addEventListener('click',()=>{
    if(prerequisites.length>=10){error.textContent='Use up to 10 prerequisites.';return;}
    prerequisites.push('');renderPrerequisites();$('postingPrerequisites').lastElementChild.querySelector('input').focus();
  });
  form.addEventListener('input',event=>{if(event.target.setCustomValidity)event.target.setCustomValidity('');error.textContent='';});
  form.addEventListener('keydown',event=>{if(event.key!=='Enter'||event.target.tagName!=='INPUT')return;event.preventDefault();if(event.target===skillInput)addSkills();});
  steps.forEach(button=>button.addEventListener('click',()=>navigate(Number(button.dataset.step))));
  next.addEventListener('click',()=>navigate(reviewEditing?2:step+1));back.addEventListener('click',()=>showStep(step-1));

  async function showConflict(failure){
    const message=`${failure.message} Your draft is still here.`;
    conflictMessage=error.textContent=message;
    $('postingConflict').hidden=false;
    try{
      const listings=await api.get(collection);
      const current=listings.find(listing=>listing.listingId===editing?.listingId);
      conflictMessage=current
        ? `${message} The current listing status is ${current.status}. Open the refreshed listings to compare versions.`
        : `${message} This listing is no longer in your listings.`;
    }catch(reloadFailure){
      conflictMessage=`${message} Could not refresh listings. ${reloadFailure.message}`;
    }
    error.textContent=conflictMessage;
  }
  form.addEventListener('submit',async event=>{
    event.preventDefault();
    if(busy||step!==2||!validatePanel(0)||!validatePanel(1))return;
    const content={
      title:title.value.trim(),category:category.value,categoryLabel:categoryLabel(),city:city.value,
      workplaceMode:mode(),description:description.value.trim(),capacity:Number(capacity.value),
      applicationDeadline:deadline.value,skills:[...technologies],
      prerequisites:prerequisites.map(text=>text.trim()).filter(Boolean),questions:questionList(),
      schedule:scheduleEditor.read().map((week,index)=>({weekNumber:index+1,title:week.title.trim(),allocatedHours:week.hours})),
      collegeIds:selectedColleges().map(c=>c.id)
    };
    busy=true;
    try{
      const approved=await window.BridgewayUX.confirmAction({
        title:editing?'Submit these changes for approval?':'Submit this listing for approval?',
        message:editing?.status==='Published'
          ? 'Saving returns this published listing to Platform Admin review. Students can see it again after approval.'
          : 'Platform Admin must approve the listing before students can see it.',
        action:'Submit for review'
      });
      if(!approved)return;
      lockEditor(true);
      form.setAttribute('aria-busy','true');
      error.textContent='';
      announce('Submitting internship for approval…');
      const saved=editing
        ? await api.put(listingUrl,{rowVersion:editing.rowVersion,content})
        : await api.post(collection,content);
      if(!saved?.listingId){
        throw new Error('The server did not confirm the submission. Check your listings before retrying.');
      }
      form.dataset.committed='true';
      location.assign(`/Company/Listings?submitted=${encodeURIComponent(saved.listingId)}`);
    }catch(failure){
      if(failure.code==='conflict')await showConflict(failure);
      else error.textContent=failure.message;
    }finally{
      form.removeAttribute('aria-busy');
      announce('');
      if(form.dataset.committed!=='true'){
        lockEditor(false);
        submit.focus();
      }
    }
  });
});
