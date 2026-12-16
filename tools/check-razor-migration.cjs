'use strict';
const {test}=require('node:test'),assert=require('node:assert/strict'),fs=require('node:fs'),path=require('node:path');
const root=path.resolve(__dirname,'..'),app=path.join(root,'src/Bridgeway.Web'),web=path.join(app,'wwwroot');
const manifest=JSON.parse(fs.readFileSync(path.join(app,'migration-manifest.json'),'utf8'));
const base=process.env.BRIDGEWAY_TEST_URL||'http://127.0.0.1:5080';
const files=dir=>fs.readdirSync(dir,{withFileTypes:true}).flatMap(f=>f.isDirectory()?files(path.join(dir,f.name)):[path.join(dir,f.name)]);

test('every reference screen has a compiled Razor view and typed PageModel',()=>{
  assert.equal(manifest.pages.length,15);
  for(const p of manifest.pages){
    const content=fs.readFileSync(path.join(app,'Pages',p.page+'.cshtml'),'utf8');
    assert.ok(content.startsWith('@page "'+p.route+'"'),p.page);
    assert.match(content,/@model Bridgeway\.Web\.Pages\./);
    assert.ok(fs.existsSync(path.join(app,'Pages',p.page+'.cshtml.cs')));
  }
  assert.equal(files(web).filter(f=>f.endsWith('.html')).length,0,'HTML application screens must not bypass Razor');
  assert.ok(!fs.existsSync(path.join(web,'shared/data/users.json')),'legacy credential fixture must not be public');
});

test('migrated training, meeting, attendance and persistence models retain their exact implementation',()=>{
  for(const name of ['attendance-model','supervisor-meetings-model','training-hours','local-workspace','weekly-tasks','internship-journey']){
    const original=path.join(root,'shared/js',name+'.js');
    if(fs.existsSync(original))assert.equal(fs.readFileSync(path.join(web,'shared/js',name+'.js'),'utf8').replaceAll('\r\n','\n'),fs.readFileSync(original,'utf8').replaceAll('\r\n','\n'),name);
  }
  for(const original of files(path.join(root,'shared/css'))){
    assert.deepEqual(fs.readFileSync(path.join(web,path.relative(root,original))),fs.readFileSync(original),original);
  }
});

// Portal pages need a signed-in account of the right role. Signed out, each one sends the visitor to sign-in.
// The routes below stay public: the home page, sign-in and the database reference.
const publicRoutes=new Set(['/','/Account/Login','/Reference/Database']);
const portalRoutes=manifest.pages.filter(p=>!publicRoutes.has(p.route));
// Sign-in redirects may carry the full address, so compare the path only.
const redirectPath=response=>new URL(response.headers.get('location'),base).pathname;

test('every portal route sends a signed-out visitor to sign-in, and public routes stay open',async()=>{
  for(const p of portalRoutes){
    const response=await fetch(base+p.route,{redirect:'manual'});
    assert.equal(response.status,302,p.route);
    assert.equal(redirectPath(response),'/Account/Login',p.route+' -> '+response.headers.get('location'));
  }
  for(const route of publicRoutes)assert.equal((await fetch(base+route)).status,200,route);
});

test('all public Razor routes and their local resources return nonempty content',async()=>{
  const resources=new Set();
  for(const p of manifest.pages.filter(p=>publicRoutes.has(p.route))){
    const response=await fetch(base+p.route);assert.equal(response.status,200,p.route);
    const body=await response.text();assert.ok(body.includes('<html'),p.route);
    for(const m of body.matchAll(/\b(?:src|href)="([^"#]+)"/g)){
      const value=m[1].replaceAll('&amp;','&');
      if(/^\/(shared|assets|page-assets)\//.test(value))resources.add(value);
    }
  }
  for(const resource of resources){
    const response=await fetch(base+resource);assert.equal(response.status,200,resource);
    assert.ok((await response.arrayBuffer()).byteLength>0,'Empty resource: '+resource);
  }
});

test('legacy routes redirect to canonical Razor pages without discarding query strings',async()=>{
  for(const [legacy,target] of Object.entries(manifest.legacyRoutes)){
    const response=await fetch(base+legacy+'?student=lina&filter=pending',{redirect:'manual'});
    assert.equal(response.status,302,legacy);
    assert.equal(response.headers.get('location'),target+'?student=lina&filter=pending');
  }
});

test('settings needs a signed-in account; its presentation role comes from that account, not the query string',async()=>{
  for(const role of ['student','company','supervisor','admin','platform_admin','unknown']){
    const response=await fetch(base+'/Account/Settings?role='+role,{redirect:'manual'});
    assert.equal(response.status,302,role);
    assert.equal(redirectPath(response),'/Account/Login',role);
  }
});

test('reference documents are packaged and the download endpoint is allowlisted',async()=>{
  for(const file of ['README.md','schema.sql','procedures.sql','validation.sql']){
    const response=await fetch(base+'/Reference/Files/'+file);
    assert.equal(response.status,200,file);assert.ok((await response.text()).length>100);
  }
  for(const file of ['appsettings.json','users.json','Bridgeway.Web.dll'])assert.equal((await fetch(base+'/Reference/Files/'+file)).status,404);
});
