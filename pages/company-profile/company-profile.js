document.addEventListener('DOMContentLoaded',()=>{
  const form=document.getElementById('companyProfileForm');if(!form)return;
  const organization=window.BridgewayPartners.organizations.find(o=>o.id==='company-1');
  const fields={name:'companyNameInput',location:'companyLocationInput',industry:'companyIndustryInput',website:'companyWebsiteInput',about:'companyAboutInput'};
  const profile=window.BridgewayLocal.profile('company:company-1');
  Object.entries(fields).forEach(([key,id])=>{const value=profile[key]??organization[key];if(value!=null)document.getElementById(id).value=value;});
  const preview=values=>{
    const identity=document.querySelector('.company-profile-identity'),name=values.name||organization.name,initials=name.split(/\s+/).filter(Boolean).map(part=>part[0]).slice(0,2).join('').toUpperCase();
    if(identity){identity.querySelector('h2').textContent=name;identity.querySelector('p').textContent=values.industry||'Industry not specified';const location=identity.querySelector('span'),icon=document.createElement('i');icon.className='bi bi-geo-alt';icon.setAttribute('aria-hidden','true');location.replaceChildren(icon,document.createTextNode(' '+(values.location||'Location not specified')));identity.querySelector('.company-profile-avatar').textContent=initials;}
    const accountName=document.getElementById('portalAccountName'),accountInitials=document.getElementById('portalInitials');if(accountName)accountName.textContent=name;if(accountInitials)accountInitials.textContent=initials;
  };
  preview(Object.fromEntries(Object.entries(fields).map(([key,id])=>[key,document.getElementById(id).value.trim()])));
  form.addEventListener('submit',event=>{
    event.preventDefault();const values=Object.fromEntries(Object.entries(fields).map(([key,id])=>[key,document.getElementById(id).value.trim()]));
    try{window.BridgewayLocal.saveProfile('company:company-1',values);Object.assign(organization,values);window.BridgewayLocal.persistModel();preview(values);window.BridgewayLocal.saved(form);form.dataset.committed='true';window.showPortalToast('Company profile saved in this browser.');}catch(error){window.showPortalToast(error.message);}
  });
  form.addEventListener('input',()=>{delete form.dataset.committed;});
});
