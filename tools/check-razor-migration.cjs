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

// The routes below stay public: the home page, sign-in and the database reference.
const publicRoutes=new Set(['/','/Account/Login','/Reference/Database']);
const portalRoutes=manifest.pages.filter(p=>!publicRoutes.has(p.route));
async function checkUnauthorized(route){
  const response=await fetch(base+route,{redirect:'manual'});
  assert.equal(response.status,401,route);
  const html=await response.text();
  assert.ok(html.includes('<h1>Sign in required</h1>'),route);
  assert.ok(html.includes('href="/Account/Login">Sign in</a>'),route);
}

test('signed-out portal visitors see the 401 page and public routes stay open',async()=>{
  await checkUnauthorized('/401');
  await checkUnauthorized('/College/EarlyWarning');
  await checkUnauthorized('/Supervisor/EarlyWarning');
  for(const p of portalRoutes)await checkUnauthorized(p.route);
  for(const route of publicRoutes)assert.equal((await fetch(base+route)).status,200,route);
});

test('protected APIs keep a plain 401 for signed-out callers',async()=>{
  const response=await fetch(base+'/api/notifications',{redirect:'manual'});
  assert.equal(response.status,401);
  assert.equal(await response.text(),'');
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
    await checkUnauthorized('/Account/Settings?role='+role);
  }
});

test('reference documents are packaged and the download endpoint is allowlisted',async()=>{
  for(const file of ['README.md','schema.sql','procedures.sql','validation.sql']){
    const response=await fetch(base+'/Reference/Files/'+file);
    assert.equal(response.status,200,file);assert.ok((await response.text()).length>100);
  }
  for(const file of ['appsettings.json','users.json','Bridgeway.Web.dll'])assert.equal((await fetch(base+'/Reference/Files/'+file)).status,404);
});

test('error and recovery pages preserve HTTP status and offer a way out',async()=>{
  const states = {
    offline:503, maintenance:503, 'account-suspended':403, 'session-expired':401,
    'database-unavailable':503, 'unexpected-error':500, Error:500
  };
  for(const code of [400,401,403,404,405,408,429,500,502,503,504])states[code]=code;
  for(const [path,code] of Object.entries(states)){
    const response=await fetch(base+'/'+path,{redirect:'manual'});
    assert.equal(response.status,code,path);
    const html=await response.text();
    assert.ok(html.includes('class="nf-code">'+code+'</p>'),path);
    assert.ok(html.includes('class="nf-actions"'),path);
    assert.equal(html.includes('data-retry'),[408,429,502,503,504].includes(code),path);
  }
});
